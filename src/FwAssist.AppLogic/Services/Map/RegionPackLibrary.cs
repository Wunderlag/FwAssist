using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using FwAssist.AppLogic.Services.Map.Routing;
using FwAssist.Core;

namespace FwAssist.AppLogic.Services.Map;

/// <summary>
/// Keeps the Kartenpakete under one folder, <c>&lt;root&gt;/&lt;slug&gt;/</c>, each with the
/// catalogue entry it was installed from in <c>installed.json</c>. The catalogue and every zip
/// come from the network, so both are read against caps; a zip is unpacked only when its SHA-256
/// is the catalogue's, it holds exactly the files FORMAT.md names, and each matches the size and
/// SHA-256 its own <c>pack.json</c> declares.
/// </summary>
/// <remarks>
/// The only network calls FwAssist makes, and only when the user asks for the list, a pack or its
/// road graph.
/// Neither request carries anything about the user or an Einsatz. Of the files a pack carries, only
/// the ones a phone draws from are kept: the map, the water points and the boundary. The DGM5 heights
/// and the address index are checked against the pack's own list of files but never unpacked.
/// </remarks>
public sealed class RegionPackLibrary : IRegionPackLibrary
{
    /// <summary>A catalogue larger than this is not a list of Landkreise.</summary>
    public const long MaxCatalogBytes = 1024 * 1024;

    /// <summary>The largest zip accepted, whatever the catalogue claims; far above any Landkreis with its DGM5.</summary>
    public const long MaxPackBytes = 1024L * 1024 * 1024;

    /// <summary>The most a pack may unpack to, all files together.</summary>
    public const long MaxUnpackedBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>A pack's own <c>pack.json</c> larger than this is not a description of its files.</summary>
    public const long MaxManifestBytes = 64 * 1024;

    /// <summary>The largest road graph zip accepted; the build refuses one past 60 MB.</summary>
    public const long MaxRoadsBytes = 256L * 1024 * 1024;

    /// <summary>The most a road graph may unpack to.</summary>
    public const long MaxRoadsUnpackedBytes = 1024L * 1024 * 1024;

    // The app's record of the catalogue entry; pack.json is the publisher's and is kept as it came.
    private const string InfoFileName = "installed.json";

    private const string ManifestFileName = "pack.json";

    // Downloading is the slow part; the last tenth of the bar is left for unpacking.
    private const double DownloadShare = 0.9;

    /// <summary>The catalogue published from <c>CodeForFire/lagebuch-geodata</c>.</summary>
    public static readonly Uri DefaultCatalogUrl = new("https://raw.githubusercontent.com/CodeForFire/lagebuch-geodata/main/packs.json");

    // Lagebuch's terrain model and address index: part of every pack, but nothing here reads them.
    private const string ElevationFileName = "elevation.tif";

    private const string AddressesFileName = "addresses.sqlite";

    // The data files a pack is unpacked with, each checked against the size and SHA-256 its
    // pack.json declares.
    private static readonly string[] UnpackedFiles =
        [InstalledRegionPack.VectorTilesFileName, InstalledRegionPack.WaterFileName, InstalledRegionPack.BoundaryFileName];

    // The data files pack.json has to list with size and SHA-256, as FORMAT.md says. A pack that
    // lacks one is not a pack built to the format, even though two of them are never unpacked.
    private static readonly string[] DataFiles = [.. UnpackedFiles, ElevationFileName, AddressesFileName];

    // Everything a zip holds, at its root: FORMAT.md says exactly these, and a zip with any other
    // entry is refused. Each is written under this fixed name, so no entry name reaches a path.
    private static readonly string[] PackFiles = [ManifestFileName, "ATTRIBUTION.md", .. DataFiles];

    // Everything a road graph zip holds, at its root. Only the graph and its description are kept.
    private static readonly string[] RoadsZipFiles = [InstalledRegionPack.RoadsManifestFileName, InstalledRegionPack.RoadsFileName, "ATTRIBUTION.md"];

    private static readonly Archive PackArchive = new("Das Kartenpaket", ManifestFileName, MaxUnpackedBytes);

