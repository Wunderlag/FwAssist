using System.Runtime.InteropServices.JavaScript;
using FwAssist.AppLogic.Services;

namespace FwAssist.App.Browser;

/// <summary>
/// A double beep through Web Audio and a short vibration through <c>navigator.vibrate</c>. Limits
/// on iOS Safari: there is no vibration at all; audio works only after a first tap on the page; the
/// ringer switch on silent is expected to mute it; nothing sounds while the app is in the background.
/// </summary>
internal sealed partial class BrowserAttentionSignal : IAttentionSignal
{
    public void Play() => PlaySignal();

    [JSImport("playSignal", BrowserServicesModule.Name)]
    private static partial void PlaySignal();
}
