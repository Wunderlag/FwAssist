using FwAssist.AppLogic.Helpers;
using FwAssist.AppLogic.Services;
using FwAssist.AppLogic.Services.Map;
using FwAssist.AppLogic.ViewModels;
using FwAssist.Testing;

namespace FwAssist.AppLogic.Tests;

public class ShellViewModelTests
{
    private readonly TestModule _stoppuhr = new("stoppuhr", "Stoppuhr");
    private readonly TestModule _other = new("other", "Anderes");

    private ShellViewModel Shell(IScreenReader? screenReader = null, IRegionPackLibrary? maps = null) => new(
        [_stoppuhr, _other],
        new HelperServices(new FakeTimeProvider(), new ManualTicker(), Maps: maps, ScreenReader: screenReader),
        new FakeLauncherIcons(),
        new FakeExternalLinks(),
        "1.2.3");

    [Fact]
    public void Starts_on_the_home_screen_with_one_tile_per_helper_in_order()
    {
        var shell = Shell();

        Assert.True(shell.IsHome);
        Assert.Equal(ShellViewModel.HomeTitle, shell.Title);
        Assert.Equal(["Stoppuhr", "Anderes"], shell.Home.Groups.SelectMany(g => g.Tiles).Select(t => t.Title));
    }

    private static IEnumerable<string> ListNames(ShellViewModel shell) =>
        shell.Home.Groups.SelectMany(g => g.Tiles).Select(t => t.ListName);

    [Fact]
    public void The_list_of_helpers_stands_beside_a_helper_and_marks_the_open_one()
    {
        var shell = Shell();
        Assert.False(shell.ShowsHelferliste);

        shell.Open("stoppuhr");
        Assert.True(shell.ShowsHelferliste);
        Assert.Equal(["Stoppuhr, geöffnet", "Anderes"], ListNames(shell));

        shell.OpenFromLauncher("other");
        Assert.True(shell.ShowsHelferliste);
        Assert.Equal(["Stoppuhr", "Anderes, geöffnet"], ListNames(shell));
    }

    [Theory]
    [InlineData("home")]
    [InlineData("einstellungen")]
    [InlineData("info")]
    public void Leaving_a_helper_takes_the_list_and_the_mark_away(string page)
    {
        var shell = Shell();
        shell.Open("stoppuhr");

        switch (page)
        {
            case "einstellungen":
                shell.Home.OpenSettingsCommand.Execute(null);
                break;
            case "info":
                shell.Home.OpenAboutCommand.Execute(null);
                break;
            default:
                shell.GoHome();
                break;
        }

        Assert.False(shell.ShowsHelferliste);
        Assert.Equal(["Stoppuhr", "Anderes"], ListNames(shell));
    }

    [Fact]
    public void A_helper_that_needs_the_whole_width_gets_no_list_beside_it()
    {
        var shell = new ShellViewModel(
            [_stoppuhr, new TestModule("karte", "Karte") { NeedsWholeWidth = true }],
            new HelperServices(new FakeTimeProvider(), new ManualTicker()),
            new FakeLauncherIcons(),
            new FakeExternalLinks(),
            "1.2.3");

        shell.Open("karte");

        Assert.False(shell.ShowsHelferliste);
        Assert.Equal(["Stoppuhr", "Karte, geöffnet"], ListNames(shell));
    }

    [Fact]
    public void Moving_a_helper_in_einstellungen_reorders_the_overview_at_once()
    {
        var shell = Shell();
        shell.Home.OpenSettingsCommand.Execute(null);
        var settings = Assert.IsType<SettingsViewModel>(shell.Current);
        Assert.NotNull(settings.Order);

        settings.Order.Move(settings.Order.Groups[0], 1, 0);
        shell.GoHome();

        Assert.Equal(["Anderes", "Stoppuhr"], shell.Home.Groups.SelectMany(g => g.Tiles).Select(t => t.Title));
    }

