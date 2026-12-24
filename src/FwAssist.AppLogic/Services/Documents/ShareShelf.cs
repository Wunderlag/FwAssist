using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FwAssist.Core;

namespace FwAssist.AppLogic.Services.Documents;

/// <summary>
/// Up to <see cref="MaxWehren"/> Wehren side by side, each in a folder of its own that a
/// <see cref="ShareLibrary"/> keeps. The folder is named by the link alone (a hash of server, token
/// and folder), never by anything the server said, so no server text becomes a path.
/// </summary>
public sealed partial class ShareShelf : IShareShelf
{
    /// <summary>Most Wehren the shelf holds.</summary>
    public const int MaxWehren = 5;

    private const string AlreadyThere = "Diese Wehr ist schon eingetragen.";

    private static readonly string TooManyWehren = $"Mehr als {Formatting.Number(MaxWehren)} Wehren werden nicht unterstützt.";

    private readonly HttpClient _http;
    private readonly string _root;
    private readonly TimeProvider _time;
    private readonly long _maxFileBytes = ShareLibrary.MaxFileBytes;
    private readonly long _maxTotalBytes = ShareLibrary.MaxTotalBytes;
    private readonly Dictionary<string, ShareLibrary> _libraries = new(StringComparer.Ordinal);

    /// <summary>
    /// A shelf with smaller caps than <see cref="ShareLibrary.MaxFileBytes"/> and
    /// <see cref="ShareLibrary.MaxTotalBytes"/>: for a host that holds a sync in memory until it is
    /// stored, as the browser does, and for tests, so a cap can be hit without a gigabyte.
    /// </summary>
    public ShareShelf(HttpClient http, string root, TimeProvider time, long maxFileBytes, long maxTotalBytes)
        : this(http, root, time)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFileBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxTotalBytes);
        _maxFileBytes = maxFileBytes;
        _maxTotalBytes = maxTotalBytes;
    }

    public ShareShelf(HttpClient http, string root, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(time);
        _http = http;
        _root = root;
        _time = time;
        Load();
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public IReadOnlyList<ShelfWehr> Wehren =>
        _libraries
            .Select(l => l.Value.Current is { } index ? new ShelfWehr(l.Key, index) : null)
            .OfType<ShelfWehr>()
            .OrderBy(w => w.Index.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.Id, StringComparer.Ordinal)
            .ToList();

    /// <inheritdoc />
    [SuppressMessage("Design", "CA1031", Justification = "Any failure of a first add reaches the caller as a ShareException, which the view model shows as its status.")]
    public async Task<SyncReport> AddAsync(NextcloudShareLink link, IProgress<ShelfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        var present = Wehren;
        var id = IdOf(link);
        if (_libraries.ContainsKey(id) ||
            present.Any(w => NextcloudShareLink.TryParse(w.Index.Link, out var existing) && existing.IsSameShare(link)))
        {
            throw new ShareException(AlreadyThere);
        }

        if (present.Count >= MaxWehren)
        {
            throw new ShareException(TooManyWehren);
        }

        var folder = ResolveFolder(id);

        // A folder already there holds a Wehr whose index could not be read: the add recovers it,
        // and a failed add leaves it as it was, since it may be the only copy of those documents.
        var existed = Directory.Exists(folder);
        var library = NewLibrary(folder);
        library.TotalBudget = BudgetFor(present, id);
        library.RefuseSkips = existed;
        SyncReport report;
        try
        {
            report = await library.SyncAsync(link, Relay(() => link.Host, progress), cancellationToken);
        }
        catch (Exception e) when (e is OperationCanceledException or ShareException)
        {
            // A first add leaves nothing of itself on the phone; the failure itself reaches the
            // caller unchanged.
            DeleteNew(folder, existed);
            throw;
        }
        catch (Exception e)
        {
            DeleteNew(folder, existed);
            throw new ShareException(ShareLibrary.DiskError, e);
        }

        _libraries[id] = library;
        Changed?.Invoke(this, EventArgs.Empty);
        return report;
    }

    /// <inheritdoc />
    [SuppressMessage("Design", "CA1031", Justification = "A Wehr that fails for any reason must not stop the others; the failure surfaces as an entry of ShelfSyncReport.Failed.")]
    public async Task<ShelfSyncReport> SyncAllAsync(IProgress<ShelfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var downloaded = 0;
        var removed = 0;
        var ignored = 0;
        var skipped = new List<string>();

        // By id: a Wehr renamed on its server during the update changes how the others are told
        // apart, so names are looked up when they are shown, not once at the start.
        var failed = new List<(string Id, string Message)>();
        var lastNames = new Dictionary<string, string>(StringComparer.Ordinal);
        string NameOf(string id)
        {
            if (ShelfNames.Of(Wehren).TryGetValue(id, out var name))
            {
                lastNames[id] = name;
            }

            return lastNames[id];
        }

        var any = false;
        try
        {
            foreach (var wehr in Wehren)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _ = NameOf(wehr.Id);
                if (!NextcloudShareLink.TryParse(wehr.Index.Link, out var link))
                {
                    failed.Add((wehr.Id, ShareLibrary.NotFoundMessage));
                    continue;
                }

                var library = _libraries[wehr.Id];
                library.TotalBudget = BudgetFor(Wehren, wehr.Id);
                try
                {
                    var report = await library.SyncAsync(link, Relay(() => NameOf(wehr.Id), progress), cancellationToken);
                    any = true;
                    downloaded += report.Downloaded;
                    removed += report.Removed;
                    ignored += report.Ignored;
                    skipped.AddRange(report.Skipped);

                    // Shown at once: the list must not offer this Wehr's old files while the next one loads.
                    Changed?.Invoke(this, EventArgs.Empty);
                }
                catch (ShareException e)
                {
                    failed.Add((wehr.Id, e.Message));
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    failed.Add((wehr.Id, ShareLibrary.DiskError));
                }
            }
        }
        finally
        {
            if (any)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        return new ShelfSyncReport(downloaded, removed, skipped, failed.Select(f => new ShelfFailure(NameOf(f.Id), f.Message)).ToList(), ignored);
    }

    /// <inheritdoc />
    public string PathOf(string id, SharedDocument document)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(document);
        if (!_libraries.TryGetValue(id, out var library))
        {
            throw new InvalidOperationException("Not a Wehr of this shelf.");
        }

        // Only a file the Wehr's current index lists, and only while it is there: a row listed
        // before an update may name a file that update has since replaced.
        var listed = library.Current?.Documents.Any(d =>
            string.Equals(d.Path, document.Path, StringComparison.Ordinal) &&
            string.Equals(d.LocalFile, document.LocalFile, StringComparison.Ordinal)) ?? false;
        var path = listed ? library.PathOf(document) : null;
        if (path is null || !File.Exists(path))
        {
            throw new InvalidOperationException("Not a document of this Wehr on the phone.");
        }

        return path;
    }

    /// <inheritdoc />
    public void Remove(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!_libraries.TryGetValue(id, out var library))
        {
            return;
        }

        var folder = ResolveFolder(id);
        try
        {
            // The index goes first, so a crash half way leaves a folder nobody lists.
            library.Remove();
            Directory.Delete(folder, recursive: true);
        }
        catch (IOException e)
        {
            throw new ShareException(ShareLibrary.DiskError, e);
        }
        catch (UnauthorizedAccessException e)
        {
            throw new ShareException(ShareLibrary.DiskError, e);
        }
        finally
        {
            // Gone from the shelf once its index is, even if deleting its files failed after that.
            if (library.Current is null)
            {
                _libraries.Remove(id);
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The folder name of a Wehr: sixteen hex characters of a hash of its server, token and folder.</summary>
    internal static string IdOf(NextcloudShareLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{link.Base}\n{link.Token}\n{link.RootPath}")))[..16];
    }

    // The total cap is the phone's, not a Wehr's: each Wehr may use what the others leave.
    private long BudgetFor(IReadOnlyList<ShelfWehr> wehren, string id) =>
        Math.Max(0, _maxTotalBytes - wehren.Where(w => w.Id != id).Sum(w => w.Index.Documents.Sum(d => d.Size)));

    private ShareLibrary NewLibrary(string folder) => new(_http, folder, _time, _maxFileBytes, _maxTotalBytes);

    // Reports where it is called: Progress<T> would post each report once more, after the caller may
    // have finished and cleared what it shows.
    // The name is looked up with every report, as the shelf names the Wehr at that moment.
    private static RelayProgress? Relay(Func<string> name, IProgress<ShelfProgress>? progress) =>
        progress is null ? null : new RelayProgress(name, progress);

    private sealed class RelayProgress(Func<string> name, IProgress<ShelfProgress> outer) : IProgress<SyncProgress>
    {
        public void Report(SyncProgress value) => outer.Report(new ShelfProgress(name(), value.Done, value.Total));
    }

    private static void DeleteNew(string folder, bool existed)
    {
        if (!existed)
        {
            TryDeleteFolder(folder);
        }
    }

    // A folder of the old single-share layout, or of a first add that crashed, is not a Wehr: the
    // files at the top and an id folder without an index go, anything else that is no id is left alone.
    private void Load()
    {
        try
        {
            if (!Directory.Exists(_root))
            {
                return;
            }

            // Listed first, so nothing is deleted unless the whole root could be read.
            var files = Directory.EnumerateFiles(_root).ToList();
            var directories = Directory.EnumerateDirectories(_root).ToList();
            foreach (var file in files)
            {
                TryDeleteFile(file);
            }

            foreach (var directory in directories)
            {
                LoadWehr(directory);
            }
        }
        catch (IOException)
        {
            // An unreadable root reads as an empty shelf and nothing is deleted; the next start tries again.
            _libraries.Clear();
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
            _libraries.Clear();
        }
    }

    private void LoadWehr(string directory)
    {
        var id = Path.GetFileName(directory);
        if (!IdPattern().IsMatch(id))
        {
            return;
        }

        var folder = ResolveFolder(id);
        var library = NewLibrary(folder);
        if (library.Current is not null)
        {
            _libraries[id] = library;
        }
        else if (!File.Exists(Path.Join(folder, "index.json")))
        {
            // No index at all: a first add that crashed. An index that cannot be read stays on disk.
            TryDeleteFolder(directory);
        }
    }

    private string ResolveFolder(string id)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_root));
        var full = Path.GetFullPath(Path.Join(root, id));
        if (!IdPattern().IsMatch(id) || !full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Not a folder of this shelf.");
        }

        return full;
    }

    private static void TryDeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (IOException)
        {
            // An id folder without an index is deleted again on the next start.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Left over from the old layout; nothing lists it and the next start tries again.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
        }
    }

    [GeneratedRegex("^[0-9a-f]{16}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IdPattern();
}
