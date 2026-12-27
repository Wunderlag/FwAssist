using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FwAssist.AppLogic.Helpers;
using FwAssist.AppLogic.Services;

namespace FwAssist.AppLogic.ViewModels;

/// <summary>
/// The one screen the app has: a title bar and whatever page is current. The home screen, the
/// settings and every helper are pages of this shell.
/// <para>
/// Two ways back, on purpose. The arrow in the title bar always goes to the home screen. The
/// system Back gesture leaves the app when the helper was opened from its own launcher icon:
/// someone who tapped "Stoppuhr" on their home screen expects Back to return there, not to a list
/// of tools they never saw. From Einstellungen a helper opened at its KARTENPAKETE, system Back
/// returns to that helper, which then goes on as it was opened (#215).
/// </para>
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly Dictionary<string, IHelperModule> _modules;
    private readonly Dictionary<string, ObservableObject> _opened = new(StringComparer.Ordinal);
    private readonly HelperServices _services;
    private readonly SettingsViewModel _settings;
    private readonly AboutViewModel _about;
    private bool _openedFromLauncher;

    // The helper that opened Einstellungen at the Kartenpakete, for system Back, and whether that
    // helper had been opened from its own launcher icon; null when Einstellungen came from the overview.
    private string? _returnTo;
    private bool _returnToFromLauncher;

    public ShellViewModel(
        IReadOnlyList<IHelperModule> modules,
        HelperServices services,
        ILauncherIcons launcherIcons,
        IExternalLinks externalLinks,
        string appVersion)
    {
        ArgumentNullException.ThrowIfNull(modules);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(launcherIcons);
        ArgumentNullException.ThrowIfNull(externalLinks);
        ArgumentNullException.ThrowIfNull(appVersion);

        _modules = modules.ToDictionary(m => m.Id, StringComparer.Ordinal);
        _services = services;
        var settings = services.Settings ?? new InMemoryHelperSettings();
        var arranged = HelperOrderSection.Arrange(modules, settings.Get(HelperOrderSection.SettingsKey));
        Home = new HomeViewModel(arranged, settings, Open, OpenSettings, OpenAbout);
        var order = new HelperOrderSection(modules, settings, Home.Arrange, services.ScreenReader);
        TextSize = new TextSizeSection(settings);
        Theme = new ThemeSection(settings);
        var icons = new LauncherIconsSection(modules, launcherIcons, settings);
        _settings = new SettingsViewModel(modules, launcherIcons, services.Maps, order, TextSize, services.ScreenReader, Theme, icons);
        _about = new AboutViewModel(externalLinks, appVersion);
        _current = Home;
        _title = HomeTitle;
    }

    /// <summary>The app's name in the title bar of the home screen.</summary>
    public const string HomeTitle = "FwAssist";

    public HomeViewModel Home { get; }

    /// <summary>SCHRIFTGRÖSSE: the shell's view scales every type size by its <see cref="TextSizeSection.Scale"/>.</summary>
    public TextSizeSection TextSize { get; }

    /// <summary>DARSTELLUNG: the shell's view asks for the light or the dark theme by its <see cref="ThemeSection.Selected"/>.</summary>
    public ThemeSection Theme { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome))]
    private ObservableObject _current;

    [ObservableProperty]
    private string _title;

    /// <summary>
    /// Android's "Animationen entfernen". The head sets it; the shell's view then shows every
    /// change of state at once instead of fading or sliding into it (#129).
    /// </summary>
    [ObservableProperty]
    private bool _reduceMotion;

    public bool IsHome => ReferenceEquals(Current, Home);

    /// <summary>
    /// Whether the list of all helpers belongs beside the page, where the screen is wide enough
    /// for it: beside every helper but one that needs the whole width.
    /// </summary>
    [ObservableProperty]
    private bool _showsHelferliste;

    // A helper that runs something only while it is on screen hears when the user comes and leaves.
    partial void OnCurrentChanged(ObservableObject? oldValue, ObservableObject newValue)
    {
        if (ReferenceEquals(oldValue, newValue))
        {
            return;
        }

        if (oldValue is IHelperPage left)
        {
            left.Leave();
        }

        if (newValue is IHelperPage entered)
        {
            entered.Enter();
        }
    }

    /// <summary>Opens a helper from its tile on the home screen.</summary>
    public void Open(string helperId)
    {
        ArgumentNullException.ThrowIfNull(helperId);
        if (TryShow(helperId))
        {
            _openedFromLauncher = false;
        }
    }

    /// <summary>
    /// Opens a helper because its own launcher icon was tapped. An id no module claims — an icon
    /// left over from a helper a later version removed — lands on the home screen instead.
    /// </summary>
    public void OpenFromLauncher(string helperId)
    {
        ArgumentNullException.ThrowIfNull(helperId);
        if (TryShow(helperId))
        {
            _openedFromLauncher = true;
        }
        else
        {
            GoHome();
        }
    }

    /// <summary>
    /// Creates a helper's page without showing it, for a helper that has something running from
    /// before the process was killed. The page is the one <see cref="Open"/> shows later. An
    /// <paramref name="helperId"/> no module claims does nothing.
    /// </summary>
    public void Prepare(string helperId)
    {
        ArgumentNullException.ThrowIfNull(helperId);
        if (TryGetModule(helperId, out var module))
        {
            _ = PageOf(helperId, module);
        }
    }

    [RelayCommand]
    public void GoHome()
    {
        Current = Home;
        Title = HomeTitle;
        MarkOpen(null);
    }

    /// <summary>
    /// The system Back gesture. <see langword="true"/> when the shell handled it; <see langword="false"/>
    /// tells the platform to do its own thing, which on Android sends the app to the background.
    /// What a helper has open on its page closes first, however the helper was opened.
    /// </summary>
    public bool HandleSystemBack()
    {
        if (Current is IHelperPage page && page.TryGoBack())
        {
            return true;
        }

        if (IsHome || _openedFromLauncher)
        {
            return false;
        }

        if (ReferenceEquals(Current, _settings) && _returnTo is { } helperId && TryShow(helperId))
        {
            _openedFromLauncher = _returnToFromLauncher;
            _returnTo = null;
            return true;
        }

        GoHome();
        return true;
    }

    /// <summary>
    /// Whether system Back would now close something on the current page and stay there.
    /// </summary>
    public bool BackStaysOnPage => Current is IHelperPage { CanGoBack: true };

    /// <summary>
    /// The page <see cref="HandleSystemBack"/> would show now, for a Back that lets the user see
    /// where it leads while the finger still moves. <see langword="null"/> when Back would not
    /// change the page: it closes something on it, or it leaves the app.
    /// </summary>
    public ObservableObject? BackPage
    {
        get
        {
            if (BackStaysOnPage || IsHome || _openedFromLauncher)
            {
                return null;
            }

            return ReferenceEquals(Current, _settings) && _returnTo is { } helperId && TryGetModule(helperId, out var module)
                ? PageOf(helperId, module)
                : Home;
        }
    }

    /// <summary>Spoken when a helper opens Einstellungen at the Kartenpakete.</summary>
    public const string MapPacksAnnouncement = "Einstellungen, Kartenpakete";

    private void OpenSettings()
    {
        _returnTo = null;
        ShowSettings(atMapPacks: false);
    }

    private void OpenMapPacks(string helperId)
    {
        var fromLauncher = _openedFromLauncher;
        ShowSettings(atMapPacks: true);
        _returnTo = helperId;
        _returnToFromLauncher = fromLauncher;
        _services.ScreenReader?.Announce(MapPacksAnnouncement);
    }

    private void ShowSettings(bool atMapPacks)
    {
        _openedFromLauncher = false;
        _settings.Refresh(atMapPacks);
        Current = _settings;
        Title = SettingsViewModel.PageTitle;
        MarkOpen(null);
    }

    private void OpenAbout()
    {
        _openedFromLauncher = false;
        _about.Refresh();
        Current = _about;
        Title = AboutViewModel.PageTitle;
        MarkOpen(null);
    }

    private void MarkOpen(IHelperModule? module)
    {
        ShowsHelferliste = module is { NeedsWholeWidth: false };
        foreach (var tile in Home.Groups.SelectMany(g => g.Tiles))
        {
            tile.IsOpen = string.Equals(tile.Id, module?.Id, StringComparison.Ordinal);
        }
    }

    private bool TryShow(string helperId)
    {
        if (!TryGetModule(helperId, out var module))
        {
            return false;
        }

        Current = PageOf(helperId, module);
        Title = module.Title;
        MarkOpen(module);
        return true;
    }

    private ObservableObject PageOf(string helperId, IHelperModule module)
    {
        if (!_opened.TryGetValue(helperId, out var page))
        {
            page = module.CreateViewModel(_services with { OpenMapPacks = () => OpenMapPacks(helperId) });
            _opened.Add(helperId, page);
        }

        return page;
    }

    private bool TryGetModule(string? helperId, [MaybeNullWhen(false)] out IHelperModule module)
    {
        module = null;
        return helperId is not null && _modules.TryGetValue(helperId, out module);
    }
}