    private static readonly Archive RoadsArchive = new("Das Straßennetz", InstalledRegionPack.RoadsManifestFileName, MaxRoadsUnpackedBytes);

    /// <summary>The vector tile schema this app styles: the Protomaps basemap, version 4.</summary>
    public const string VectorSchema = "protomaps-basemap";

    public const int VectorSchemaMajorVersion = 4;

    private readonly HttpClient _http;
    private readonly string _root;
    private readonly Uri _catalogUrl;
    private readonly Func<string, CancellationToken, Task<byte[]>> _sha256;

    /// <param name="http">Loads the catalogue and the packs.</param>
    /// <param name="root">The folder the packs are installed in.</param>
    /// <param name="catalogUrl">Another catalogue than the published one.</param>
    /// <param name="sha256">The SHA-256 of the file at a path. In a browser .NET keeps everything it
    /// hashes in memory until the end, so the web app brings the browser's own.</param>
    public RegionPackLibrary(HttpClient http, string root, Uri? catalogUrl = null, Func<string, CancellationToken, Task<byte[]>>? sha256 = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _http = http;
        _root = Path.GetFullPath(root);
        _catalogUrl = catalogUrl ?? DefaultCatalogUrl;
        _sha256 = sha256 ?? HashFileAsync;
    }

    public event EventHandler? InstalledChanged;

    public async Task<IReadOnlyList<RegionPackInfo>> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await DownloadAsync(
            _catalogUrl,
            buffer,
            MaxCatalogBytes,
            null,
            "Die Liste der Kartenpakete",
            cancellationToken);

