using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FwAssist.AppLogic.Services;
using FwAssist.AppLogic.Services.Location;
using FwAssist.AppLogic.Services.Map;
using FwAssist.AppLogic.Services.Map.Routing;
using FwAssist.Core;
using FwAssist.Core.Map;

namespace FwAssist.Helpers.Hydranten;

/// <summary>
/// The Richtungspfeil: a large arrow from the phone's live position to one hydrant, turned by the
/// compass so it points the right way however the phone is held, with the distance still to go.
/// Unlike every other figure in the Hydrantenkarte it starts at the phone, not at the
/// vehicle, because it guides the person walking to the hydrant. The position is used here
/// and nowhere else: it is not stored and never leaves the device.
/// With the pack's road graph the arrow follows the way on foot rather than pointing through the
/// houses: it points at a spot <see cref="VorausMetres"/> ahead along the route, the distance is
/// what is left of the route, and the next turn is named (#60).
/// </summary>
public sealed partial class RichtungspfeilViewModel : ObservableObject
{
    /// <summary>Closer than this, in metres, the hydrant is reached: the phone signals it once and says so in large letters.</summary>
    public const double AngekommenMetres = 10;

    /// <summary>
    /// Only further than this, in metres, does a reached hydrant count as left again, so a GPS fix
    /// that wanders around <see cref="AngekommenMetres"/> does not signal the arrival over and over.
    /// </summary>
    public const double VerlassenMetres = 20;

    public const string SuchtText = "Suche GPS-Signal …";

    /// <summary>What the screen shows, and a screen reader says, within <see cref="AngekommenMetres"/> of the hydrant.</summary>
    public const string AngekommenText = "AM HYDRANTEN";

    public const string VerweigertText = "Ohne Standortfreigabe zeigt der Pfeil nichts. Freigabe in den Einstellungen des Telefons erteilen.";

    public const string AusgeschaltetText = "Standort ist ausgeschaltet. In den Einstellungen des Telefons einschalten.";

    public const string VerlorenText = "GPS-Signal verloren. Die Richtung kann veraltet sein.";

    public const string OhneKompassText = "Dieses Handy hat keinen Kompass. Richtung nach Himmelsrichtung gehen.";

    /// <summary>Said before the permission is asked for a second time, as Android wants it.</summary>
    public const string ErklaerungText = "Der Pfeil braucht den Standort des Handys, um zum Hydranten zu führen. Er wird nicht gespeichert und nicht gesendet.";

    /// <summary>Said under the arrow when only the approximate position is granted.</summary>
    public const string UngefaehrText = "Nur der ungefähre Standort ist freigegeben. Der Pfeil kann weit daneben zeigen.";

    public const string EinstellungenFehlerText = "Die Einstellungen des Telefons ließen sich nicht öffnen.";

    public const string FreigebenLabel = "STANDORT FREIGEBEN";
    public const string AppEinstellungenLabel = "ANDROID-EINSTELLUNGEN";
    public const string StandortEinschaltenLabel = "STANDORT EINSCHALTEN";
    public const string GenauLabel = "GENAUEN STANDORT ERLAUBEN";
    public const string ErneutLabel = "ERNEUT VERSUCHEN";

    /// <summary>Along a route the arrow points this far ahead of where the phone is on it, in metres.</summary>
    public const double VorausMetres = 25;

    /// <summary>Further off the route than this, in metres, for <see cref="AbseitsFixes"/> fixes in a row, the way is searched again.</summary>
    public const double AbseitsMetres = 30;

    /// <summary>One fix off the route may be the GPS; this many in a row are the walker.</summary>
    public const int AbseitsFixes = 2;

    /// <summary>Where no way was found, the next search waits until the phone has moved this far, in metres.</summary>
    public const double NeuSuchenMetres = 50;

    public const string KeinWegText = "Kein Weg zum Hydranten gefunden. Der Pfeil zeigt in Luftlinie.";

    /// <summary>A fix older than this no longer counts as where the phone is.</summary>
    public static readonly TimeSpan VerlorenNach = TimeSpan.FromSeconds(15);

    private readonly ILocationSource _location;
    private readonly ICompass? _compass;
    private readonly TimeProvider _time;
    private readonly IAttentionSignal? _signal;
    private readonly ISystemSettings? _systemSettings;
    private readonly Func<GeoPoint, CancellationToken, Task<Wegsuche>>? _wegfinder;

    // The route being followed, as a line; null while the arrow points in Luftlinie.
    private RouteCourse? _course;

    // Where the phone is along the route, in metres from its start.
    private double _along;

