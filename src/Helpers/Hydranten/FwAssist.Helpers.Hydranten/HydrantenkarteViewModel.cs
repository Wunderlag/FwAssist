using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FwAssist.AppLogic.Helpers;
using FwAssist.AppLogic.Services;
using FwAssist.AppLogic.Services.Location;
using FwAssist.AppLogic.Services.Map;
using FwAssist.AppLogic.Services.Map.Routing;
using FwAssist.AppLogic.ViewModels;
using FwAssist.Core;
using FwAssist.Core.Map;

namespace FwAssist.Helpers.Hydranten;

/// <summary>
/// The Hydranten on the offline map, the vehicle that gets the water, pinned on it by a tap, under
/// the pin in the middle of the map or where the phone is, and the hydrants nearest to that pin with the B-Schläuche each takes. Every
/// distance starts at the vehicle, never at the phone's live position. The one exception is the
/// <see cref="RichtungspfeilViewModel"/>, which guides from the phone's live position to the chosen
/// hydrant. The pin is kept in <see cref="IHelperSettings"/>, so it survives the process being
/// killed during an Einsatz.
/// </summary>
public sealed partial class HydrantenkarteViewModel : ObservableObject, IHelperPage
{
    /// <summary>The question FZG LÖSCHEN asks.</summary>
    public const string LoeschenFrage = "Fahrzeugposition löschen?";

    /// <summary>Where the vehicle is kept, as "lat,lon" in invariant culture; empty for none.</summary>
    public const string FahrzeugKey = HydrantenModule.HelperId + ".fahrzeug";

    /// <summary>How many hydrants the list of the nearest offers.</summary>
    public const int NearestCount = 5;

    /// <summary>
    /// How many hydrants, nearest by Luftlinie, are measured along the ways for the list: one a
    /// little further off may be the nearer by hose.
    /// </summary>
    public const int RoutedCandidates = 20;

    /// <summary>
    /// The road graph is read this far around the vehicle, and no Schlauchweg is longer (#60):
    /// a hose line of more than 2 km is a Förderstrecke, no longer the nearest hydrant.
    /// </summary>
    public const double SchlauchwegMaxMetres = 2_000;

    /// <summary>The way on foot to a hydrant is searched in the box around the phone and the hydrant, this much wider to every side.</summary>
    public const double FussRandMetres = 500;

    /// <summary>A box wider than this, in metres, is no walk to a hydrant: the arrow keeps to the Luftlinie.</summary>
    public const double FussMaxMetres = 10_000;

    /// <summary>Said under the Richtungspfeil when the pack's road graph is not on the phone.</summary>
    public const string PfeilOhneStrassennetzText =
        "Ohne Straßennetz zeigt der Pfeil in Luftlinie. Unter Einstellungen → Kartenpakete STRASSENNETZ LADEN.";

    /// <summary>Said under the Richtungspfeil when the hydrant is too far for a way on foot.</summary>
    public const string PfeilZuWeitText = "Zu weit für einen Weg zu Fuß. Der Pfeil zeigt in Luftlinie.";

    /// <summary>Said where the distances stay Luftlinie because the pack's road graph is not on the phone.</summary>
    public const string OhneStrassennetzText =
        "Entfernungen in Luftlinie: kein Straßennetz geladen. Unter Einstellungen → Kartenpakete STRASSENNETZ LADEN.";

    /// <summary>Close enough that every hydrant around the pin shows as a flag with its numbers.</summary>
    public const int CloseZoom = 17;

    /// <summary>From this width on, in dp, a page wider than high has the list and the card beside the map: a tablet or a phone held sideways, or a phone unfolded.</summary>
    public const double SeiteAbBreite = 840;

    /// <summary>From this height on, in dp, a card fits under the list beside the map.</summary>
    public const double SeiteMitKarteAbHoehe = 660;

    /// <summary>From this width on, in dp, the list and the card stand beside each other under the map: a tablet held upright.</summary>
    public const double SpaltenAbBreite = 700;

    /// <summary>The least height, in dp, for that: the map keeps more than half of the page.</summary>
    public const double SpaltenAbHoehe = 800;

    public const string NoMapText = "Keine Karte auf diesem Gerät. Kartenpakete unter Einstellungen laden.";

    public const string NoPackForFahrzeugText = "Kein Kartenpaket für die Fahrzeugposition. Kartenpakete unter Einstellungen laden.";

    public const string PlacingText = "Fahrzeug setzen, das das Wasser bekommt: Karte unter die Markierung schieben oder auf die Karte tippen.";

    /// <summary>Said while a vehicle already set is moved: only the button sets it, no tap.</summary>
    public const string MovingText = "Fahrzeug verschieben: Karte unter die Markierung schieben, dann FAHRZEUG HIER SETZEN.";

    /// <summary>Said by a screen reader once STANDORT ÜBERNEHMEN has set the vehicle.</summary>
    public const string GesetztText = "Fahrzeug gesetzt.";

    /// <summary><see cref="StandortErklaerungText"/> for STANDORT ÜBERNEHMEN, which does store the spot.</summary>
    public const string FahrzeugErklaerungText = "STANDORT ÜBERNEHMEN braucht den Standort des Handys. Er wird nur als Fahrzeugposition auf diesem Handy gespeichert, bis du sie löschst, und nicht gesendet.";

    /// <summary>Said when only the approximate position is granted: too far off to measure a Schlauchweg from.</summary>
    public const string FahrzeugUngefaehrText = "Nur der ungefähre Standort ist freigegeben, zu ungenau für das Fahrzeug. Tippe auf die Karte oder erlaube den genauen Standort in den Einstellungen des Telefons.";

    public const string StandortSuchtText = "Suche Standort …";

    public const string StandortVerweigertText = "Ohne Standortfreigabe kann die Karte den eigenen Standort nicht zeigen. Freigabe in den Einstellungen des Telefons erteilen.";

    public const string StandortAusText = "Standort ist ausgeschaltet. In den Einstellungen des Telefons einschalten.";

    /// <summary>Said before the permission is asked for a second time, as Android wants it.</summary>
    public const string StandortErklaerungText = "MEIN STANDORT braucht den Standort des Handys, um ihn auf der Karte zu zeigen. Er wird nicht gespeichert und nicht gesendet.";

    /// <summary>Said under the dot when only the approximate position is granted.</summary>
    public const string StandortUngefaehrText = "Nur der ungefähre Standort ist freigegeben: der Punkt kann weit daneben liegen. Genauen Standort in den Einstellungen des Telefons erlauben.";

    /// <summary>A fix this close, in metres, ends the search; the dot then sits where the phone is.</summary>
    public const double GenauGenugMetres = 15;

    /// <summary>A circle no wider than the dot, in map pixels, is not drawn.</summary>
    public const double KreisMinDurchmesser = 18;

    public const string EinstellungenFehlerText = "Die Einstellungen des Telefons ließen sich nicht öffnen.";

    public const string KartenpaketeLabel = "ZU DEN KARTENPAKETEN";
    public const string FreigebenLabel = "STANDORT FREIGEBEN";
    public const string AppEinstellungenLabel = "ANDROID-EINSTELLUNGEN";
    public const string StandortEinschaltenLabel = "STANDORT EINSCHALTEN";

