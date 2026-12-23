using System.Runtime.InteropServices.JavaScript;
using FwAssist.AppLogic.Services;

namespace FwAssist.App.Browser;

/// <summary>
/// Follows a <c>tel:</c> link, which opens the phone's dialer; iOS asks before it calls. Limit: a
/// browser does not say whether the device can telephone, so <see cref="TryDial"/> is true for any
/// <c>tel:</c> URI, also where nothing happens.
/// </summary>
internal sealed partial class BrowserPhoneDialer : IPhoneDialer
{
    public bool TryDial(Uri telUri)
    {
        ArgumentNullException.ThrowIfNull(telUri);

        // TelUri builds what comes here; anything else is not followed.
        return string.Equals(telUri.Scheme, "tel", StringComparison.Ordinal) && Dial(telUri.OriginalString);
    }

    [JSImport("dial", BrowserServicesModule.Name)]
    private static partial bool Dial(string telUri);
}