    [Fact]
    public void The_order_from_einstellungen_survives_the_process_and_the_launcher_switches_keep_the_shipped_order()
    {
        var stored = new InMemoryHelperSettings();
        ShellViewModel Started() => new(
            [_stoppuhr, _other],
            new HelperServices(new FakeTimeProvider(), new ManualTicker(), stored),
            new FakeLauncherIcons(),
            new FakeExternalLinks(),
            "1.2.3");
        var first = Started();
        first.Home.OpenSettingsCommand.Execute(null);
        var order = Assert.IsType<SettingsViewModel>(first.Current).Order;
        Assert.NotNull(order);
        order.Move(order.Groups[0], 0, 1);

        var restarted = Started();
        restarted.Home.OpenSettingsCommand.Execute(null);

        Assert.Equal(["Anderes", "Stoppuhr"], restarted.Home.Groups.SelectMany(g => g.Tiles).Select(t => t.Title));
        Assert.Equal(["Stoppuhr", "Anderes"], Assert.IsType<SettingsViewModel>(restarted.Current).LauncherIcons.Select(t => t.Title));
    }

    [Fact]
    public void The_about_page_opens_from_the_home_screen_with_the_version_and_back_returns_home()
    {
        var shell = Shell();

        shell.Home.OpenAboutCommand.Execute(null);

        var about = Assert.IsType<AboutViewModel>(shell.Current);
        Assert.Equal("1.2.3", about.VersionText);
        Assert.Equal(AboutViewModel.PageTitle, shell.Title);
        Assert.True(shell.HandleSystemBack());
        Assert.True(shell.IsHome);
    }

    [Fact]
    public void The_about_page_after_a_launcher_start_returns_home_on_back()
    {
        var shell = Shell();
        shell.OpenFromLauncher("stoppuhr");
        shell.GoHome();

        shell.Home.OpenAboutCommand.Execute(null);

        Assert.True(shell.HandleSystemBack());
        Assert.True(shell.IsHome);
    }

    [Fact]
    public void Opening_a_null_helper_id_is_refused() =>
        Assert.Throws<ArgumentNullException>(() => Shell().Open(null!));

    [Fact]
    public void Tapping_a_tile_opens_that_helper_under_its_title()
    {
        var shell = Shell();

        shell.Home.Groups[0].Tiles[0].OpenCommand.Execute(null);

        Assert.IsType<TestModule.Page>(shell.Current);
        Assert.Equal("Stoppuhr", shell.Title);
        Assert.False(shell.IsHome);
    }

    [Fact]
    public void A_helper_keeps_its_page_when_the_user_leaves_and_comes_back()
    {
        var shell = Shell();
        shell.Open("stoppuhr");
        var first = shell.Current;

        shell.GoHome();
        shell.Open("stoppuhr");

        Assert.Same(first, shell.Current);
        Assert.Equal(1, _stoppuhr.Created);
    }

    [Fact]
    public void System_back_from_a_helper_opened_on_the_home_screen_returns_home()
    {
        var shell = Shell();
        shell.Open("stoppuhr");

        Assert.True(shell.HandleSystemBack());
        Assert.True(shell.IsHome);
    }

    [Fact]
    public void System_back_on_the_home_screen_is_left_to_the_platform()
    {
        var shell = Shell();

        Assert.False(shell.HandleSystemBack());
        Assert.True(shell.IsHome);
    }