    // Fixes in a row further than AbseitsMetres off the route.
    private int _abseits;

    // Where the last search started; the next one after no way waits for NeuSuchenMetres from it.
    private GeoPoint? _letzteSuche;

    // A search is under way; and its count, so one that ends after a newer one or a stop is dropped.
    private bool _sucht;
    private int _sucheRun;

    // No search will do better: the road graph is missing or cannot be read.
    private bool _ohneStrassennetz;

    /// <param name="target">The hydrant to guide to.</param>
    /// <param name="location">The phone's position, while the arrow runs.</param>
    /// <param name="compass">Which way the phone points; null on a phone without one.</param>
    /// <param name="time">The clock a fix is judged old by.</param>
    /// <param name="signal">Played once on arrival.</param>
    /// <param name="screenReader">Says what changes that matters.</param>
    /// <param name="systemSettings">The way to Android's settings, for the permission and the position.</param>
    /// <param name="wegfinder">
    /// Searches the way on foot from a position to <paramref name="target"/>; null keeps the arrow
    /// in Luftlinie, as without the pack's road graph.
    /// </param>
    public RichtungspfeilViewModel(
        WaterPoint target,
        ILocationSource location,
        ICompass? compass = null,
        TimeProvider? time = null,
        IAttentionSignal? signal = null,
        IScreenReader? screenReader = null,
        ISystemSettings? systemSettings = null,
        Func<GeoPoint, CancellationToken, Task<Wegsuche>>? wegfinder = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(location);
        Target = target;
        _location = location;
        _compass = compass;
        _time = time ?? TimeProvider.System;
        _signal = signal;
        _systemSettings = systemSettings;
        _wegfinder = wegfinder;

        // The distance changes with every step and is not read out; that the arrow has a problem,
        // and that the hydrant is reached, are.
        screenReader.AnnounceChanges(this, nameof(Status), () => Status);
        screenReader.AnnounceChanges(this, nameof(Hinweis), () => Hinweis);
        screenReader.AnnounceChanges(this, nameof(IsArrived), () => IsArrived ? AngekommenText : null, atOnce: true);

        // The next turn is said once when it becomes the next, never its metres counting down.
        screenReader.AnnounceChanges(this, nameof(NaechsterSchritt), () => NaechsterSchritt is { } schritt ? Ansage(schritt) : null);
    }

    /// <summary>The hydrant the arrow points to.</summary>
    public WaterPoint Target { get; }

    /// <summary>The phone's last position; null until the first fix.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Metres))]
    [NotifyPropertyChangedFor(nameof(Bearing))]
    [NotifyPropertyChangedFor(nameof(ArrowAngle))]
    [NotifyPropertyChangedFor(nameof(ShowsArrow))]
    [NotifyPropertyChangedFor(nameof(DistanceText))]
    [NotifyPropertyChangedFor(nameof(DirectionText))]
    [NotifyPropertyChangedFor(nameof(AccuracyText))]
    [NotifyPropertyChangedFor(nameof(IsLost))]
    [NotifyPropertyChangedFor(nameof(Status))]
    [NotifyPropertyChangedFor(nameof(Luftlinie))]
    [NotifyPropertyChangedFor(nameof(LuftlinieText))]
    [NotifyPropertyChangedFor(nameof(SchrittText))]
    private GeoFix? _fix;

    /// <summary>The route on foot the arrow follows; null while it points in Luftlinie.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Metres))]
    [NotifyPropertyChangedFor(nameof(Bearing))]
    [NotifyPropertyChangedFor(nameof(ArrowAngle))]
    [NotifyPropertyChangedFor(nameof(ShowsArrow))]
    [NotifyPropertyChangedFor(nameof(DistanceText))]
    [NotifyPropertyChangedFor(nameof(DirectionText))]
    [NotifyPropertyChangedFor(nameof(LuftlinieText))]
    [NotifyPropertyChangedFor(nameof(SchrittText))]
    private Route? _weg;

    /// <summary>The next turn along <see cref="Weg"/>; null without a route or after the last turn.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SchrittText))]
    private RouteStep? _naechsterSchritt;

    /// <summary>Why the arrow points in Luftlinie although it could follow a way, in German; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hinweis))]
    private string? _wegHinweis;

    /// <summary>Which way the top of the phone points, from true north; null without a compass reading.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ArrowAngle))]
    [NotifyPropertyChangedFor(nameof(ShowsArrow))]
    [NotifyPropertyChangedFor(nameof(IsLost))]
    [NotifyPropertyChangedFor(nameof(Status))]
    private double? _heading;

