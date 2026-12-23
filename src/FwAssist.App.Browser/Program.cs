using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using FwAssist.App.Browser;
using FwAssist.AppLogic.Helpers;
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

// No SystemSettings below: a page cannot open the browser's or the system's settings.
// One of each for the page's life, like the shell that holds them.
var location = new BrowserLocationSource(TimeProvider.System);

FwAssist.Ui.App.CreateShell = () => CompositionRoot.CreateShell(
    new HelperServices(
        TimeProvider.System,
        new DispatcherTimerTicker(),
        new LocalStorageSettings("fwassist.settings"),
        new RegionPackLibrary(new HttpClient(), "/data/maps", catalog),
        Location: location,
        Compass: new BrowserCompass(),
        Signal: new BrowserAttentionSignal(),
        DeviceOnlySettings: new LocalStorageSettings("fwassist.device-only"),
        ScreenReader: new BrowserScreenReader(),
        SystemSettings: null,
        Awake: new BrowserScreenAwake(),
        QrScanner: new BrowserQrScanner(),
        Dialer: new BrowserPhoneDialer()),
    new NoLauncherIcons(),
    new BrowserExternalLinks(),
    BuildInfo.Version);
CompositionRoot.RegisterViews(FwAssist.Ui.App.Views);

await AppBuilder.Configure<FwAssist.Ui.App>().WithInterFont().StartBrowserAppAsync("out");
