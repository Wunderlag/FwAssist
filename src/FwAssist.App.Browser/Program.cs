using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using FwAssist.App.Browser;
using FwAssist.AppLogic.Helpers;
using FwAssist.AppLogic.Services.Documents;
using FwAssist.AppLogic.Services.Map;
using FwAssist.Composition;
using FwAssist.Ui.Services;

[assembly: SupportedOSPlatform("browser")]

// main.js passes the page's address, and has copied what was stored on the device into /data
// before this runs. The Kartenpakete come from the same site as the app: GitHub Releases, where
// the Android app fetches them, send no CORS header.
var page = new Uri(args.Length > 0 ? args[0] : "https://localhost/");
var catalog = new Uri(page, "packs/packs.json");

await BrowserServicesModule.ImportAsync();
BrowserKeyboard.Register();

// A sync is held in the page's memory until it is whole, and only then stored file by file, so
// the Dokumente get tighter caps here than on Android: a phone's browser ends a page that takes
// too much. No redirect is followed, as on Android: fetch then hands back an answer without a
// status, which the sync reports as a failure.
const long MaxDocumentBytes = 50L * 1024 * 1024;
const long MaxDocumentsBytes = 250L * 1024 * 1024;
var documentsHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });

// No SystemSettings below: a page cannot open the browser's or the system's settings.
// One of each for the page's life, like the shell that holds them.
var location = new BrowserLocationSource(TimeProvider.System);

FwAssist.Ui.App.CreateShell = () => CompositionRoot.CreateShell(
    new HelperServices(
        TimeProvider.System,
        new DispatcherTimerTicker(),
        new LocalStorageSettings("fwassist.settings"),
        new RegionPackLibrary(new HttpClient(), "/data/maps", catalog, BrowserServicesModule.Sha256Async),
        Location: location,
        Compass: new BrowserCompass(),
        Signal: new BrowserAttentionSignal(),
        DeviceOnlySettings: new LocalStorageSettings("fwassist.device-only"),
        ScreenReader: new BrowserScreenReader(),
        SystemSettings: null,
        Awake: new BrowserScreenAwake(),
        Documents: new ShareShelf(documentsHttp, "/data/documents", TimeProvider.System, MaxDocumentBytes, MaxDocumentsBytes),
        DocumentViewer: new BrowserDocumentViewer("/data"),
        QrScanner: new BrowserQrScanner(),
        Dialer: new BrowserPhoneDialer()),
    new NoLauncherIcons(),
    new BrowserExternalLinks(),
    BuildInfo.Version);
CompositionRoot.RegisterViews(FwAssist.Ui.App.Views);

// The web app is for the iPhone, where a list gives when pulled past its end.
FwAssist.Ui.App.BounceAtListEnds = true;

// And where a swipe from the left edge goes back. An installed web app has no other Back.
FwAssist.Ui.App.SwipeBackFromTheEdge = true;

// A browser hands the app no system fonts, so a character the font of a text lacks would be drawn
// as an empty box: Oswald and Barlow have no ✕, → or ₂. JetBrains Mono, which the app brings along
// anyway, has them all and stands in; FontCoverageTests holds every character of the UI to that.
var fonts = new FontManagerOptions
{
    FontFallbacks = [new FontFallback { FontFamily = new FontFamily("avares://FwAssist.Ui/Assets/Fonts#JetBrains Mono") }],
};

await AppBuilder.Configure<FwAssist.Ui.App>().WithInterFont().With(fonts).StartBrowserAppAsync("out");
