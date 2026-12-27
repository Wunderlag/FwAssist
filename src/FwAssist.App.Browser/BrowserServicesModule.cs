using System.Runtime.InteropServices.JavaScript;

namespace FwAssist.App.Browser;

/// <summary>
/// <c>wwwroot/services.js</c>, the browser side of the platform services. It has to be loaded before
/// any of them is called.
/// </summary>
internal static partial class BrowserServicesModule
{
    public const string Name = "fwassist-services";

    public static async Task ImportAsync()
    {
        // The path is relative to _framework/dotnet.js.
        await JSHost.ImportAsync(Name, "../services.js");

        // The permission state is only to be had asynchronously, and IsGranted is not.
        await InitLocationAsync();
    }

    /// <summary>The SHA-256 of a file under /data, by the browser itself.</summary>
    /// <remarks>
    /// .NET's own SHA-256 in a browser collects all it is given in memory before it begins, and the
    /// memory of WebAssembly never shrinks: over München's road graph it took 190 MB.
    /// </remarks>
    public static async Task<byte[]> Sha256Async(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Convert.FromHexString(await Sha256HexAsync(path));
    }

    [JSImport("sha256OfFile", Name)]
    private static partial Task<string> Sha256HexAsync(string path);

    [JSImport("initLocation", Name)]
    private static partial Task InitLocationAsync();
}
