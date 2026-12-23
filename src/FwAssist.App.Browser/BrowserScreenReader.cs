using System.Runtime.InteropServices.JavaScript;
using FwAssist.AppLogic.Services;

namespace FwAssist.App.Browser;

/// <summary>
/// Speaks through an <c>aria-live="polite"</c> region, with the same wait as on Android. Limits: the
/// page cannot tell whether VoiceOver is on, and VoiceOver decides when, and whether, a change in a
/// polite region is read.
/// </summary>
internal sealed partial class BrowserScreenReader : IScreenReader
{
    public void Announce(string text, bool atOnce = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        AnnounceText(text, atOnce);
    }

    [JSImport("announce", BrowserServicesModule.Name)]
    private static partial void AnnounceText(string text, bool atOnce);
}