    /// <summary>What came of asking for the position; null while it is being asked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    [NotifyPropertyChangedFor(nameof(Hinweis))]
    [NotifyPropertyChangedFor(nameof(ActionLabel))]
    private LocationAccess? _access;

    /// <summary>The reason for the permission is on screen, and STANDORT FREIGEBEN asks for it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    [NotifyPropertyChangedFor(nameof(ActionLabel))]
    private bool _isExplaining;

    /// <summary>Only the approximate position is granted: the arrow cannot be trusted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hinweis))]
    [NotifyPropertyChangedFor(nameof(ActionLabel))]
    private bool _isApproximate;

    /// <summary>Android's settings were opened; coming back, the user tries again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionLabel))]
    private bool _settingsOpened;

    /// <summary>Android's settings could not be opened.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hinweis))]
    private bool _settingsFailed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    private bool _hasCompass = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    private bool _isRunning;

    /// <summary>
    /// The hydrant is reached: the phone came within <see cref="AngekommenMetres"/> and has not
    /// since gone further than <see cref="VerlassenMetres"/>. The arrow stays, smaller, for the last metres.
    /// </summary>
    [ObservableProperty]
    private bool _isArrived;

    /// <summary>The straight line from the phone to the hydrant, in metres; null without a fix. It decides the arrival.</summary>
    public double? Luftlinie => Fix is { } fix ? Schlauchbedarf.Metres(fix.Position, Target.Position) : null;

    /// <summary>The distance still to go, in metres: what is left of the route, or the Luftlinie without one; null without a fix.</summary>
    public double? Metres => Fix is null ? null : _course is { } course ? Math.Max(0, course.Length - _along) : Luftlinie;

    /// <summary>
    /// Which way to go from the phone, in degrees from true north: to the spot <see cref="VorausMetres"/>
    /// ahead along the route, or straight to the hydrant without one; null without a fix.
    /// </summary>
    public double? Bearing => Fix is { } fix
        ? Peilung.Grad(fix.Position, _course is { } course ? course.At(_along + VorausMetres) : Target.Position)
        : null;

    /// <summary>How far the arrow turns clockwise from the top of the screen.</summary>
    public double ArrowAngle => Bearing is { } bearing && Heading is { } heading ? Peilung.Normalize(bearing - heading) : 0;

    /// <summary>
    /// The arrow is drawn: there is a fresh fix and a heading. It stays at the hydrant too, for the
    /// last metres. A heading only ever comes from a compass that started, so it also means there is one.
    /// </summary>
    public bool ShowsArrow => Bearing is not null && Heading is not null && !IsLost;

    /// <summary>The last fix is older than <see cref="VerlorenNach"/>; checked whenever a reading arrives.</summary>
    public bool IsLost => Fix is { } fix && _time.GetUtcNow() - fix.Time > VerlorenNach;

    /// <summary>"120 m"; null without a fix.</summary>
    public string? DistanceText => Metres is { } metres ? $"{Formatting.Number((int)Math.Round(metres))} m" : null;

    /// <summary>"Richtung NO (45°)", which also guides without a compass; null without a fix.</summary>
    public string? DirectionText => Bearing is { } bearing
        ? $"Richtung {Peilung.Himmelsrichtung(bearing)} ({Formatting.Number((int)Math.Round(bearing) % 360)}°)"
        : null;

    /// <summary>"Luftlinie 80 m" under the distance along a route; null without one.</summary>
    public string? LuftlinieText => _course is not null && Luftlinie is { } luftlinie
        ? $"Luftlinie {Formatting.Number((int)Math.Round(luftlinie))} m"
        : null;

    /// <summary>"In 40 m links, Hauptstraße": the next turn and how far it is; null without one.</summary>
    public string? SchrittText => NaechsterSchritt is { } schritt && Fix is not null
        ? $"In {Formatting.Number(Gerundet(schritt.AtMetres - _along))} m {Richtung(schritt.Kind)}{Strasse(schritt)}"
        : null;

    /// <summary>The way search running now, for a test to await; done when none runs.</summary>
    public Task Suche { get; private set; } = Task.CompletedTask;

    /// <summary>"GPS ± 8 m"; null without a fix.</summary>
    public string? AccuracyText => Fix is { } fix ? $"GPS ± {Formatting.Number((int)Math.Ceiling(fix.AccuracyMetres))} m" : null;

    /// <summary>What the user has to know, in German; null while the arrow simply works.</summary>
    public string? Status => Access switch
    {
        _ when IsExplaining => ErklaerungText,
        LocationAccess.Denied => VerweigertText,
        LocationAccess.SwitchedOff => AusgeschaltetText,
        _ when Fix is null => IsRunning ? SuchtText : null,
        _ when IsLost => VerlorenText,
        _ when !HasCompass => OhneKompassText,
        _ => null,
    };