        var json = System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        return RegionPackCatalogJson.Parse(json)
            ?? throw new RegionPackException("Die Liste der Kartenpakete ist beschädigt.");
    }

    public IReadOnlyList<InstalledRegionPack> GetInstalled()
    {
        if (!Directory.Exists(_root))
        {
            return [];
        }

        try
        {
            var packs = new List<InstalledRegionPack>();
            foreach (var folder in Directory.EnumerateDirectories(_root))
            {
                var slug = Path.GetFileName(folder);
                if (!RegionPackCatalogJson.IsSafeSlug(slug)
                    || !new JsonFileStore<RegionPackInfo>(Path.Join(folder, InfoFileName)).TryRead(out var info)
                    || !string.Equals(info.Slug, slug, StringComparison.Ordinal))
                {
                    continue;
                }

                // A folder from before the packs carried vector tiles has no map to draw; leaving
                // it out offers the pack for download again, which installs over it.
                var pack = new InstalledRegionPack(info, folder, HoldsRoadsOf(folder, info));
                if (File.Exists(pack.VectorTilesPath))
                {
                    packs.Add(pack);
                }
            }

            return packs.OrderBy(p => p.Info.Name, Formatting.NameOrder).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RegionPackException("Die installierten Kartenpakete sind nicht lesbar.", e);
        }
    }

    [SuppressMessage("Design", "CA1031", Justification = "Cleanup of a half-installed pack must not mask the failure that caused it; that failure is rethrown as a RegionPackException.")]
    public async Task<InstalledRegionPack> InstallAsync(RegionPackInfo pack, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var url = CheckedDownloadUrl(pack);
        var folder = PackFolder(pack.Slug);
        var zipPath = Path.Join(_root, $".{pack.Slug}.download");
        var staging = Path.Join(_root, $".{pack.Slug}.staging");
        var previous = Path.Join(_root, $".{pack.Slug}.previous");

        progress?.Report(0);
        try
        {
            Directory.CreateDirectory(_root);
            DeleteDirectory(staging);
            DeleteDirectory(previous);

            await using (var file = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                // Stryker disable once Statement : see Extract; the content is the same without it.
                file.SetLength(pack.SizeBytes);
                await DownloadAsync(url, file, pack.SizeBytes, progress, "Das Kartenpaket", cancellationToken);
            }

            if (!SameHash(await _sha256(zipPath, cancellationToken), pack.Sha256))
            {
                throw new RegionPackException("Das Kartenpaket ist beschädigt (Prüfsumme stimmt nicht). Erneut herunterladen.");
            }

            var declared = Unpack(zipPath, staging, pack);
            await CheckUnpackedAsync(PackArchive, zipPath, staging, UnpackedFiles, declared, cancellationToken);
            CheckBoundary(Path.Join(staging, InstalledRegionPack.BoundaryFileName));

            new JsonFileStore<RegionPackInfo>(Path.Join(staging, InfoFileName)).Write(pack);

            // Swap the folders so that a failure here leaves the older copy rather than nothing.
            if (Directory.Exists(folder))
            {
                Directory.Move(folder, previous);
            }

            Directory.Move(staging, folder);
            DeleteDirectory(previous);
            progress?.Report(1);
            InstalledChanged?.Invoke(this, EventArgs.Empty);
            return new InstalledRegionPack(pack, folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!Directory.Exists(folder) && Directory.Exists(previous))
            {
                try
                {
                    Directory.Move(previous, folder);
                }
                catch (Exception)
                {
                    // The original failure is what the user needs to read; it follows.
                }
            }

            throw new RegionPackException("Das Kartenpaket konnte nicht gespeichert werden. Freien Speicher prüfen.", e);
        }
        finally
        {
            TryDelete(zipPath);
            TryDeleteDirectory(staging);
        }
    }

    public async Task<InstalledRegionPack> InstallRoadsAsync(InstalledRegionPack pack, RegionPackRoads roads, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(roads);
        var url = CheckedRoadsUrl(roads);

        // The folder and the edition come from the disk, not from the caller: the graph has to fit
        // the map that is installed.
        var folder = PackFolder(pack.Info.Slug);
        RegionPackInfo? info;
        try
        {
            _ = new JsonFileStore<RegionPackInfo>(Path.Join(folder, InfoFileName)).TryRead(out info);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RegionPackException($"„{pack.Info.Name}“ ist nicht lesbar.", e);
        }

        if (info is null || !string.Equals(info.Slug, pack.Info.Slug, StringComparison.Ordinal))
        {
            throw new RegionPackException($"„{pack.Info.Name}“ ist nicht installiert. Erst das Kartenpaket laden.");
        }

        var zipPath = Path.Join(_root, $".{info.Slug}.roads.download");
        var staging = Path.Join(_root, $".{info.Slug}.roads.staging");
        progress?.Report(0);
        try
        {
            DeleteDirectory(staging);
            await using (var file = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                // Stryker disable once Statement : see Extract; the content is the same without it.
                file.SetLength(roads.SizeBytes);
                await DownloadAsync(url, file, roads.SizeBytes, progress, RoadsArchive.What, cancellationToken);
            }

            if (!SameHash(await _sha256(zipPath, cancellationToken), roads.Sha256))
            {
                throw new RegionPackException("Das Straßennetz ist beschädigt (Prüfsumme stimmt nicht). Erneut herunterladen.");
            }

            var declared = UnpackRoads(zipPath, staging, info);
            await CheckUnpackedAsync(RoadsArchive, zipPath, staging, [InstalledRegionPack.RoadsFileName], declared, cancellationToken);

            ReplaceRoads(staging, folder);
            progress?.Report(1);
            InstalledChanged?.Invoke(this, EventArgs.Empty);
            return new InstalledRegionPack(info, folder, HasRoads: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RegionPackException("Das Straßennetz konnte nicht gespeichert werden. Freien Speicher prüfen.", e);
        }
        finally
        {
            TryDelete(zipPath);
            TryDeleteDirectory(staging);
        }
    }

    public Task<RoadNetwork> GetRoadsAsync(InstalledRegionPack pack, GeoBox window, Fortbewegung mode, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(window);

        // The file is found from the slug, as every other path here is, not from the caller's folder.
        var folder = PackFolder(pack.Info.Slug);
        if (!HoldsRoadsOf(folder, pack.Info))
        {
            throw new RegionPackException(NoRoadsText(pack.Info.Name));
        }

        var path = Path.Join(folder, InstalledRegionPack.RoadsFileName);
        return Task.Run(() => RoadGraphFile.Read(path, window, mode, cancellationToken), cancellationToken);
    }

    /// <summary>What is said when a route is asked for where the road graph has not been loaded.</summary>
    public static string NoRoadsText(string packName) =>
        $"Für „{packName}“ ist kein Straßennetz geladen. Unter Einstellungen → Kartenpakete STRASSENNETZ LADEN.";

    public async Task<IReadOnlyList<WaterPoint>> GetWaterPointsAsync(InstalledRegionPack pack, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pack);
        byte[] json;
        try
        {
            if (new FileInfo(pack.WaterPath).Length > WaterPointsGeoJson.MaxFileBytes)
            {
                throw new RegionPackException("Die Wasserentnahmestellen des Kartenpakets sind zu groß und werden nicht gezeigt.");
            }

            json = await File.ReadAllBytesAsync(pack.WaterPath, cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RegionPackException("Die Wasserentnahmestellen des Kartenpakets sind nicht lesbar.", e);
        }

        return await Task.Run(() => WaterPointsGeoJson.Parse(json), cancellationToken)
            ?? throw new RegionPackException("Die Wasserentnahmestellen des Kartenpakets sind beschädigt.");
    }

    public void Remove(InstalledRegionPack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        try
        {
            DeleteDirectory(PackFolder(pack.Info.Slug));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RegionPackException($"„{pack.Info.Name}“ konnte nicht gelöscht werden. Wird die Karte gerade angezeigt?", e);
        }

        InstalledChanged?.Invoke(this, EventArgs.Empty);
    }

    // The slug was checked when the catalogue was read, but a pack can reach here from a pack.json
    // too, so the folder is contained again rather than trusted.
    private string PackFolder(string slug)
    {
        if (!RegionPackCatalogJson.IsSafeSlug(slug))
        {
            throw new RegionPackException("Das Kartenpaket hat einen ungültigen Namen.");
        }

        var folder = Path.GetFullPath(Path.Join(_root, slug));
        if (!folder.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new RegionPackException("Das Kartenpaket hat einen ungültigen Namen.");
        }

        return folder;
    }

    private static Uri CheckedDownloadUrl(RegionPackInfo pack)
    {
        if (!Uri.TryCreate(pack.DownloadUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            throw new RegionPackException("Das Kartenpaket hat keine gültige https-Adresse.");
        }

        if (pack.SizeBytes is <= 0 or > MaxPackBytes)
        {
            throw new RegionPackException($"Das Kartenpaket ist größer als {MaxPackBytes / (1024 * 1024)} MB und wird nicht geladen.");
        }

        return url;
    }

    private static Uri CheckedRoadsUrl(RegionPackRoads roads)
    {
        if (!Uri.TryCreate(roads.DownloadUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            throw new RegionPackException("Das Straßennetz hat keine gültige https-Adresse.");
        }

        if (roads.SizeBytes is <= 0 or > MaxRoadsBytes)
        {
            throw new RegionPackException($"Das Straßennetz ist größer als {MaxRoadsBytes / (1024 * 1024)} MB und wird nicht geladen.");
        }

        return url;
    }

    // Reads the body into target, refusing it as soon as it outgrows maxBytes -- a missing or
    // lying Content-Length must not let it grow without bound. Every byte also goes into hash.
    private async Task DownloadAsync(Uri url, Stream target, long maxBytes, IProgress<double>? progress, string what, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new RegionPackException($"{what} ist nicht abrufbar (HTTP {(int)response.StatusCode}).");
            }

            if (response.Content.Headers.ContentLength > maxBytes)
            {
                throw new RegionPackException($"{what} ist größer als angekündigt. Download abgebrochen.");
            }

            var total = response.Content.Headers.ContentLength ?? maxBytes;
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            var chunk = new byte[81920];
            long read = 0;
            int n;
            while ((n = await body.ReadAsync(chunk, cancellationToken)) > 0)
            {
                read += n;
                if (read > maxBytes)
                {
                    throw new RegionPackException($"{what} ist größer als angekündigt. Download abgebrochen.");
                }

                await target.WriteAsync(chunk.AsMemory(0, n), cancellationToken);
                progress?.Report(Math.Min(DownloadShare, (double)read / total * DownloadShare));
            }
        }
        catch (HttpRequestException e)
        {
            throw new RegionPackException($"{what} ist nicht erreichbar. Internetverbindung prüfen.", e);
        }
        catch (TaskCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient reports its own timeout as a cancellation nobody asked for.
            throw new RegionPackException($"{what} hat nicht rechtzeitig geantwortet. Später erneut versuchen.", e);
        }
    }

    // Unpacks the files this app reads under fixed names. pack.json comes first, so that every other file is read
    // only up to the size it declares: an entry that outgrows it is cut off where it lies, not at
    // the 2 GB cap. Returns what pack.json declares, for CheckUnpackedAsync.
    private static Dictionary<string, (long Bytes, string Sha256)> Unpack(string zipPath, string staging, RegionPackInfo pack)
    {
        Directory.CreateDirectory(staging);
        long total = 0;
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var names = zip.Entries.Select(e => e.FullName).ToList();
            if (!HoldsExactly(names, PackFiles))
            {
                throw PackArchive.Unexpected();
            }

            var manifestPath = Path.Join(staging, ManifestFileName);
            Extract(PackArchive, zip, ManifestFileName, manifestPath, MaxManifestBytes, ref total);
            var declared = ReadManifest(PackArchive, manifestPath, DataFiles, root =>
            {
                if (!root.TryGetProperty("slug", out var slug) || slug.ValueKind != JsonValueKind.String
                    || !string.Equals(slug.GetString(), pack.Slug, StringComparison.Ordinal))
                {
                    throw PackArchive.Damaged();
                }
            });

            // The vector tiles are the only map a pack has, so a schema this app cannot style is a
            // pack it cannot show.
            if (!StylesVectorMap(manifestPath))
            {
                throw PackArchive.NeedsNewerApp();
            }

            Extract(PackArchive, zip, "ATTRIBUTION.md", Path.Join(staging, "ATTRIBUTION.md"), MaxManifestBytes, ref total);
            foreach (var name in UnpackedFiles)
            {
                ExtractDeclared(PackArchive, zip, name, staging, declared, ref total);
            }

            return declared;
        }
        catch (InvalidDataException e)
        {
            throw new RegionPackException(PackArchive.Broken().Message, e);
        }
    }

    // Unpacks roads.json and roads.gpkg, the graph only up to the size roads.json declares and
    // only when that roads.json names the installed edition of the pack.
    private static Dictionary<string, (long Bytes, string Sha256)> UnpackRoads(string zipPath, string staging, RegionPackInfo pack)
    {
        Directory.CreateDirectory(staging);
        long total = 0;
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            if (!HoldsExactly(zip.Entries.Select(e => e.FullName).ToList(), RoadsZipFiles))
            {
                throw RoadsArchive.Unexpected();
            }

            var manifestPath = Path.Join(staging, InstalledRegionPack.RoadsManifestFileName);
            Extract(RoadsArchive, zip, InstalledRegionPack.RoadsManifestFileName, manifestPath, MaxManifestBytes, ref total);
            var declared = ReadManifest(RoadsArchive, manifestPath, [InstalledRegionPack.RoadsFileName], root =>
            {
                if (!IsEdition(root, pack))
                {
                    throw new RegionPackException("Das Straßennetz gehört zu einer anderen Ausgabe des Kartenpakets. Kartenpaket aktualisieren.");
                }
            });
            ExtractDeclared(RoadsArchive, zip, InstalledRegionPack.RoadsFileName, staging, declared, ref total);
            return declared;
        }
        catch (InvalidDataException e)
        {
            throw new RegionPackException(RoadsArchive.Broken().Message, e);
        }
    }

    // Puts the unpacked graph in the place of an older one, which comes back when a move fails. The
    // description goes first and comes back last, so a graph cut off half-way is never taken for
    // one that fits the pack.
    private static void ReplaceRoads(string staging, string folder)
    {
        var graph = Path.Join(folder, InstalledRegionPack.RoadsFileName);
        var manifest = Path.Join(folder, InstalledRegionPack.RoadsManifestFileName);
        var olderGraph = Path.Join(staging, "older.gpkg");
        var olderManifest = Path.Join(staging, "older.json");
        try
        {
            MoveIfThere(manifest, olderManifest);
            MoveIfThere(graph, olderGraph);
            File.Move(Path.Join(staging, InstalledRegionPack.RoadsFileName), graph);
            File.Move(Path.Join(staging, InstalledRegionPack.RoadsManifestFileName), manifest);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MoveIfThere(olderGraph, graph);
            MoveIfThere(olderManifest, manifest);
            throw;
        }
    }

    private static void MoveIfThere(string from, string to)
    {
        if (File.Exists(from))
        {
            File.Move(from, to, overwrite: true);
        }
    }

    // Whether a roads.json names this very edition of the pack: its slug and its version.
    private static bool IsEdition(JsonElement root, RegionPackInfo pack) =>
        root.TryGetProperty("slug", out var slug) && slug.ValueKind == JsonValueKind.String
        && string.Equals(slug.GetString(), pack.Slug, StringComparison.Ordinal)
        && root.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.Number
        && version.TryGetInt32(out var number) && number == pack.Version;

    // Whether the folder holds the road graph of the pack installed there. One of an older edition
    // stays on disk until the pack is replaced, but is not used.
    private static bool HoldsRoadsOf(string folder, RegionPackInfo pack)
    {
        var manifest = new FileInfo(Path.Join(folder, InstalledRegionPack.RoadsManifestFileName));
        if (!manifest.Exists || manifest.Length > MaxManifestBytes || !File.Exists(Path.Join(folder, InstalledRegionPack.RoadsFileName)))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(manifest.FullName));
            return doc.RootElement.ValueKind == JsonValueKind.Object && IsEdition(doc.RootElement, pack);
        }
        catch (JsonException)
        {
            // A damaged description counts as no graph: the row offers the download again.
            return false;
        }
    }

    // Checks the unpacked data files against the SHA-256 their manifest declares. The zip has done its
    // part and goes first: in the web app it would take up memory beside them.
    private async Task CheckUnpackedAsync(Archive archive, string zipPath, string staging, IReadOnlyList<string> names, Dictionary<string, (long Bytes, string Sha256)> declared, CancellationToken cancellationToken)
    {
        TryDelete(zipPath);
        foreach (var name in names)
        {
            if (!SameHash(await _sha256(Path.Join(staging, name), cancellationToken), declared[name].Sha256))
            {
                throw archive.Damaged();
            }
        }
    }

    private static async Task<byte[]> HashFileAsync(string path, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return await SHA256.HashDataAsync(file, cancellationToken);
    }

    // Unpacks one data file, which must have the size its manifest declares.
    private static void ExtractDeclared(Archive archive, ZipArchive zip, string name, string staging, Dictionary<string, (long Bytes, string Sha256)> declared, ref long total)
    {
        var bytes = declared[name].Bytes;
        if (Extract(archive, zip, name, Path.Join(staging, name), bytes, ref total) != bytes)
        {
            throw archive.Damaged();
        }
    }

    // Writes one entry, refusing it once it outgrows limit or the archive outgrows its cap.
    private static long Extract(Archive archive, ZipArchive zip, string name, string path, long limit, ref long total)
    {
        var entry = zip.GetEntry(name) ?? throw archive.Broken();
        using var source = entry.Open();
        using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

        // Its full size before it is filled. In the web app files are in memory, and one that grows is
        // copied over and over, which an older iPhone does not survive with a large road graph. A file
        // that turns out shorter does not match its size and SHA-256.
        // Stryker disable once all : the content is the same without it, in more memory.
        target.SetLength(Math.Min(entry.Length, Math.Min(limit, archive.MaxUnpackedBytes)));
        var chunk = new byte[81920];
        long bytes = 0;
        int n;
        while ((n = source.Read(chunk, 0, chunk.Length)) > 0)
        {
            bytes += n;
            total += n;
            if (total > archive.MaxUnpackedBytes)
            {
                throw archive.TooLarge();
            }

            if (bytes > limit)
            {
                throw archive.Damaged();
            }

            target.Write(chunk, 0, n);
        }

        return bytes;
    }

    // The archive's own description, pack.json or roads.json, must name what the catalogue offered
    // (checkIdentity throws otherwise) and declare a size and SHA-256 for each of names: a zip
    // swapped on the way, or built wrongly, is not installed.
    private static Dictionary<string, (long Bytes, string Sha256)> ReadManifest(Archive archive, string path, IReadOnlyList<string> names, Action<JsonElement> checkIdentity)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("formatVersion", out var format) || format.ValueKind != JsonValueKind.Number)
            {
                throw archive.Damaged();
            }

            if (!format.TryGetInt32(out var version) || version != RegionPackCatalogJson.FormatVersion)
            {
                throw archive.NeedsNewerApp();
            }

            checkIdentity(root);
            if (!root.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Object)
            {
                throw archive.Damaged();
            }

            var declared = new Dictionary<string, (long Bytes, string Sha256)>(StringComparer.Ordinal);
            foreach (var name in names)
            {
                if (!files.TryGetProperty(name, out var file) || file.ValueKind != JsonValueKind.Object
                    || !file.TryGetProperty("bytes", out var b) || b.ValueKind != JsonValueKind.Number
                    || !b.TryGetInt64(out var bytes) || bytes < 0
                    || !file.TryGetProperty("sha256", out var sha) || sha.ValueKind != JsonValueKind.String
                    || sha.GetString() is not { } sha256 || !RegionPackCatalogJson.IsSha256(sha256))
                {
                    throw archive.Damaged();
                }

                declared[name] = (bytes, sha256);
            }

            return declared;
        }
        catch (JsonException e)
        {
            throw new RegionPackException(archive.Damaged().Message, e);
        }
    }

    private static bool HoldsExactly(List<string> names, string[] expected) =>
        names.Count == expected.Length
        && names.Order(StringComparer.Ordinal).SequenceEqual(expected.Order(StringComparer.Ordinal), StringComparer.Ordinal);

    // Whether pack.json's vectorMap names the schema and major version this app's style is for.
    // Read after ReadManifest has accepted the file, so a malformed document is already refused.
    private static bool StylesVectorMap(string manifestPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(manifestPath));
        return doc.RootElement.TryGetProperty("vectorMap", out var vector) && vector.ValueKind == JsonValueKind.Object
            && vector.TryGetProperty("schema", out var schema) && schema.ValueKind == JsonValueKind.String
            && string.Equals(schema.GetString(), VectorSchema, StringComparison.Ordinal)
            && vector.TryGetProperty("schemaVersion", out var version) && version.ValueKind == JsonValueKind.String
            && version.GetString() is { } text
            && int.TryParse(text.Split('.')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            && major == VectorSchemaMajorVersion;
    }

    // The pack's area, as its zip carried it: it has to be an area, or the pack is not installed.
    private static void CheckBoundary(string path)
    {
        if (new FileInfo(path).Length > BoundaryGeoJson.MaxFileBytes || BoundaryGeoJson.Parse(File.ReadAllBytes(path)) is null)
        {
            throw new RegionPackException("Die Gebietsgrenze des Kartenpakets ist beschädigt.");
        }
    }

    private static bool SameHash(byte[] actual, string? expectedHex) =>
        RegionPackCatalogJson.IsSha256(expectedHex)
        && CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(expectedHex));

    private static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best-effort: a leftover temporary file is deleted by the next install before it starts.
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            DeleteDirectory(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best-effort: a leftover staging folder is deleted by the next install before it starts.
        }
    }

    // A zip the library unpacks, the pack or its road graph, by the words its failures are said in.
    private sealed record Archive(string What, string ManifestName, long MaxUnpackedBytes)
    {
        public RegionPackException Broken() => new($"{What} ist beschädigt.");

        public RegionPackException Damaged() => new($"{What} ist beschädigt ({ManifestName} passt nicht zum Inhalt).");

        public RegionPackException Unexpected() => new($"{What} hat einen unerwarteten Inhalt und wird nicht installiert.");

        public RegionPackException TooLarge() => new($"{What} ist entpackt zu groß und wird nicht installiert.");

        public RegionPackException NeedsNewerApp() => new($"{What} braucht eine neuere FwAssist-Version. FwAssist aktualisieren.");
    }
}
