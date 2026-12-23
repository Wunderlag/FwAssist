using System.Runtime.InteropServices.JavaScript;
using FwAssist.AppLogic.Services;

namespace FwAssist.App.Browser;

/// <summary>
/// The Screen Wake Lock API, taken again each time the page becomes visible while someone still
/// holds the screen. Limits: without the API nothing happens; a home-screen web app on iOS has it
/// working only from iOS 18.4; the system may refuse or drop the lock, for example to save the battery.
/// </summary>
internal sealed partial class BrowserScreenAwake : IScreenAwake
{
    private readonly HashSet<string> _holders = new(StringComparer.Ordinal);

    public void Hold(string holder)
    {
        ArgumentNullException.ThrowIfNull(holder);
        if (_holders.Add(holder))
        {
            SetAwake(true);
        }
    }

    public void Release(string holder)
    {
        ArgumentNullException.ThrowIfNull(holder);
        if (_holders.Remove(holder) && _holders.Count == 0)
        {
            SetAwake(false);
        }
    }

    [JSImport("setScreenAwake", BrowserServicesModule.Name)]
    private static partial void SetAwake(bool wanted);
}