    /// <summary>A second line under <see cref="Status"/>, in German: what limits the arrow while it works. Null for nothing.</summary>
    public string? Hinweis =>
        SettingsFailed ? EinstellungenFehlerText :
        IsApproximate && Access == LocationAccess.Granted ? UngefaehrText :
        WegHinweis;

    /// <summary>
    /// The label of the button that does something about <see cref="Status"/> or
    /// <see cref="Hinweis"/>: ask for the permission, open Android's settings, try again. Null when
    /// there is nothing to do.
    /// </summary>
    public string? ActionLabel => Aktion switch
    {
        PfeilAktion.Freigeben => FreigebenLabel,
        PfeilAktion.AppEinstellungen => AppEinstellungenLabel,
        PfeilAktion.StandortEinschalten => StandortEinschaltenLabel,
        PfeilAktion.Genau => GenauLabel,
        PfeilAktion.Erneut => ErneutLabel,
        _ => null,
    };

    // Without a way to Android's settings, or once they were opened, all that is left is to try again.
    private PfeilAktion Aktion => Access switch
    {
        _ when IsExplaining => PfeilAktion.Freigeben,
        LocationAccess.Denied or LocationAccess.SwitchedOff when SettingsOpened || _systemSettings is null => PfeilAktion.Erneut,
        LocationAccess.Denied => PfeilAktion.AppEinstellungen,
        LocationAccess.SwitchedOff => PfeilAktion.StandortEinschalten,
        LocationAccess.Granted when IsApproximate && _systemSettings is not null => PfeilAktion.Genau,
        _ => PfeilAktion.Keine,
    };

    /// <summary>Asks for the position and starts the GPS and the compass.</summary>
    public Task StartAsync(CancellationToken cancellationToken = default) => StartAsync(explained: false, cancellationToken);

    private async Task StartAsync(bool explained, CancellationToken cancellationToken = default)
    {
        if (IsRunning)
        {
            return;
        }

        SettingsOpened = false;
        SettingsFailed = false;

        // Refused once: Android wants the reason said before the dialog comes a second time.
        if (!explained && _location.NeedsExplanation)
        {
            Access = null;
            IsExplaining = true;
            return;
        }

        IsExplaining = false;
        IsRunning = true;
        Access = null;
        _location.FixChanged += OnFix;
        var access = await _location.StartAsync(cancellationToken);

        // Stopped while the permission dialog was open: the GPS must not run on.
        if (!IsRunning)
        {
            _location.FixChanged -= OnFix;
            _location.Stop();
            return;
        }

        Access = access;
        if (access != LocationAccess.Granted)
        {
            _location.FixChanged -= OnFix;
            IsRunning = false;

            // Refused, but Android would still ask: the reason, and the way back to the dialog.
            IsExplaining = access == LocationAccess.Denied && _location.NeedsExplanation;
            return;
        }

        IsApproximate = _location.IsApproximate;

        if (_compass is null)
        {
            HasCompass = false;
            return;
        }

        _compass.HeadingChanged += OnHeading;
        if (!_compass.Start())
        {
            _compass.HeadingChanged -= OnHeading;
            HasCompass = false;
        }
    }

    /// <summary>Stops the GPS and the compass. Stopping twice does nothing.</summary>
    public void Stop()
    {
        if (!IsRunning)
        {
            return;
        }

        IsRunning = false;
        _sucheRun++;
        _location.FixChanged -= OnFix;
        _location.Stop();
        if (_compass is not null)
        {
            _compass.HeadingChanged -= OnHeading;
            _compass.Stop();
        }
    }

    /// <summary>What the button under the status does: see <see cref="ActionLabel"/>.</summary>
    [RelayCommand]
    private async Task Action()
    {
        switch (Aktion)
        {
            case PfeilAktion.Freigeben:
                await StartAsync(explained: true);
                break;
            case PfeilAktion.Erneut:
                await StartAsync(explained: false);
                break;
            case PfeilAktion.AppEinstellungen:
                Opened(_systemSettings?.OpenAppSettings(), retry: true);
                break;
            case PfeilAktion.StandortEinschalten:
                Opened(_systemSettings?.OpenLocationSettings(), retry: true);
                break;
            case PfeilAktion.Genau:
                Opened(_systemSettings?.OpenAppSettings(), retry: false);
                break;
            default:
                break;
        }
    }