    /// <summary>How long a search for the phone waits for an accurate fix before it keeps the best it has.</summary>
    public static readonly TimeSpan SuchdauerMax = TimeSpan.FromSeconds(20);

    private readonly IRegionPackLibrary? _maps;
    private readonly IHelperSettings? _settings;
    private readonly ILocationSource? _location;
    private readonly ICompass? _compass;
    private readonly TimeProvider _time;
    private readonly IAttentionSignal? _signal;
    private readonly IScreenReader? _screenReader;
    private readonly ISystemSettings? _systemSettings;
    private readonly Action? _openSettings;
    private readonly IScreenAwake? _awake;
    private readonly ITicker? _ticker;
    private IReadOnlyList<InstalledRegionPack> _packs = [];

    // Counts the loads, so a slow one that finishes after a newer one does not overwrite it.
    private int _generation;

    // Count the routings of the list and of the card, so one that finishes late never overwrites
    // what a newer one, or the user closing the list, left.
    private int _listRun;
    private int _streckeRun;

    // The list the open card took the place of, for when the card is closed; empty for a hydrant
    // opened from the bare map.
    private IReadOnlyList<HydrantRow> _listBehindCard = [];

    // The ways around the vehicle last read, and for which pack edition and spot: reading
    // them again for every list and every card would take a moment each time.
    private (string Slug, int Version, GeoPoint From)? _networkKey;
    private RoadNetwork? _network;

    // Counts the locates. One that ended while its start was still awaited (a fix arrived, the page
    // was left, the Richtungspfeil took over) finds a newer count when the start returns.
    private int _locateRun;

    // When the running locate started, by the app's clock: it gives up refining after SuchdauerMax.
    private DateTimeOffset _locateStarted;

    // Ends the ticks that watch SuchdauerMax; null while no locate runs.
    private IDisposable? _suchTakt;

    // Whether the source has to be stopped once a start that was still awaited returns: yes after a
    // fix or leaving the page, no when the Richtungspfeil took the source over.
    private bool _stopWhenStarted;

