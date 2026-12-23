using System.Runtime.InteropServices.JavaScript;
using Avalonia.Threading;
using FwAssist.AppLogic.Services.Location;
using FwAssist.Core.Map;

namespace FwAssist.App.Browser;

/// <summary>
/// The position from <c>navigator.geolocation.watchPosition</c> with high accuracy, only while
/// something has started it and the page is visible. Limits on iOS Safari: a web app may ask for the
/// permission again after each start; a refusal cannot be asked about again, so
/// <see cref="NeedsExplanation"/> is never true; the browser does not say whether only the
/// approximate position is granted, so <see cref="IsApproximate"/> is never true and only the fix's
/// accuracy shows it; nothing arrives while the screen is off.
/// </summary>
internal sealed partial class BrowserLocationSource : ILocationSource
{
    // A less accurate fix does not replace a better one younger than this, as on Android.
    private static readonly TimeSpan KeepBetterFor = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _time;

    public BrowserLocationSource(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
    }

    public event EventHandler<GeoFixEventArgs>? FixChanged;

    public bool IsGranted => Granted();

    public bool NeedsExplanation => false;

    public bool IsApproximate => false;

    /// <summary>The last fix handed out; null before the first.</summary>
    public GeoFix? Last { get; private set; }

    public async Task<LocationAccess> StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var answer = await Start(OnPosition).WaitAsync(cancellationToken);
        return answer switch
        {
            "granted" => LocationAccess.Granted,
            "denied" => LocationAccess.Denied,
            _ => LocationAccess.SwitchedOff,
        };
    }

    public void Stop() => StopWatching();

    // Posted, so a fix reaches the view models through the dispatcher like any other UI work.
    private void OnPosition(JSObject position)
    {
        double latitude;
        double longitude;
        double accuracy;
        double age;
        bool earlier;
        using (position)
        {
            latitude = position.GetPropertyAsDouble("latitude");
            longitude = position.GetPropertyAsDouble("longitude");
            accuracy = position.GetPropertyAsDouble("accuracy");
            age = position.GetPropertyAsDouble("age");
            earlier = position.GetPropertyAsBoolean("earlier");
        }

        Dispatcher.UIThread.Post(() => Deliver(latitude, longitude, accuracy, TimeSpan.FromMilliseconds(age), earlier));
    }

    private void Deliver(double latitude, double longitude, double accuracyMetres, TimeSpan age, bool isEarlier)
    {
        if (GeoPoint.TryCreate(latitude, longitude) is not { } position)
        {
            return;
        }

        var accuracy = GeoFix.AccuracyAfter(accuracyMetres, age);
        var now = _time.GetUtcNow();
        if (Last is { } last && accuracy > last.AccuracyMetres && now - last.Time < KeepBetterFor)
        {
            return;
        }

        var fix = new GeoFix(position, accuracy, now, isEarlier);
        Last = fix;
        FixChanged?.Invoke(this, new GeoFixEventArgs(fix));
    }

    [JSImport("locationGranted", BrowserServicesModule.Name)]
    private static partial bool Granted();

    [JSImport("startLocation", BrowserServicesModule.Name)]
    private static partial Task<string> Start([JSMarshalAs<JSType.Function<JSType.Object>>] Action<JSObject> onFix);

    [JSImport("stopLocation", BrowserServicesModule.Name)]
    private static partial void StopWatching();
}