    // A page that opened leaves ERNEUT VERSUCHEN for the way back; one that did not says so.
    private void Opened(bool? opened, bool retry)
    {
        SettingsFailed = opened == false;
        SettingsOpened = opened == true && retry;
    }

    // The permission can change in Android's settings while the arrow runs, so each fix asks again.
    private void OnFix(object? sender, GeoFixEventArgs e)
    {
        IsApproximate = _location.IsApproximate;
        Fix = e.Fix;
    }

    // Arriving signals once; only leaving clearly, past VerlassenMetres, lets the next arrival signal again.
    partial void OnFixChanged(GeoFix? value)
    {
        if (value is not null)
        {
            Folgen(value.Position);
        }

        if (Luftlinie is not { } metres)
        {
            return;
        }

        // Stryker disable once Equality : exactly 10.000 or 20.000 m is not a distance a GPS fix lands on.
        if (!IsArrived && metres <= AngekommenMetres)
        {
            IsArrived = true;
            _signal?.Play();
        }
        else if (IsArrived && metres > VerlassenMetres)
        {
            IsArrived = false;
        }
    }

    // Places the phone on the route, and searches the way when there is none yet, or when the
    // walker has left the route for good.
    private void Folgen(GeoPoint position)
    {
        if (_wegfinder is null || _ohneStrassennetz)
        {
            return;
        }

        if (_course is { } course)
        {
            (_along, var off) = course.Project(position);
            _abseits = off > AbseitsMetres ? _abseits + 1 : 0;
            NaechsterSchritt = Weg?.Steps.FirstOrDefault(s => s.Kind is not (Abbiegung.Start or Abbiegung.Ziel) && s.AtMetres > _along);
            if (_abseits >= AbseitsFixes && !_sucht)
            {
                Suchen(position);
            }
        }
        else if (!_sucht && (_letzteSuche is not { } letzte || Schlauchbedarf.Metres(letzte, position) >= NeuSuchenMetres))
        {
            Suchen(position);
        }
    }

    private void Suchen(GeoPoint from)
    {
        if (_wegfinder is not { } wegfinder)
        {
            return;
        }

        _sucht = true;
        _letzteSuche = from;
        Suche = SuchenAsync(wegfinder, from, ++_sucheRun);
    }

    private async Task SuchenAsync(Func<GeoPoint, CancellationToken, Task<Wegsuche>> wegfinder, GeoPoint from, int run)
    {
        Wegsuche result;
        try
        {
            result = await wegfinder(from, CancellationToken.None);
        }
        finally
        {
            _sucht = false;
        }

        if (run != _sucheRun || !IsRunning)
        {
            return;
        }

        _course = result.Route is { } route ? new RouteCourse(route) : null;
        _abseits = 0;
        _ohneStrassennetz = result.Route is null && result.Hinweis is not null;
        WegHinweis = result.Route is null ? result.Hinweis ?? KeinWegText : null;
        Weg = result.Route;
        if (Fix is { } fix && _course is not null)
        {
            Folgen(fix.Position);
        }
        else
        {
            NaechsterSchritt = null;
        }
    }

    // Far off, a turn is said to the ten metres; the last twenty to the metre.
    private static int Gerundet(double metres) =>
        metres >= 20 ? (int)Math.Round(metres / 10) * 10 : Math.Max(0, (int)Math.Round(metres));

    private static string Ansage(RouteStep schritt)
    {
        var richtung = Richtung(schritt.Kind);
        return $"Als Nächstes {richtung}{Strasse(schritt)}";
    }

    private static string Strasse(RouteStep schritt) => schritt.Street is { } name ? $", {name}" : string.Empty;

    private static string Richtung(Abbiegung kind) => kind switch
    {
        Abbiegung.LeichtRechts => "leicht rechts",
        Abbiegung.Rechts => "rechts",
        Abbiegung.ScharfRechts => "scharf rechts",
        Abbiegung.LeichtLinks => "leicht links",
        Abbiegung.Links => "links",
        Abbiegung.ScharfLinks => "scharf links",
        Abbiegung.Wenden => "umkehren",
        _ => "geradeaus",
    };

    // A compass reads many times a second, so a heading is also when a fix is found out to be old.
    private void OnHeading(object? sender, HeadingEventArgs e)
    {
        Heading = e.Degrees;
        OnPropertyChanged(nameof(IsLost));
        OnPropertyChanged(nameof(ShowsArrow));
        OnPropertyChanged(nameof(Status));
    }

    private enum PfeilAktion
    {
        Keine,
        Freigeben,
        AppEinstellungen,
        StandortEinschalten,
        Genau,
        Erneut,
    }
}
