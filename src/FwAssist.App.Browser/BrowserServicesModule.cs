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

    [JSImport("initLocation", Name)]
    private static partial Task InitLocationAsync();
}