    [Fact]
    public void System_back_from_a_helper_opened_by_its_own_icon_leaves_the_app()
    {
        var shell = Shell();
        shell.OpenFromLauncher("stoppuhr");

        Assert.False(shell.HandleSystemBack());
        Assert.Equal("Stoppuhr", shell.Title);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void System_back_closes_what_a_helper_has_open_before_it_leaves_the_helper(bool byItsOwnIcon)
    {
        var shell = Shell();
        if (byItsOwnIcon)
        {
            shell.OpenFromLauncher("stoppuhr");
        }
        else
        {
            shell.Open("stoppuhr");
        }

        var page = Assert.IsType<TestModule.Page>(shell.Current);
        page.HasSomethingOpen = true;

        Assert.True(shell.HandleSystemBack());
        Assert.Same(page, shell.Current);
        Assert.False(page.HasSomethingOpen);

        Assert.Equal(!byItsOwnIcon, shell.HandleSystemBack());
        Assert.Equal(!byItsOwnIcon, shell.IsHome);
    }

    [Fact]
    public void The_arrow_goes_home_even_from_a_helper_opened_by_its_own_icon()
    {
        var shell = Shell();
        shell.OpenFromLauncher("stoppuhr");

        shell.GoHomeCommand.Execute(null);

        Assert.True(shell.IsHome);
        Assert.False(shell.HandleSystemBack());
    }

    [Fact]
    public void Opening_from_a_tile_after_a_launcher_start_makes_back_return_home_again()
    {
        var shell = Shell();
        shell.OpenFromLauncher("stoppuhr");
        shell.GoHome();

        shell.Open("other");

        Assert.True(shell.HandleSystemBack());
        Assert.True(shell.IsHome);
    }

    [Fact]
    public void An_icon_of_a_helper_that_no_longer_exists_lands_on_the_home_screen()
    {
        var shell = Shell();
        shell.Open("stoppuhr");

        shell.OpenFromLauncher("removed-helper");

        Assert.True(shell.IsHome);
    }

    [Fact]
    public void Opening_an_unknown_helper_from_a_tile_changes_nothing()
    {
        var shell = Shell();
        shell.Open("stoppuhr");
        var page = shell.Current;

        shell.Open("removed-helper");

        Assert.Same(page, shell.Current);
        Assert.Equal("Stoppuhr", shell.Title);
    }

    [Fact]
    public void Settings_open_from_the_home_screen_and_back_returns_home()
    {
        var shell = Shell();

        shell.Home.OpenSettingsCommand.Execute(null);

        Assert.IsType<SettingsViewModel>(shell.Current);
        Assert.Equal(SettingsViewModel.PageTitle, shell.Title);
        Assert.True(shell.HandleSystemBack());
        Assert.True(shell.IsHome);
    }

    [Fact]
    public void Opening_another_helper_after_a_launcher_start_makes_back_return_home()
    {
        var shell = Shell();
        shell.OpenFromLauncher("stoppuhr");

        shell.Open("other");

        Assert.True(shell.HandleSystemBack());
    }

    [Fact]
    public void Settings_after_a_launcher_start_return_home_on_back()
    {
        var shell = Shell();
        shell.OpenFromLauncher("stoppuhr");
        shell.GoHome();

        shell.Home.OpenSettingsCommand.Execute(null);

        Assert.True(shell.HandleSystemBack());
        Assert.True(shell.IsHome);
    }

    [Fact]
    public void A_helper_page_hears_when_the_user_leaves_it_and_not_when_it_is_opened_again()
    {
        var shell = Shell();
        shell.Open("stoppuhr");
        var page = Assert.IsType<TestModule.Page>(shell.Current);
        Assert.Equal(0, page.Left);

        shell.Open("stoppuhr");
        Assert.Equal(0, page.Left);

        shell.GoHome();
        Assert.Equal(1, page.Left);

        shell.Open("stoppuhr");
        shell.Open("other");
        Assert.Equal(2, page.Left);
    }

    [Fact]
    public void A_helper_page_hears_when_the_user_comes_to_it_and_not_when_it_is_only_prepared()
    {
        var shell = Shell();
        shell.Prepare("stoppuhr");
        shell.OpenFromLauncher("stoppuhr");
        var page = Assert.IsType<TestModule.Page>(shell.Current);
        Assert.Equal(1, page.Entered);

        shell.Open("stoppuhr");
        Assert.Equal(1, page.Entered);

        shell.GoHome();
        Assert.Equal(1, page.Entered);

        shell.Open("stoppuhr");
        Assert.Equal(2, page.Entered);
    }

    // A helper that needs a Kartenpaket leads to Einstellungen, where they are loaded (#129), at
    // KARTEN, and system Back takes the user back to it with the pack (#215).
    [Fact]
    public void A_helper_leads_to_the_kartenpakete_and_system_back_returns_to_it()
    {
        var reader = new FakeScreenReader();
        var shell = Shell(reader, new FakeRegionPackLibrary());
        shell.Open("stoppuhr");
        var page = shell.Current;
        Assert.NotNull(_stoppuhr.Services?.OpenMapPacks);

        _stoppuhr.Services.OpenMapPacks();

        var settings = Assert.IsType<SettingsViewModel>(shell.Current);
        Assert.Equal(SettingsPage.Karten, settings.Page);
        Assert.Equal(SettingsViewModel.PageTitle, shell.Title);
        Assert.Equal(1, Assert.IsType<TestModule.Page>(page).Left);
        Assert.Equal([ShellViewModel.MapPacksAnnouncement], reader.Said);

        Assert.True(shell.HandleSystemBack());
        Assert.Same(page, shell.Current);
        Assert.Equal("Stoppuhr", shell.Title);

        // Back from the helper then goes on as before: to the overview, it was opened there.
        Assert.True(shell.HandleSystemBack());
        Assert.True(shell.IsHome);
    }

    [Fact]
    public void A_helper_opened_by_its_icon_still_leaves_the_app_after_the_way_through_the_kartenpakete()
    {
        var shell = Shell();
        shell.OpenFromLauncher("stoppuhr");
        var page = shell.Current;

        Assert.IsType<Action>(_stoppuhr.Services?.OpenMapPacks)();

        Assert.True(shell.HandleSystemBack());
        Assert.Same(page, shell.Current);
        Assert.False(shell.HandleSystemBack());
    }

    [Fact]
    public void The_arrow_goes_from_the_kartenpakete_to_the_overview_and_forgets_the_helper()
    {
        var shell = Shell();
        shell.Open("stoppuhr");
        Assert.IsType<Action>(_stoppuhr.Services?.OpenMapPacks)();

        shell.GoHome();
        shell.Home.OpenSettingsCommand.Execute(null);

        Assert.Equal(SettingsPage.Anzeige, Assert.IsType<SettingsViewModel>(shell.Current).Page);
        Assert.True(shell.HandleSystemBack());
        Assert.True(shell.IsHome);
    }

    // What ran when the process was killed runs on before its page is opened (#129).
    [Fact]
    public void A_prepared_helper_is_created_once_and_shown_later_without_leaving_the_overview()
    {
        var shell = Shell();

        shell.Prepare("stoppuhr");
        shell.Prepare("stoppuhr");
        shell.Prepare("gibt-es-nicht");

        Assert.Equal(1, _stoppuhr.Created);
        Assert.Equal(0, _other.Created);
        Assert.True(shell.IsHome);
        Assert.NotNull(_stoppuhr.Services?.OpenMapPacks);

        shell.Open("stoppuhr");

        Assert.Equal(1, _stoppuhr.Created);
        Assert.IsType<TestModule.Page>(shell.Current);
    }

    // A Back that follows the finger shows where it leads before it happens.
    [Fact]
    public void The_page_back_would_show_is_the_overview_for_a_helper_opened_there()
    {
        var shell = Shell();
        Assert.Null(shell.BackPage);

        shell.Open("stoppuhr");

        Assert.Same(shell.Home, shell.BackPage);
        Assert.False(shell.BackStaysOnPage);
    }

    [Fact]
    public void Back_shows_no_other_page_while_the_helper_has_something_open_to_close()
    {
        var shell = Shell();
        shell.Open("stoppuhr");
        var page = Assert.IsType<TestModule.Page>(shell.Current);

        page.HasSomethingOpen = true;

        Assert.True(shell.BackStaysOnPage);
        Assert.Null(shell.BackPage);
        Assert.True(shell.HandleSystemBack());
        Assert.False(shell.BackStaysOnPage);
        Assert.Same(shell.Home, shell.BackPage);
    }

    [Fact]
    public void Back_shows_no_other_page_for_a_helper_opened_by_its_own_icon()
    {
        var shell = Shell();

        shell.OpenFromLauncher("stoppuhr");

        Assert.Null(shell.BackPage);
    }

    [Fact]
    public void From_the_kartenpakete_the_page_back_would_show_is_the_helper_that_led_there()
    {
        var shell = Shell();
        shell.Open("stoppuhr");
        var page = shell.Current;

        Assert.IsType<Action>(_stoppuhr.Services?.OpenMapPacks)();

        Assert.Same(page, shell.BackPage);
        Assert.Equal(1, Assert.IsType<TestModule.Page>(page).Entered);
    }
}
