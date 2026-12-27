using CommunityToolkit.Mvvm.ComponentModel;
using FwAssist.AppLogic.Helpers;
using FwAssist.AppLogic.Services;

namespace FwAssist.Helpers.Hydranten;

public sealed class HydrantenModule : IHelperModule
{
    public const string HelperId = "hydranten";

    /// <summary>Where the Einsatzstelle was kept before the vehicle took its place.</summary>
    public const string AlteEinsatzstelleKey = HelperId + ".einsatzstelle";

    public string Id => HelperId;

    public string Title => "Hydrantenkarte";

    public string Summary => "Hydranten an der Einsatzstelle finden.";

    public HelperCategory Category => HelperCategory.Brand;

    // Drawn for this app: an Überflurhydrant, its cap, body with two side outlets, and foot.
    // The launcher icon in the Android head draws the same path (Resources/drawable).
    public string IconPathData => "M10,2 H14 V4 H10 Z M8,5 H16 V7 H8 Z M9,8 H15 V19 H9 Z M5,10 H8 V13 H5 Z M16,10 H19 V13 H16 Z M7,20 H17 V22 H7 Z";

    // Up to 0.2.1 it was kept in the settings Android backs up: the next start takes it out of there.
    public IReadOnlyList<string> DeviceOnlyKeys => [AlteEinsatzstelleKey];

    public bool NeedsWholeWidth => true;

    public ObservableObject CreateViewModel(HelperServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        EraseEinsatzstelle(services.DeviceOnlySettings);
        return new HydrantenkarteViewModel(services.Maps, services.DeviceOnlySettings, services.Location, services.Compass, services.Time, services.Signal, services.ScreenReader, services.SystemSettings, services.OpenMapPacks, services.Awake, services.Ticker);
    }

    // Every distance once started at the Einsatzstelle. The vehicle stands elsewhere, so the spot is not taken over; it is Einsatz data no
    // button deletes any more, so it is blanked: IHelperSettings cannot remove a key.
    private static void EraseEinsatzstelle(IHelperSettings? settings)
    {
        if (settings?.Get(AlteEinsatzstelleKey) is { Length: > 0 })
        {
            settings.Set(AlteEinsatzstelleKey, string.Empty);
        }
    }
}
