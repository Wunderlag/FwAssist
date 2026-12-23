using System.Runtime.InteropServices.JavaScript;
using FwAssist.AppLogic.Services;

namespace FwAssist.App.Browser;

/// <summary>
/// <c>window.open</c> with <c>noopener</c>, http and https only. Limits on iOS Safari: a home-screen
/// web app shows the page in an in-app browser sheet; it must follow a tap, or Safari blocks it,
/// and with <c>noopener</c> a blocked window cannot be told from an opened one.
/// </summary>
internal sealed partial class BrowserExternalLinks : IExternalLinks
{
    public bool TryOpen(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return HttpUrlValidator.TryGetHttpUri(uri.AbsoluteUri, out var checkedUri) && Open(checkedUri.AbsoluteUri);
    }

    [JSImport("openLink", BrowserServicesModule.Name)]
    private static partial bool Open(string url);
}