    public HydrantenkarteViewModel(
        IRegionPackLibrary? maps,
        IHelperSettings? settings = null,
        ILocationSource? location = null,
        ICompass? compass = null,
        TimeProvider? time = null,
        IAttentionSignal? signal = null,
        IScreenReader? screenReader = null,
        ISystemSettings? systemSettings = null,
        Action? openSettings = null,
        IScreenAwake? awake = null,
        ITicker? ticker = null)
    {
        _maps = maps;
        _settings = settings;
        _location = location;
        _compass = compass;
        _time = time ?? TimeProvider.System;
        _signal = signal;
        _screenReader = screenReader;
        _systemSettings = systemSettings;
        _openSettings = openSettings;
        _awake = awake;
        _ticker = ticker;
        _fahrzeug = Rehydrate(settings?.Get(FahrzeugKey));
        _isPlacing = _fahrzeug is null;
        screenReader.AnnounceChanges(this, nameof(Status), () => Status);
        if (maps is not null)
        {
            maps.InstalledChanged += (_, _) => Reload();
        }

        Map.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MapViewport.Zoom))
            {
                OnPropertyChanged(nameof(StandortKreise));
            }
        };

        Reload();
        if (_fahrzeug is { } fahrzeug)
        {
            Map.ChangeViewCommand.Execute(new MapViewChange(fahrzeug, CloseZoom));
        }
    }

    public MapViewport Map { get; } = new();

    /// <summary>Every hydrant of the installed packs; Saugstellen and the like are left out.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NaechsteHydrantenCommand))]
    private IReadOnlyList<WaterPoint> _hydranten = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    [NotifyPropertyChangedFor(nameof(StatusActionLabel))]
    [NotifyPropertyChangedFor(nameof(HasFahrzeug))]
    [NotifyPropertyChangedFor(nameof(FahrzeugMarks))]
    [NotifyPropertyChangedFor(nameof(ShowsAbbrechen))]
    [NotifyCanExecuteChangedFor(nameof(NaechsteHydrantenCommand))]
    [NotifyCanExecuteChangedFor(nameof(FahrzeugVerschiebenCommand))]
    [NotifyCanExecuteChangedFor(nameof(FahrzeugLoeschenCommand))]
    [NotifyCanExecuteChangedFor(nameof(VerschiebenAbbrechenCommand))]
    private GeoPoint? _fahrzeug;

    /// <summary>The next tap on the map sets the vehicle.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    [NotifyPropertyChangedFor(nameof(StatusActionLabel))]
    [NotifyPropertyChangedFor(nameof(ShowsAbbrechen))]
    [NotifyPropertyChangedFor(nameof(ShowsActions))]
    [NotifyPropertyChangedFor(nameof(ShowsFahrzeugHier))]
    [NotifyPropertyChangedFor(nameof(ShowsFahrzeugSetzen))]
    [NotifyCanExecuteChangedFor(nameof(FahrzeugHierCommand))]
    [NotifyCanExecuteChangedFor(nameof(FahrzeugSetzenCommand))]
    [NotifyCanExecuteChangedFor(nameof(NaechsteHydrantenCommand))]
    [NotifyCanExecuteChangedFor(nameof(FahrzeugVerschiebenCommand))]
    [NotifyCanExecuteChangedFor(nameof(VerschiebenAbbrechenCommand))]
    private bool _isPlacing;

    /// <summary>
    /// STANDORT ÜBERNEHMEN was tapped: the fix the search ends with becomes the vehicle's position.
    /// It stays set over the explanation before the permission dialog and over a search that failed,
    /// until the vehicle is set or the user does something else.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsAbbrechen))]
    [NotifyCanExecuteChangedFor(nameof(FahrzeugHierCommand))]
    [NotifyCanExecuteChangedFor(nameof(VerschiebenAbbrechenCommand))]
    private bool _setztFahrzeug;

    /// <summary>FZG LÖSCHEN was tapped and waits for WIRKLICH LÖSCHEN or BEHALTEN.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsActions))]
    private bool _isConfirmingLoeschen;

    /// <summary>
    /// How far the open hydrant is from the vehicle, along the ways once they are measured;
    /// null without a card or a vehicle.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Schlauchweg))]
    [NotifyPropertyChangedFor(nameof(Rechenweg))]
    private HydrantRow? _strecke;

    /// <summary>Why the distances are Luftlinie, in German; null when they are measured along the ways.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtKartenpakete))]
    private string? _wegHinweis;

    /// <summary>The hydrant whose card is open; null for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    [NotifyPropertyChangedFor(nameof(KartenTitel))]
    [NotifyPropertyChangedFor(nameof(KartenLage))]
    [NotifyPropertyChangedFor(nameof(WeitereAngaben))]
    [NotifyPropertyChangedFor(nameof(HasWeitereAngaben))]
    [NotifyPropertyChangedFor(nameof(ShowsActions))]
    [NotifyPropertyChangedFor(nameof(ShowsPfeil))]
    [NotifyPropertyChangedFor(nameof(ShowsFahrzeugHier))]
    [NotifyPropertyChangedFor(nameof(ShowsFahrzeugSetzen))]
    [NotifyCanExecuteChangedFor(nameof(FahrzeugHierCommand))]
    [NotifyCanExecuteChangedFor(nameof(FahrzeugSetzenCommand))]
    [NotifyCanExecuteChangedFor(nameof(PfeilStartenCommand))]
    private WaterPoint? _selected;

    /// <summary>The Richtungspfeil while it guides to a hydrant; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPfeil))]
    [NotifyCanExecuteChangedFor(nameof(PfeilStartenCommand))]
    [NotifyCanExecuteChangedFor(nameof(StandortZeigenCommand))]
    private RichtungspfeilViewModel? _pfeil;

    /// <summary>The best fix the search for the phone found; null before that and after leaving the page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Standort))]
    [NotifyPropertyChangedFor(nameof(StandortGenauigkeit))]
    [NotifyPropertyChangedFor(nameof(StandortMarks))]
    [NotifyPropertyChangedFor(nameof(StandortKreise))]
    [NotifyPropertyChangedFor(nameof(StandortBadge))]
    [NotifyPropertyChangedFor(nameof(StandortName))]
    [NotifyCanExecuteChangedFor(nameof(StandortZeigenCommand))]
    private GeoFix? _standortFix;

    /// <summary>MEIN STANDORT, STANDORT ÜBERNEHMEN or the opening of the page waits for a fix.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StandortBadge))]
    [NotifyPropertyChangedFor(nameof(StandortName))]
    [NotifyCanExecuteChangedFor(nameof(StandortZeigenCommand))]
    [NotifyCanExecuteChangedFor(nameof(FahrzeugHierCommand))]
    [NotifyPropertyChangedFor(nameof(ZeigtSuche))]
    [NotifyPropertyChangedFor(nameof(ShowsAbbrechen))]
    [NotifyCanExecuteChangedFor(nameof(VerschiebenAbbrechenCommand))]
    private bool _isLocating;

    /// <summary>The full licence line of the map is open over it (#261).</summary>
    [ObservableProperty]
    private bool _zeigtQuellen;

    /// <summary>The wait for a fix started by coming to the page, which says nothing until MEIN STANDORT is tapped.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StandortZeigenCommand))]
    [NotifyPropertyChangedFor(nameof(ZeigtSuche))]
    private bool _isLocatingQuietly;

    /// <summary>What MEIN STANDORT has to say, in German; null when it has nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    [NotifyPropertyChangedFor(nameof(StatusActionLabel))]
    [NotifyPropertyChangedFor(nameof(CanDecline))]
    private string? _standortMeldung;

    /// <summary>The hydrants nearest the vehicle, closest first; empty until asked for.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNearest))]
    [NotifyPropertyChangedFor(nameof(Nummern))]
    [NotifyPropertyChangedFor(nameof(IsSpalten))]
    private IReadOnlyList<HydrantRow> _nearest = [];

    /// <summary>
    /// What the map has to show together: the vehicle and the hydrants offered for it. A new list
    /// moves the map there, when the list opens and when a hydrant's card closes back to it; null
    /// before the first one.
    /// </summary>
    [ObservableProperty]
    private IReadOnlyList<GeoPoint>? _uebersicht;

    /// <summary>How the page lays out the map, the list and the card; see <see cref="Passe"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSeite))]
    [NotifyPropertyChangedFor(nameof(IsRechts))]
    [NotifyPropertyChangedFor(nameof(IsSpalten))]
    [NotifyPropertyChangedFor(nameof(ShowsActions))]
    private Kartenanordnung _anordnung;

    /// <summary>Why the hydrants could not be read, in German; null when they could.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    [NotifyPropertyChangedFor(nameof(StatusActionLabel))]
    [NotifyPropertyChangedFor(nameof(ZeigtSuche))]
    private string? _loadError;

    public bool HasFahrzeug => Fahrzeug is not null;

    /// <summary>
    /// ABBRECHEN in the bar: a vehicle already set is being moved, and stays where it was, or the
    /// search for the first one's position runs.
    /// </summary>
    public bool ShowsAbbrechen => IsPlacing && (HasFahrzeug || (SetztFahrzeug && IsLocating));

    /// <summary>
    /// NÄCHSTE HYDRANTEN and the two Fzg buttons: not while placing, not while the question is
    /// open, and not while a hydrant's card is, whose one action is the Pfeil (#261), unless the
    /// page has room for both.
    /// </summary>
    public bool ShowsActions => !IsPlacing && !IsConfirmingLoeschen && (!HasSelected || ListeBleibt);

    /// <summary>The list, the card and the buttons stand in a column beside the map.</summary>
    public bool IsSeite => Anordnung is Kartenanordnung.Seite or Kartenanordnung.SeiteMitKarte;

    /// <summary>That column is on the right.</summary>
    public bool IsRechts => Anordnung == Kartenanordnung.Seite;

    /// <summary>The list stands beside the card and the buttons, under the map. Without a list the buttons get the whole width.</summary>
    public bool IsSpalten => Anordnung == Kartenanordnung.Spalten && HasNearest;

    /// <summary>
    /// STANDORT ÜBERNEHMEN in the bar: the vehicle is being placed on a map and the platform can
    /// tell where the phone is. Not over a hydrant's card, whose one action is the Pfeil (#261).
    /// </summary>
    public bool ShowsFahrzeugHier => ShowsFahrzeugSetzen && CanGuide;

    /// <summary>
    /// FAHRZEUG HIER SETZEN in the bar and the pin in the middle of the map: the vehicle is being
    /// placed on a map. The map is moved under the pin, which a finger does not cover as a tap would.
    /// Not over a hydrant's card, whose one action is the Pfeil (#261).
    /// </summary>
    public bool ShowsFahrzeugSetzen => IsPlacing && !HasSelected && HasMap;

    /// <summary>PFEIL ZUM HYDRANTEN in the bar: a hydrant is open and the platform can tell where the phone is (#261).</summary>
    public bool ShowsPfeil => HasSelected && CanGuide;

    /// <summary>The vehicle as a list of one, for the pin layer over the map; empty without one.</summary>
    public IReadOnlyList<GeoPoint> FahrzeugMarks => Fahrzeug is { } e ? [e] : [];

    public bool HasSelected => Selected is not null;

    /// <summary>The card's heading, "Überflurhydrant DN 150"; null without a card (#261).</summary>
    public string? KartenTitel => Selected is { } s ? HydrantRow.TitleOf(s) : null;

    /// <summary>"Gehweg · 2×B · privat": the card's one muted line; null without a card or when OSM says none of it.</summary>
    public string? KartenLage => Selected is { } s && WaterPointMarking.SecondaryText(s) is { Length: > 0 } lage ? lage : null;

    /// <summary>
    /// The rows of the card's WEITERE ANGABEN: what OSM holds beyond what <see cref="KartenTitel"/>
    /// and <see cref="KartenLage"/> already say, so nothing is said twice and nothing is lost.
    /// </summary>
    public IReadOnlyList<WaterPointDetail> WeitereAngaben => Selected is { } s ? [.. s.Details.Where(d => !SaysElsewhere(s, d))] : [];

    /// <summary>The card has <see cref="WeitereAngaben"/> to show.</summary>
    public bool HasWeitereAngaben => WeitereAngaben.Count > 0;

    /// <summary>The open hydrant's Schlauchweg for the line over the map, ending at the hydrant; empty without one.</summary>
    public IReadOnlyList<GeoPoint> Schlauchweg => Strecke?.Weg is { } weg ? [.. weg.Points, weg.Ziel] : [];

    /// <summary>SO WIRD GERECHNET on the card: the open hydrant's own numbers.</summary>
    public IReadOnlyList<string> Rechenweg => HydrantenRechenweg.Zeilen(Strecke);

    /// <summary>The hint says the road graph is missing, and the way to the Kartenpakete is there.</summary>
    public bool ZeigtKartenpakete => _openSettings is not null && WegHinweis == OhneStrassennetzText;

    /// <summary>The list's and the card's routing, for a test to await; done when nothing is measured.</summary>
    public Task Routing { get; private set; } = Task.CompletedTask;

    /// <summary>Where the phone was when MEIN STANDORT last found it; null before that and after leaving the page.</summary>
    public GeoPoint? Standort => StandortFix?.Position;

    /// <summary>How far off <see cref="Standort"/> may be, in metres; null without one.</summary>
    public double? StandortGenauigkeit => StandortFix?.AccuracyMetres;

    /// <summary>
    /// The circle of the fix's accuracy around the dot, as a list of one at the zoom on screen;
    /// empty without a fix and when the circle would hide under the dot.
    /// </summary>
    public IReadOnlyList<StandortKreis> StandortKreise
    {
        get
        {
            if (StandortFix is not { } fix)
            {
                return [];
            }

            var durchmesser = 2 * fix.AccuracyMetres / WebMercator.MetresPerPixel(fix.Position.Latitude, Map.Zoom);
            return durchmesser > KreisMinDurchmesser ? [new StandortKreis(fix.Position, durchmesser)] : [];
        }
    }

    /// <summary>
    /// "± 100 m" on MEIN STANDORT once the search has ended with a fix less accurate than
    /// <see cref="GenauGenugMetres"/>; null while it searches, with an accurate fix and without one.
    /// The circle on the map shows the same, so the sentence over the map is kept for a fix too
    /// poor to place on a way (#261).
    /// </summary>
    public string? StandortBadge =>
        !IsLocating && StandortFix is { AccuracyMetres: > GenauGenugMetres } fix ? $"± {Meter(fix.AccuracyMetres)} m" : null;

    /// <summary>What a screen reader says for MEIN STANDORT: the badge with it, as the eye reads them together.</summary>
    public string StandortName => StandortBadge is { } badge ? $"Mein Standort, auf {badge} genau" : "Mein Standort";

    /// <summary>The phone's located position as a list of one, for the dot over the map; empty without one.</summary>
    public IReadOnlyList<GeoPoint> StandortMarks => Standort is { } s ? [s] : [];

    public bool HasPfeil => Pfeil is not null;

    /// <summary>The platform can tell where the phone is, so the Richtungspfeil can be offered.</summary>
    public bool CanGuide => _location is not null;

    public bool HasNearest => Nearest.Count > 0;

    /// <summary>
    /// The number of each hydrant in the list of the nearest, for its flag on the map; null while
    /// the list is closed, so the Richtungspfeil, the bare map and, where it takes the list's place,
    /// the card show no numbers (#213).
    /// </summary>
    public IReadOnlyDictionary<WaterPoint, int>? Nummern =>
        HasNearest ? Nearest.ToDictionary<HydrantRow, WaterPoint, int>(r => r.Point, r => r.Nummer, ReferenceEqualityComparer.Instance) : null;

    /// <summary>At least one Kartenpaket is installed.</summary>
    public bool HasMap => _packs.Count > 0;

    /// <summary>What the user has to do next, or what is missing, in German; null when all is well.</summary>
    public string? Status =>
        LoadError
        ?? StandortMeldung
        ?? (!HasMap ? NoMapText :
            Fahrzeug is { } e && !_packs.Any(p => p.Info.Covers(e)) ? NoPackForFahrzeugText :
            IsPlacing && HasFahrzeug ? MovingText :
            IsPlacing ? PlacingText :
            null);

    /// <summary>
    /// The bar under <see cref="Status"/> runs: the user waits for a fix, or for an accurate one.
    /// Not for the search on opening the page, which says nothing, nor under another message.
    /// </summary>
    public bool ZeigtSuche => IsLocating && !IsLocatingQuietly && LoadError is null;

    /// <summary>
    /// The label of the button under <see cref="Status"/> that does something about it: to the
    /// Kartenpakete, to the permission, to Android's settings. Null when there is nothing to do, or
    /// no way there on this platform.
    /// </summary>
    public string? StatusActionLabel => Aktion switch
    {
        StatusAktion.Kartenpakete => KartenpaketeLabel,
        StatusAktion.Freigeben => FreigebenLabel,
        StatusAktion.AppEinstellungen => AppEinstellungenLabel,
        StatusAktion.StandortEinschalten => StandortEinschaltenLabel,
        _ => null,
    };

    /// <summary>The explanation before the permission dialog is on screen, and NICHT JETZT closes it.</summary>
    public bool CanDecline => StandortMeldung is StandortErklaerungText or FahrzeugErklaerungText;

    // What the button under the status does; it follows the same order as Status.
    private StatusAktion Aktion
    {
        get
        {
            if (LoadError is not null)
            {
                return StatusAktion.Keine;
            }

            return StandortMeldung switch
            {
                StandortErklaerungText or FahrzeugErklaerungText => StatusAktion.Freigeben,
                StandortVerweigertText or StandortUngefaehrText or FahrzeugUngefaehrText when _systemSettings is not null => StatusAktion.AppEinstellungen,
                StandortAusText when _systemSettings is not null => StatusAktion.StandortEinschalten,
                null when Status is NoMapText or NoPackForFahrzeugText && _openSettings is not null => StatusAktion.Kartenpakete,
                _ => StatusAktion.Keine,
            };
        }
    }

    /// <summary>The last load of the hydrants, for tests to await.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>A stored vehicle position, or null when there is none or the value is damaged.</summary>
    public static GeoPoint? Rehydrate(string? stored)
    {
        var parts = stored?.Split(',');
        return parts is { Length: 2 }
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude)
                ? GeoPoint.TryCreate(latitude, longitude)
                : null;
    }

    /// <summary>A point as <see cref="Rehydrate"/> reads it back.</summary>
    public static string Persisted(GeoPoint point)
    {
        ArgumentNullException.ThrowIfNull(point);
        return string.Create(CultureInfo.InvariantCulture, $"{point.Latitude:R},{point.Longitude:R}");
    }

    /// <summary>
    /// A tap on the map: sets the first vehicle while placing, does nothing while one is moved,
    /// otherwise opens the hydrant under it.
    /// </summary>
    [RelayCommand]
    private void Tap(GeoPoint? at)
    {
        if (at is null)
        {
            return;
        }

        if (IsPlacing)
        {
            // A vehicle being moved is set by FAHRZEUG HIER SETZEN alone: a finger that only meant
            // to move the map must not put it somewhere else.
            if (!HasFahrzeug)
            {
                Platziere(at);
            }

            return;
        }

        if (WaterPointLayer.At(Hydranten, at, Map.Zoom, Map.Rotation, Selected, Nummern) is { } hit)
        {
            Selected = hit;
            CoverList();
        }
        else
        {
            KarteSchliessen();
        }
    }

    /// <summary>FAHRZEUG HIER SETZEN: the vehicle is pinned under the pin in the middle of the map.</summary>
    [RelayCommand(CanExecute = nameof(ShowsFahrzeugSetzen))]
    private void FahrzeugSetzen() => Platziere(Map.Center);

    // The user's own choice of the spot, by a tap or under the pin in the middle.
    private void Platziere(GeoPoint at)
    {
        SetzeFahrzeug(at);

        // The map is on the pin now; a late fix of the search on opening must not pull it away,
        // nor one of STANDORT ÜBERNEHMEN replace what the user chose.
        if (IsLocatingQuietly)
        {
            CancelLocate(stop: true);
        }

        VerwerfeFahrzeugSuche();
    }

    private void SetzeFahrzeug(GeoPoint at)
    {
        Fahrzeug = at;
        IsPlacing = false;
        Nearest = [];
        Selected = null;
        _settings?.Set(FahrzeugKey, Persisted(at));
        Map.ChangeViewCommand.Execute(new MapViewChange(at, Math.Max(Map.Zoom, CloseZoom)));
    }

    private bool CanFahrzeugHier => ShowsFahrzeugHier && !(IsLocating && SetztFahrzeug);

    /// <summary>
    /// STANDORT ÜBERNEHMEN: the vehicle is pinned where the phone is now, once a fix is accurate to
    /// <see cref="GenauGenugMetres"/>, or after <see cref="SuchdauerMax"/> with the best one if that
    /// is good enough to place on a way. The pin does not follow the phone afterwards. Asks for the
    /// location permission the first time.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanFahrzeugHier))]
    private Task FahrzeugHier()
    {
        SetztFahrzeug = true;
        if (!IsLocating)
        {
            return LocateAsync(explained: false, quiet: false);
        }

        // The search already running, such as the one on opening the page, gets its full time again.
        // What it found so far may be from the drive here.
        _locateStarted = _time.GetUtcNow();
        if (StandortFix is { } soFar)
        {
            StandortFix = soFar with { IsEarlier = true };
        }

        MeldeSuche();
        return Task.CompletedTask;
    }

    // A running search speaks from now on.
    private void MeldeSuche()
    {
        IsLocatingQuietly = false;
        StandortMeldung = StandortFix is { } fix ? StandortVerfeinertText(fix.AccuracyMetres) : StandortSuchtText;
    }

    // Drops STANDORT ÜBERNEHMEN, its search and what it had to say; a MEIN STANDORT is left alone.
    private void VerwerfeFahrzeugSuche()
    {
        if (!SetztFahrzeug)
        {
            return;
        }

        SetztFahrzeug = false;
        CancelLocate(stop: true);
        StandortMeldung = null;
    }

    // The page has room for the list and a hydrant's card at once.
    private bool ListeBleibt => Anordnung is Kartenanordnung.SeiteMitKarte or Kartenanordnung.Spalten;

    /// <summary>
    /// Lays the page out for its size, in dp. A tablet turned while a hydrant is open keeps the
    /// card, and the list comes back beside it or goes behind it.
    /// </summary>
    public void Passe(double width, double height) => Anordnung = AnordnungFuer(width, height);

    /// <summary>The layout for a page of <paramref name="width"/> by <paramref name="height"/> dp.</summary>
    public static Kartenanordnung AnordnungFuer(double width, double height)
    {
        if (width >= SeiteAbBreite && width > height)
        {
            return height >= SeiteMitKarteAbHoehe ? Kartenanordnung.SeiteMitKarte : Kartenanordnung.Seite;
        }

        return width >= SpaltenAbBreite && height >= SpaltenAbHoehe ? Kartenanordnung.Spalten : Kartenanordnung.Gestapelt;
    }

    partial void OnAnordnungChanged(Kartenanordnung value)
    {
        if (!HasSelected)
        {
            return;
        }

        if (!ListeBleibt)
        {
            CoverList();
        }
        else if (_listBehindCard.Count > 0)
        {
            Nearest = _listBehindCard;
            _listBehindCard = [];
        }
    }

    // The card takes the list's place: both open together leave no map on a small phone (#129).
    private void CoverList()
    {
        if (HasNearest && !ListeBleibt)
        {
            _listBehindCard = Nearest;
            Nearest = [];
        }
    }

    private bool CanVerschieben => HasFahrzeug && !IsPlacing;

    /// <summary>
    /// The vehicle is placed again. The map goes to where it stands, close enough to tell one spot
    /// from the next, so the pin in the middle starts on it and the map is moved from there. The list of the nearest closes: it was measured from
    /// the spot the vehicle is about to leave.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanVerschieben))]
    private void FahrzeugVerschieben()
    {
        if (Fahrzeug is not { } from)
        {
            return;
        }

        // Only a page with room for both offers it beside a card; the bar is the vehicle's now. Not
        // KarteSchliessen: that would move the map to the list, which closes too.
        Selected = null;
        Nearest = [];
        IsPlacing = true;
        Map.ChangeViewCommand.Execute(new MapViewChange(from, Math.Max(Map.Zoom, CloseZoom)));
    }

    /// <summary>Leaves the vehicle where it was; without one yet, ends the search for its position.</summary>
    [RelayCommand(CanExecute = nameof(ShowsAbbrechen))]
    private void VerschiebenAbbrechen()
    {
        IsPlacing = !HasFahrzeug;
        VerwerfeFahrzeugSuche();
    }

    /// <summary>
    /// Asks first. The vehicle is Einsatz data, and FZG LÖSCHEN sits beside FZG VERSCHIEBEN
    /// in the same size (#129).
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasFahrzeug))]
    private void FahrzeugLoeschen()
    {
        // Only a page with room for both offers it beside a card; the bar is the question's now.
        KarteSchliessen();
        IsConfirmingLoeschen = true;
        _screenReader?.Announce(LoeschenFrage);
    }

    /// <summary>BEHALTEN: the vehicle stays.</summary>
    [RelayCommand]
    private void FahrzeugBehalten() => IsConfirmingLoeschen = false;

    /// <summary>WIRKLICH LÖSCHEN.</summary>
    [RelayCommand]
    private void FahrzeugWirklichLoeschen()
    {
        if (!IsConfirmingLoeschen)
        {
            return;
        }

        IsConfirmingLoeschen = false;
        Fahrzeug = null;
        IsPlacing = true;
        Nearest = [];
        _settings?.Set(FahrzeugKey, string.Empty);
    }

    private bool CanNaechste => HasFahrzeug && !IsPlacing && Hydranten.Count > 0;

    /// <summary>Lists the <see cref="NearestCount"/> hydrants closest to the vehicle.</summary>
    [RelayCommand(CanExecute = nameof(CanNaechste))]
    private void NaechsteHydranten()
    {
        if (Fahrzeug is not { } from)
        {
            return;
        }

        // The list takes an open card's place; see Tap.
        Selected = null;

        // The Luftlinie at once; the Schlauchweg replaces it as soon as it is measured.
        var candidates = Hydranten
            .Select(h => new HydrantRow(h, Luftlinie(from, h)))
            .OrderBy(r => r.Metres)
            .Take(RoutedCandidates)
            .ToList();
        Nearest = Numbered(candidates);
        ZeigeUebersicht(from, Nearest);
        Routing = RouteListAsync(from, candidates, ++_listRun);
    }

    /// <summary>The way to the Kartenpakete, from the hint that the road graph is missing.</summary>
    [RelayCommand]
    private void KartenpaketeOeffnen() => _openSettings?.Invoke();

    private static int Luftlinie(GeoPoint from, WaterPoint to) => (int)Math.Round(Schlauchbedarf.Metres(from, to.Position));

    private static List<HydrantRow> Numbered(IEnumerable<HydrantRow> rows) =>
        rows.Take(NearestCount).Select((r, i) => r with { Nummer = i + 1 }).ToList();

    // Measures the candidates along the ways and lists the nearest by hose: those with a Schlauchweg
    // first, then those without one by Luftlinie.
    private async Task RouteListAsync(GeoPoint from, List<HydrantRow> candidates, int run)
    {
        var routes = await RoutesAsync(from, candidates.Select(c => c.Point.Position).ToList());
        if (routes is null || run != _listRun)
        {
            return;
        }

        var measured = Numbered(candidates
            .Select((c, i) => routes[i] is { } route ? c with { WegMetres = (int)Math.Round(route.TotalMetres), Weg = route } : c)
            .OrderBy(r => !r.HasWeg)
            .ThenBy(r => r.WegMetres ?? r.Metres));
        if (HasNearest)
        {
            // Measured along the ways, other hydrants may be the nearest: only then the map moves again,
            // and not away from a hydrant whose card is open beside the list.
            var others = measured.Any(m => !Nearest.Any(n => ReferenceEquals(n.Point, m.Point)));
            Nearest = measured;
            if (others && !HasSelected)
            {
                ZeigeUebersicht(from, measured);
            }
        }
        else if (_listBehindCard.Count > 0)
        {
            _listBehindCard = measured;
        }
    }

    // Moves the map to the vehicle and the hydrants of the list.
    private void ZeigeUebersicht(GeoPoint from, IReadOnlyList<HydrantRow> rows) =>
        Uebersicht = [from, .. rows.Select(r => r.Point.Position)];

    // The card's distance: the Luftlinie at once, the Schlauchweg once measured.
    private void UpdateStrecke(HydrantRow? known = null)
    {
        var run = ++_streckeRun;
        if (Selected is not { } hydrant || Fahrzeug is not { } from)
        {
            Strecke = null;
            return;
        }

        Strecke = known ?? new HydrantRow(hydrant, Luftlinie(from, hydrant));
        if (!Strecke.HasWeg)
        {
            Routing = RouteStreckeAsync(from, Strecke, run);
        }
    }

    private async Task RouteStreckeAsync(GeoPoint from, HydrantRow row, int run)
    {
        var routes = await RoutesAsync(from, [row.Point.Position]);
        if (routes?[0] is { } route && run == _streckeRun)
        {
            Strecke = row with { WegMetres = (int)Math.Round(route.TotalMetres), Weg = route };
        }
    }

    // The way on foot from the phone to the hydrant the Richtungspfeil guides to, read in the box
    // around both. A failure becomes the reason the arrow keeps to the Luftlinie.
    private async Task<Wegsuche> FussWegAsync(GeoPoint from, WaterPoint target, CancellationToken cancellationToken)
    {
        if (_maps is null || _packs.FirstOrDefault(p => p.Info.Covers(target.Position)) is not { HasRoads: true } pack)
        {
            return new Wegsuche(null, PfeilOhneStrassennetzText);
        }

        var window = GeoBox.Spanning(from, target.Position, FussRandMetres);
        if (window.SpanMetres > FussMaxMetres)
        {
            return new Wegsuche(null, PfeilZuWeitText);
        }

        try
        {
            var network = await _maps.GetRoadsAsync(pack, window, Fortbewegung.ZuFuss, cancellationToken);
            return new Wegsuche(await Task.Run(() => Router.Find(network, from, target.Position, Fortbewegung.ZuFuss), cancellationToken));
        }
        catch (RegionPackException e)
        {
            return new Wegsuche(null, e.Message);
        }
    }

    // The routes on foot from the vehicle, which is also where a hose is laid; null, and the
    // reason in WegHinweis, when there is no road graph to measure on.
    private async Task<IReadOnlyList<Route?>?> RoutesAsync(GeoPoint from, IReadOnlyList<GeoPoint> targets)
    {
        if (_maps is null || _packs.FirstOrDefault(p => p.Info.Covers(from)) is not { } pack)
        {
            return null;
        }

        if (!pack.HasRoads)
        {
            WegHinweis = OhneStrassennetzText;
            return null;
        }

        try
        {
            var key = (pack.Info.Slug, pack.Info.Version, from);
            if (_network is not { } network || _networkKey != key)
            {
                network = await _maps.GetRoadsAsync(pack, GeoBox.Around(from, SchlauchwegMaxMetres), Fortbewegung.ZuFuss);
                (_network, _networkKey) = (network, key);
            }

            var routes = await Task.Run(() => Router.FindMany(network, from, targets, Fortbewegung.ZuFuss, SchlauchwegMaxMetres));
            WegHinweis = null;
            return routes;
        }
        catch (RegionPackException e)
        {
            WegHinweis = e.Message;
            return null;
        }
    }

    /// <summary>The user's choice from the list: its card opens and the map moves to it.</summary>
    [RelayCommand]
    private void Waehle(HydrantRow? row)
    {
        if (row is null)
        {
            return;
        }

        Selected = row.Point;
        UpdateStrecke(row);
        CoverList();
        Map.ChangeViewCommand.Execute(new MapViewChange(row.Point.Position, Math.Max(Map.Zoom, CloseZoom)));
    }

    private bool CanPfeilStarten => _location is not null && Selected is not null && Pfeil is null;

    /// <summary>Opens the Richtungspfeil to the open hydrant; asks for the location permission the first time.</summary>
    [RelayCommand(CanExecute = nameof(CanPfeilStarten))]
    private async Task PfeilStarten()
    {
        if (_location is null || Selected is not { } target)
        {
            return;
        }

        // The arrow takes the one position source over; a locate still waiting gives it up.
        SetztFahrzeug = false;
        CancelLocate(stop: false);
        var pfeil = new RichtungspfeilViewModel(
            target,
            _location,
            _compass,
            _time,
            _signal,
            _screenReader,
            _systemSettings,
            (from, cancellationToken) => FussWegAsync(from, target, cancellationToken));
        Pfeil = pfeil;
        await pfeil.StartAsync();
    }

    /// <summary>Closes the Richtungspfeil and stops the GPS and the compass.</summary>
    [RelayCommand]
    private void PfeilBeenden()
    {
        Pfeil?.Stop();
        Pfeil = null;
    }

    partial void OnSelectedChanged(WaterPoint? value)
    {
        // A hydrant opened over WIRKLICH LÖSCHEN? answers it with no: the bar is the Pfeil's now, and
        // a question left open would stand beside it (#261).
        if (value is not null)
        {
            IsConfirmingLoeschen = false;
        }
        else
        {
            _listBehindCard = [];
        }

        UpdateStrecke();
    }

    partial void OnFahrzeugChanged(GeoPoint? value)
    {
        // Its distances were measured from the old one.
        _listBehindCard = [];
        UpdateStrecke();
    }

    // The arrow is followed on foot, with the phone in the hand and no finger on it: the screen
    // must not go dark on the way, which would also stop the GPS (#129).
    partial void OnPfeilChanged(RichtungspfeilViewModel? value)
    {
        if (value is null)
        {
            _awake?.Release(HydrantenModule.HelperId);
        }
        else
        {
            _awake?.Hold(HydrantenModule.HelperId);
        }
    }

    /// <summary>
    /// Coming to the page without a vehicle shows where the phone is, as MEIN STANDORT would
    /// (#180). Only with the permission already granted: opening the map never brings up Android's
    /// dialog, and says nothing when no position comes. With a vehicle the map stays on it,
    /// because every distance is measured from there.
    /// </summary>
    public void Enter()
    {
        if (_location is { IsGranted: true } && Fahrzeug is null && Pfeil is null && !IsLocating)
        {
            // Nothing to surface: a quiet locate ends without a message by design, and a fix
            // arrives through OnStandortFix.
            _ = LocateAsync(explained: true, quiet: true);
        }
    }

    /// <summary>Leaving the page stops the GPS and the compass: they must not run on unseen.</summary>
    public void Leave()
    {
        PfeilBeenden();
        VerwerfeFahrzeugSuche();
        CancelLocate(stop: true);
        StandortFix = null;
        ZeigtQuellen = false;
    }

    public bool CanGoBack => HasPfeil || ZeigtQuellen || HasSelected;

    /// <summary>
    /// Back ends the Richtungspfeil, which covers the card, then closes the map's sources, then the
    /// card (#261).
    /// </summary>
    public bool TryGoBack()
    {
        if (HasPfeil)
        {
            PfeilBeenden();
            return true;
        }

        if (ZeigtQuellen)
        {
            ZeigtQuellen = false;
            return true;
        }

        if (HasSelected)
        {
            KarteSchliessen();
            return true;
        }

        return false;
    }

    // While the page's own quiet locate waits, the button stays: it then says that it searches.
    // While a fix is being refined it stays too, and brings the map back to the dot.
    private bool CanStandortZeigen =>
        _location is not null && (!IsLocating || IsLocatingQuietly || StandortFix is not null) && Pfeil is null;

    /// <summary>
    /// MEIN STANDORT: the map moves to the first fix and the dot marks it; the dot follows better
    /// fixes until one is accurate to <see cref="GenauGenugMetres"/> or <see cref="SuchdauerMax"/>
    /// has passed, and the GPS goes off again. Asks for the location permission the first time.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStandortZeigen))]
    private Task StandortZeigen()
    {
        if (IsLocating)
        {
            MeldeSuche();
            if (StandortFix is { } current)
            {
                Map.ChangeViewCommand.Execute(new MapViewChange(current.Position, Math.Max(Map.Zoom, CloseZoom)));
            }

            return Task.CompletedTask;
        }

        SetztFahrzeug = false;
        return LocateAsync(explained: false, quiet: false);
    }

    /// <summary>What the button under the status does: see <see cref="StatusActionLabel"/>.</summary>
    [RelayCommand]
    private async Task StatusAction()
    {
        switch (Aktion)
        {
            case StatusAktion.Kartenpakete:
                _openSettings?.Invoke();
                break;
            case StatusAktion.Freigeben:
                StandortMeldung = null;
                if (CanStandortZeigen)
                {
                    await LocateAsync(explained: true, quiet: false);
                }

                break;
            case StatusAktion.AppEinstellungen:
                Opened(_systemSettings?.OpenAppSettings());
                break;
            case StatusAktion.StandortEinschalten:
                Opened(_systemSettings?.OpenLocationSettings());
                break;
            default:
                break;
        }
    }

    /// <summary>NICHT JETZT under the explanation: the permission is not asked for.</summary>
    [RelayCommand]
    private void StandortAblehnen()
    {
        if (CanDecline)
        {
            SetztFahrzeug = false;
            StandortMeldung = null;
        }
    }

    // A settings page that did not open says so, in place of the message that led there.
    private void Opened(bool? opened)
    {
        if (opened == false)
        {
            StandortMeldung = EinstellungenFehlerText;
        }
    }

    // What the position is for, by the button that needs it.
    private string Erklaerung => SetztFahrzeug ? FahrzeugErklaerungText : StandortErklaerungText;

    // A quiet locate, the one coming to the page starts, says nothing while it waits and nothing
    // when no position comes.
    private async Task LocateAsync(bool explained, bool quiet)
    {
        if (_location is not { } location)
        {
            return;
        }

        // Refused once: Android wants the reason said before the dialog comes a second time.
        if (!explained && location.NeedsExplanation)
        {
            StandortMeldung = Erklaerung;
            return;
        }

        var run = ++_locateRun;
        _stopWhenStarted = false;
        _locateStarted = _time.GetUtcNow();
        StandortFix = null;
        IsLocating = true;
        IsLocatingQuietly = quiet;
        if (!quiet)
        {
            MeldeSuche();
        }

        location.FixChanged += OnStandortFix;
        var access = await location.StartAsync();

        if (run != _locateRun)
        {
            // Ended while the start was awaited. A source that started after it was told to stop
            // would run on, so it is stopped now, unless the Richtungspfeil has it.
            if (access == LocationAccess.Granted && _stopWhenStarted)
            {
                location.Stop();
            }

            return;
        }

        if (access != LocationAccess.Granted)
        {
            location.FixChanged -= OnStandortFix;
            IsLocating = false;
            if (IsLocatingQuietly)
            {
                IsLocatingQuietly = false;
                return;
            }

            // Refused, but Android would still ask: the reason and the way to the dialog. Refused
            // for good: the way to Android's settings.
            StandortMeldung = access switch
            {
                LocationAccess.Denied when location.NeedsExplanation => Erklaerung,
                LocationAccess.Denied => StandortVerweigertText,
                _ => StandortAusText,
            };
        }
    }

    private enum StatusAktion
    {
        Keine,
        Kartenpakete,
        Freigeben,
        AppEinstellungen,
        StandortEinschalten,
    }

    /// <summary>Said while a fix is refined: the dot is there, but may still be off.</summary>
    public static string StandortVerfeinertText(double genauigkeitMetres) =>
        $"Standort auf ± {Meter(genauigkeitMetres)} m genau, wird noch genauer …";

    /// <summary>Said once the search ended without a fix accurate to <see cref="GenauGenugMetres"/>.</summary>
    public static string StandortUngenauText(double genauigkeitMetres) =>
        $"Standort nur auf ± {Meter(genauigkeitMetres)} m genau: der Punkt kann daneben liegen.";

    /// <summary>Said once STANDORT ÜBERNEHMEN ended without a fix good enough to place the vehicle on a way.</summary>
    public static string FahrzeugUngenauText(double genauigkeitMetres) =>
        $"Standort nur auf ± {Meter(genauigkeitMetres)} m genau, zu ungenau für das Fahrzeug. Tippe auf die Karte.";

    private static string Meter(double metres) => Formatting.Number((int)Math.Ceiling(metres));

    // The first fix moves the map and sets the dot. Later ones move the dot when they are at least
    // as accurate, so a stale or network fix gives way to the GPS, until one is accurate enough or
    // the search has run its time.
    private void OnStandortFix(object? sender, GeoFixEventArgs e)
    {
        var fix = e.Fix;
        if (StandortFix is null)
        {
            Map.ChangeViewCommand.Execute(new MapViewChange(fix.Position, Math.Max(Map.Zoom, CloseZoom)));
        }

        if (StandortFix is not { } best || fix.AccuracyMetres <= best.AccuracyMetres || (SetztFahrzeug && best.IsEarlier && !fix.IsEarlier))
        {
            StandortFix = fix;
        }

        PruefeSuche();
    }

    partial void OnIsLocatingChanged(bool value)
    {
        _suchTakt?.Dispose();
        _suchTakt = value ? _ticker?.Subscribe(PruefeSuche) : null;
    }

    // Goes on refining, or ends the search with the best fix so far. Asked at every fix and every
    // second: the GPS can fall silent after a first fix, indoors for one, and the time is up all the
    // same. Without any fix yet the search goes on, since a cold GPS may need longer for its first.
    private void PruefeSuche()
    {
        if (StandortFix is not { } best)
        {
            return;
        }

        var genauigkeit = best.AccuracyMetres;
        var quiet = IsLocatingQuietly;

        // With the approximate permission no fix gets any better: the first one is all there is.
        var approximate = _location is { IsApproximate: true };
        var genau = genauigkeit <= GenauGenugMetres;

        // The vehicle may still have been driving at an earlier fix, so only one taken now pins it.
        var zuAlt = SetztFahrzeug && best.IsEarlier;
        if (!approximate && (zuAlt || (!genau && _time.GetUtcNow() - _locateStarted < SuchdauerMax)))
        {
            if (!quiet)
            {
                MeldeSuche();
            }

            return;
        }

        if (SetztFahrzeug)
        {
            BeendeFahrzeugSuche(best, approximate);
            return;
        }

        CancelLocate(stop: true);

        // The dot is drawn as if it were exact; with the approximate permission it is not.
        if (approximate)
        {
            StandortMeldung = StandortUngefaehrText;
        }
        else if (genauigkeit > RichtungspfeilViewModel.AbseitsMetres && !quiet)
        {
            // Good enough to find a way on, the badge on MEIN STANDORT says it; worse, the sentence too.
            StandortMeldung = StandortUngenauText(genauigkeit);
        }
    }

    // The search for the vehicle's position is over. A spot too far off is not taken: every
    // Schlauchweg would start there. The pin is set before the search's message goes, so the
    // request to set a vehicle is not read out once more in between.
    private void BeendeFahrzeugSuche(GeoFix best, bool approximate)
    {
        if (!approximate && best.AccuracyMetres <= RichtungspfeilViewModel.AbseitsMetres)
        {
            SetzeFahrzeug(best.Position);
            VerwerfeFahrzeugSuche();
            _screenReader?.Announce(GesetztText);
            return;
        }

        CancelLocate(stop: true);
        StandortMeldung = approximate ? FahrzeugUngefaehrText : FahrzeugUngenauText(best.AccuracyMetres);
    }

    // Ends a locate: no more fixes, no message. With stop the source is switched off, now and, if
    // its start is still awaited, once that returns.
    private void CancelLocate(bool stop)
    {
        if (!IsLocating || _location is not { } location)
        {
            return;
        }

        _locateRun++;
        _stopWhenStarted = stop;
        location.FixChanged -= OnStandortFix;
        IsLocating = false;
        IsLocatingQuietly = false;
        StandortMeldung = null;
        if (stop)
        {
            location.Stop();
        }
    }

    [RelayCommand]
    private void ListeSchliessen() => Nearest = [];

    /// <summary>Closes the card, back to the list it was opened from, or to the map without one (#261).</summary>
    [RelayCommand]
    private void KarteSchliessen()
    {
        if (!HasSelected)
        {
            return;
        }

        var list = ListeBleibt ? Nearest : _listBehindCard;
        Selected = null;
        Nearest = list;
        if (list.Count > 0 && Fahrzeug is { } from)
        {
            // The map was on the one hydrant and its Schlauchweg; the list is about all of them again.
            ZeigeUebersicht(from, list);
        }
    }

    // Whether the heading or the Lage line already says this row of the card.
    private static bool SaysElsewhere(WaterPoint point, WaterPointDetail detail) => detail.Label switch
    {
        WaterPointDetail.TypeLabel => point.Title != "Hydrant" || point.Kind != WaterPointKind.Hydrant,
        "Durchmesser" => point.NominalDiameter is not null,
        "Lage" => point.Lage is not null,
        "Abgänge" => point.Outlets is not null,
        "Zugang" => point.IsPrivate && detail.Value == "privat",
        _ => false,
    };

    /// <summary>The (i) beside the licence line: opens the full text over the map, or closes it.</summary>
    [RelayCommand]
    private void QuellenZeigen() => ZeigtQuellen = !ZeigtQuellen;

    // Shows the installed packs and starts reading their hydrants.
    private void Reload()
    {
        try
        {
            _packs = _maps?.GetInstalled() ?? [];
            LoadError = null;
        }
        catch (RegionPackException e)
        {
            _packs = [];
            LoadError = e.Message;
        }

        // A pack or its road graph may have come or gone: the ways are read again when next needed.
        (_network, _networkKey) = (null, null);
        WegHinweis = null;
        Map.ShowAll(_packs, centerOnPacks: Fahrzeug is null);
        OnPropertyChanged(nameof(HasMap));
        OnPropertyChanged(nameof(ShowsFahrzeugHier));
        OnPropertyChanged(nameof(ShowsFahrzeugSetzen));
        FahrzeugHierCommand.NotifyCanExecuteChanged();
        FahrzeugSetzenCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(StatusActionLabel));
        Loading = _maps is null ? Task.CompletedTask : LoadHydrantsAsync(_maps, _packs, ++_generation);
    }

    private async Task LoadHydrantsAsync(IRegionPackLibrary maps, IReadOnlyList<InstalledRegionPack> packs, int generation)
    {
        var found = new List<WaterPoint>();
        string? error = null;
        foreach (var pack in packs)
        {
            try
            {
                found.AddRange((await maps.GetWaterPointsAsync(pack)).Where(p => p.Kind == WaterPointKind.Hydrant));
            }
            catch (RegionPackException e)
            {
                error ??= e.Message;
            }
        }

        if (generation != _generation)
        {
            return;
        }

        Hydranten = found;
        Selected = null;
        Nearest = [];

        // Reload already cleared the error of the last load; a folder it could not read stays said.
        if (error is not null)
        {
            LoadError = error;
        }
    }
}
