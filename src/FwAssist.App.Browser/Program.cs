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

FwAssist.Ui.App.CreateShell = () => CompositionRoot.CreateShell(
    new HelperServices(
        TimeProvider.System,
        new DispatcherTimerTicker(),
        new LocalStorageSettings("fwassist.settings"),
        new RegionPackLibrary(new HttpClient(), "/data/maps", catalog),
        DeviceOnlySettings: new LocalStorageSettings("fwassist.device-only")),
    new NoLauncherIcons(),
    new NoExternalLinks(),
    BuildInfo.Version);
CompositionRoot.RegisterViews(FwAssist.Ui.App.Views);

await AppBuilder.Configure<FwAssist.Ui.App>().WithInterFont().StartBrowserAppAsync("out");
