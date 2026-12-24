using FwAssist.AppLogic.Helpers;
using FwAssist.AppLogic.Services;
using FwAssist.AppLogic.Services.Location;
using FwAssist.AppLogic.Services.Map;
using FwAssist.AppLogic.Tests;
using FwAssist.Core.Map;
using FwAssist.Testing;

namespace FwAssist.Helpers.Hydranten.Tests;

// STANDORT ÜBERNEHMEN: the phone's position becomes the position of the vehicle that gets the water.
public class HydrantenkarteFahrzeugTests
{
    private static readonly GeoPoint Marktplatz = new(48.1785, 11.2555);
    private static readonly GeoPoint Hier = new(48.20, 11.30);
    private static readonly GeoPoint Daneben = new(48.21, 11.31);

    private readonly FakeRegionPackLibrary _library = new();
    private readonly InMemoryHelperSettings _settings = new();
    private readonly FakeLocationSource _location = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly FakeSystemSettings _system = new();
    private readonly FakeScreenReader _reader = new();
    private readonly ManualTicker _ticker = new();

    private WaterPoint Hydrant { get; } = new(new GeoPoint(48.1787, 11.2555), WaterPointKind.Hydrant, string.Empty);

    private async Task<HydrantenkarteViewModel> Open()
    {
        _library.Preinstall(FakeRegionPackLibrary.Pack("ffb", "Landkreis Fürstenfeldbruck"));
        _library.WaterPoints["ffb"] = [Hydrant];
        var vm = new HydrantenkarteViewModel(
            _library, _settings, _location, new FakeCompass(), _clock, screenReader: _reader, systemSettings: _system, ticker: _ticker);
        await vm.Loading;
        return vm;
    }

    private void Fix(GeoPoint at, double accuracy) => _location.Move(at, DateTimeOffset.UnixEpoch, accuracy);

    private void AssertNotSet(HydrantenkarteViewModel vm)
    {
        Assert.Null(vm.Fahrzeug);
        Assert.True(vm.IsPlacing);
        Assert.True(string.IsNullOrEmpty(_settings.Get(HydrantenkarteViewModel.FahrzeugKey)));
    }

    [Fact]
    public async Task An_accurate_fix_sets_the_vehicle_keeps_it_says_so_and_switches_the_gps_off()
    {
        var vm = await Open();
        Assert.True(vm.ShowsFahrzeugHier);

        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        Assert.Equal(HydrantenkarteViewModel.StandortSuchtText, vm.Status);
        Assert.False(vm.FahrzeugHierCommand.CanExecute(null));
        _reader.Said.Clear();
        Fix(Hier, HydrantenkarteViewModel.GenauGenugMetres);

        Assert.Equal(Hier, vm.Fahrzeug);
        Assert.Equal(Hier, vm.Map.Center);
        Assert.False(vm.IsPlacing);
        Assert.False(vm.SetztFahrzeug);
        Assert.False(vm.ShowsFahrzeugHier);
        Assert.Null(vm.Status);
        Assert.False(_location.IsRunning);
        Assert.Equal([HydrantenkarteViewModel.GesetztText], _reader.Said);
        Assert.Equal(HydrantenkarteViewModel.Persisted(Hier), _settings.Get(HydrantenkarteViewModel.FahrzeugKey));
        Assert.Equal(Hier, new HydrantenkarteViewModel(_library, _settings).Fahrzeug);
    }

    [Fact]
    public async Task The_vehicle_stays_where_it_was_set_when_the_phone_moves_on()
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        Fix(Hier, 5);

        await vm.StandortZeigenCommand.ExecuteAsync(null);
        Fix(Daneben, 5);

        Assert.Equal(Daneben, vm.Standort);
        Assert.Equal(Hier, vm.Fahrzeug);
    }

    [Fact]
    public async Task A_coarse_fix_sets_nothing_until_a_better_one_comes()
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        Fix(Daneben, 25);

        AssertNotSet(vm);
        Assert.Equal(HydrantenkarteViewModel.StandortVerfeinertText(25), vm.Status);

        Fix(Hier, 6);

        Assert.Equal(Hier, vm.Fahrzeug);
    }

    [Fact]
    public async Task When_the_time_is_up_the_best_fix_good_enough_for_a_way_sets_the_vehicle_with_its_badge()
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        Fix(Hier, RichtungspfeilViewModel.AbseitsMetres);

        _clock.Advance(HydrantenkarteViewModel.SuchdauerMax);
        Fix(Daneben, 90);

        Assert.Equal(Hier, vm.Fahrzeug);
        Assert.Null(vm.Status);
        Assert.Equal("± 30 m", vm.StandortBadge);
        Assert.False(_location.IsRunning);
    }

    [Fact]
    public async Task When_the_time_is_up_a_poorer_fix_sets_no_vehicle_and_the_map_is_offered()
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        _clock.Advance(HydrantenkarteViewModel.SuchdauerMax);

        Fix(Hier, 31);

        AssertNotSet(vm);
        Assert.Equal(HydrantenkarteViewModel.FahrzeugUngenauText(31), vm.Status);
        Assert.Contains("31 m", vm.Status, StringComparison.Ordinal);
        Assert.False(_location.IsRunning);
        Assert.True(vm.FahrzeugHierCommand.CanExecute(null));

        vm.TapCommand.Execute(Marktplatz);

        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.Null(vm.Status);
    }

    [Fact]
    public async Task The_approximate_position_never_sets_the_vehicle_and_leads_to_the_permission()
    {
        var vm = await Open();
        _location.IsApproximate = true;
        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        Fix(Hier, 10);

        AssertNotSet(vm);
        Assert.Equal(HydrantenkarteViewModel.FahrzeugUngefaehrText, vm.Status);
        Assert.Equal(HydrantenkarteViewModel.AppEinstellungenLabel, vm.StatusActionLabel);

        await vm.StatusActionCommand.ExecuteAsync(null);

        Assert.Equal(1, _system.AppSettings);
    }

    [Theory]
    [InlineData(LocationAccess.Denied, HydrantenkarteViewModel.StandortVerweigertText)]
    [InlineData(LocationAccess.SwitchedOff, HydrantenkarteViewModel.StandortAusText)]
    public async Task Without_a_position_it_says_why_until_the_vehicle_is_tapped(LocationAccess access, string text)
    {
        var vm = await Open();
        _location.Access = access;

        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        AssertNotSet(vm);
        Assert.Equal(text, vm.Status);
        Assert.True(vm.FahrzeugHierCommand.CanExecute(null));

        vm.TapCommand.Execute(Marktplatz);

        Assert.Null(vm.Status);
    }

    [Fact]
    public async Task Refused_once_it_says_what_the_position_is_for_and_still_sets_the_vehicle_once_granted()
    {
        var vm = await Open();
        _location.NeedsExplanation = true;

        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        Assert.Equal(0, _location.Starts);
        Assert.Equal(HydrantenkarteViewModel.FahrzeugErklaerungText, vm.Status);
        Assert.Equal(HydrantenkarteViewModel.FreigebenLabel, vm.StatusActionLabel);
        Assert.True(vm.CanDecline);

        await vm.StatusActionCommand.ExecuteAsync(null);
        Fix(Hier, 5);

        Assert.Equal(Hier, vm.Fahrzeug);
    }

    [Fact]
    public async Task Refused_in_the_dialog_while_android_would_still_ask_it_explains()
    {
        var vm = await Open();
        _location.Access = LocationAccess.Denied;
        _location.NeedsExplanationAfterDenial = true;

        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        Assert.Equal(HydrantenkarteViewModel.FahrzeugErklaerungText, vm.Status);
    }

    [Fact]
    public async Task Nicht_jetzt_drops_the_wish_so_mein_standort_later_sets_no_vehicle()
    {
        var vm = await Open();
        _location.NeedsExplanation = true;
        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        vm.StandortAblehnenCommand.Execute(null);

        Assert.False(vm.SetztFahrzeug);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
    }

    [Fact]
    public async Task Mein_standort_after_the_explanation_shows_the_phone_and_sets_no_vehicle()
    {
        var vm = await Open();
        _location.NeedsExplanation = true;
        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        await vm.StandortZeigenCommand.ExecuteAsync(null);
        Assert.Equal(HydrantenkarteViewModel.StandortErklaerungText, vm.Status);
        await vm.StatusActionCommand.ExecuteAsync(null);
        Fix(Hier, 5);

        Assert.Equal(Hier, vm.Standort);
        AssertNotSet(vm);
    }

    [Fact]
    public async Task A_tap_on_the_map_during_the_search_wins_over_a_later_fix()
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        vm.TapCommand.Execute(Marktplatz);
        Fix(Hier, 5);

        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.Equal(Marktplatz, vm.Map.Center);
        Assert.Null(vm.Status);
        Assert.False(vm.IsLocating);
        Assert.False(_location.IsRunning);
    }

    [Fact]
    public async Task A_vehicle_already_set_is_moved_to_the_phone()
    {
        var vm = await Open();
        vm.TapCommand.Execute(Marktplatz);
        Assert.False(vm.ShowsFahrzeugHier);

        vm.FahrzeugVerschiebenCommand.Execute(null);
        Assert.True(vm.ShowsFahrzeugHier);
        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Fix(Hier, 5);

        Assert.Equal(Hier, vm.Fahrzeug);
        Assert.False(vm.ShowsAbbrechen);
    }

    [Fact]
    public async Task Abbrechen_during_the_search_ends_it_and_the_vehicle_stays()
    {
        var vm = await Open();
        vm.TapCommand.Execute(Marktplatz);
        vm.FahrzeugVerschiebenCommand.Execute(null);
        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        vm.VerschiebenAbbrechenCommand.Execute(null);
        Fix(Hier, 5);

        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.Null(vm.Status);
        Assert.False(_location.IsRunning);
    }

    [Fact]
    public async Task Leaving_the_page_during_the_search_sets_no_vehicle()
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        vm.Leave();
        Fix(Hier, 5);

        AssertNotSet(vm);
        Assert.False(vm.SetztFahrzeug);
        Assert.False(_location.IsRunning);
    }

    [Fact]
    public async Task The_search_on_opening_is_taken_over_with_its_full_time()
    {
        var vm = await Open();
        vm.Enter();
        Fix(Daneben, 40);
        _clock.Advance(HydrantenkarteViewModel.SuchdauerMax - TimeSpan.FromSeconds(1));
        Assert.True(vm.FahrzeugHierCommand.CanExecute(null));

        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        Assert.Equal(1, _location.Starts);
        Assert.Equal(HydrantenkarteViewModel.StandortVerfeinertText(40), vm.Status);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Fix(Daneben, 35);
        Assert.True(vm.IsLocating);

        Fix(Hier, 5);

        Assert.Equal(Hier, vm.Fahrzeug);
    }

    [Fact]
    public async Task The_search_on_opening_without_a_fix_yet_is_taken_over_and_says_it_searches()
    {
        var vm = await Open();
        vm.Enter();

        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        Assert.Equal(1, _location.Starts);
        Assert.Equal(HydrantenkarteViewModel.StandortSuchtText, vm.Status);
    }

    [Fact]
    public async Task Opening_the_page_alone_never_sets_the_vehicle()
    {
        var vm = await Open();

        vm.Enter();
        Fix(Hier, 5);

        Assert.Equal(Hier, vm.Standort);
        AssertNotSet(vm);
    }

    [Fact]
    public async Task Moving_the_vehicle_closes_the_list_and_puts_the_map_on_the_vehicle()
    {
        var vm = await Open();
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Daneben, 15));

        vm.FahrzeugVerschiebenCommand.Execute(null);

        Assert.True(vm.IsPlacing);
        Assert.False(vm.HasNearest);
        Assert.Null(vm.Nummern);
        Assert.Equal(Marktplatz, vm.Map.Center);
        Assert.Equal(HydrantenkarteViewModel.CloseZoom, vm.Map.Zoom, precision: 9);
        Assert.Equal(Marktplatz, vm.Fahrzeug);
    }

    [Fact]
    public async Task Fahrzeug_hier_setzen_pins_the_vehicle_under_the_middle_of_the_map_and_keeps_it()
    {
        var vm = await Open();
        Assert.True(vm.ShowsFahrzeugSetzen);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Hier, 18));

        vm.FahrzeugSetzenCommand.Execute(null);

        Assert.Equal(Hier, vm.Fahrzeug);
        Assert.Equal(Hier, vm.Map.Center);
        Assert.Equal(18, vm.Map.Zoom, precision: 9);
        Assert.False(vm.IsPlacing);
        Assert.False(vm.ShowsFahrzeugSetzen);
        Assert.False(vm.FahrzeugSetzenCommand.CanExecute(null));
        Assert.Equal(HydrantenkarteViewModel.Persisted(Hier), _settings.Get(HydrantenkarteViewModel.FahrzeugKey));
    }

    [Fact]
    public async Task A_moved_vehicle_is_set_where_the_map_was_moved_to_and_stays_when_cancelled()
    {
        var vm = await Open();
        vm.TapCommand.Execute(Marktplatz);

        vm.FahrzeugVerschiebenCommand.Execute(null);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Daneben, vm.Map.Zoom));
        vm.VerschiebenAbbrechenCommand.Execute(null);
        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.False(vm.IsPlacing);

        vm.FahrzeugVerschiebenCommand.Execute(null);
        Assert.Equal(Marktplatz, vm.Map.Center);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Daneben, vm.Map.Zoom));
        vm.FahrzeugSetzenCommand.Execute(null);

        Assert.Equal(Daneben, vm.Fahrzeug);
        Assert.Equal(Daneben, new HydrantenkarteViewModel(_library, _settings).Fahrzeug);
    }

    [Fact]
    public async Task Fahrzeug_hier_setzen_ends_a_running_search_for_the_phone()
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 18));

        vm.FahrzeugSetzenCommand.Execute(null);
        Fix(Hier, 5);

        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.False(vm.SetztFahrzeug);
        Assert.False(_location.IsRunning);
        Assert.Null(vm.Status);
    }

    // Android hands out a position up to half a minute old at once: the vehicle may still have been driving.
    [Fact]
    public async Task A_position_from_before_the_tap_never_sets_the_vehicle()
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        _location.Move(Daneben, DateTimeOffset.UnixEpoch, 5, isEarlier: true);
        AssertNotSet(vm);
        Assert.Equal(Daneben, vm.Map.Center);

        _clock.Advance(HydrantenkarteViewModel.SuchdauerMax);
        _ticker.Tick();
        AssertNotSet(vm);
        Assert.True(vm.ZeigtSuche);

        // Less accurate, but from now.
        Fix(Hier, 25);
        Assert.Equal(Hier, vm.Fahrzeug);
    }

    [Fact]
    public async Task What_the_search_on_opening_found_before_the_tap_never_sets_the_vehicle()
    {
        var vm = await Open();
        vm.Enter();
        Fix(Daneben, 20);
        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        Fix(Hier, 28);
        _clock.Advance(HydrantenkarteViewModel.SuchdauerMax);
        _ticker.Tick();

        Assert.Equal(Hier, vm.Fahrzeug);
    }

    [Fact]
    public async Task Mein_standort_still_shows_a_position_from_just_before()
    {
        var vm = await Open();
        await vm.StandortZeigenCommand.ExecuteAsync(null);

        _location.Move(Hier, DateTimeOffset.UnixEpoch, 5, isEarlier: true);

        Assert.False(vm.IsLocating);
        Assert.Equal(Hier, Assert.Single(vm.StandortMarks));
        AssertNotSet(vm);
    }

    [Fact]
    public async Task Abbrechen_ends_the_search_for_the_first_vehicle_and_leaves_none()
    {
        var vm = await Open();
        Assert.False(vm.ShowsAbbrechen);
        Assert.False(vm.VerschiebenAbbrechenCommand.CanExecute(null));
        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        Assert.True(vm.ShowsAbbrechen);
        Assert.True(vm.VerschiebenAbbrechenCommand.CanExecute(null));

        vm.VerschiebenAbbrechenCommand.Execute(null);
        Fix(Hier, 5);

        AssertNotSet(vm);
        Assert.False(vm.ShowsAbbrechen);
        Assert.False(_location.IsRunning);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
        Assert.True(vm.FahrzeugHierCommand.CanExecute(null));
    }

    // Indoors the GPS can fall silent after one fix; the search must not wait for the next for ever.
    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public async Task The_search_ends_when_its_time_is_up_even_if_no_further_fix_comes(double accuracy, bool set)
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        Fix(Hier, accuracy);

        _clock.Advance(HydrantenkarteViewModel.SuchdauerMax - TimeSpan.FromSeconds(1));
        _ticker.Tick();
        Assert.True(vm.IsLocating);

        _clock.Advance(TimeSpan.FromSeconds(1));
        _ticker.Tick();

        Assert.Equal(set ? Hier : null, vm.Fahrzeug);
        Assert.Equal(set ? null : HydrantenkarteViewModel.FahrzeugUngenauText(accuracy), vm.Status);
        Assert.False(vm.ZeigtSuche);
        Assert.False(_location.IsRunning);
        Assert.Equal(0, _ticker.SubscriberCount);
    }

    [Fact]
    public async Task Without_any_fix_the_search_goes_on_past_its_time()
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        _clock.Advance(HydrantenkarteViewModel.SuchdauerMax * 2);
        _ticker.Tick();

        Assert.True(vm.ZeigtSuche);
        Assert.Equal(1, _ticker.SubscriberCount);
        Fix(Hier, 5);
        Assert.Equal(Hier, vm.Fahrzeug);
    }

    [Fact]
    public async Task The_module_hands_the_search_its_ticks()
    {
        var ticker = new ManualTicker();
        var vm = Assert.IsType<HydrantenkarteViewModel>(new HydrantenModule().CreateViewModel(
            new HelperServices(_clock, ticker, Location: _location)));

        await vm.StandortZeigenCommand.ExecuteAsync(null);

        Assert.Equal(1, ticker.SubscriberCount);
        vm.Leave();
        Assert.Equal(0, ticker.SubscriberCount);
    }

    [Fact]
    public async Task The_bar_runs_from_the_tap_until_a_fix_is_accurate_enough()
    {
        var vm = await Open();
        var heard = new List<string?>();
        vm.PropertyChanged += (_, e) => heard.Add(e.PropertyName);
        Assert.False(vm.ZeigtSuche);

        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        Assert.True(vm.ZeigtSuche);
        Assert.Contains(nameof(HydrantenkarteViewModel.ZeigtSuche), heard);

        Fix(Daneben, 40);
        Assert.True(vm.ZeigtSuche);

        heard.Clear();
        Fix(Hier, 5);
        Assert.False(vm.ZeigtSuche);
        Assert.Contains(nameof(HydrantenkarteViewModel.ZeigtSuche), heard);
    }

    [Fact]
    public async Task The_bar_stays_away_from_the_search_on_opening_until_the_user_asks_for_it()
    {
        var vm = await Open();
        vm.Enter();
        Assert.True(vm.IsLocating);
        Assert.False(vm.ZeigtSuche);
        var heard = new List<string?>();
        vm.PropertyChanged += (_, e) => heard.Add(e.PropertyName);

        await vm.StandortZeigenCommand.ExecuteAsync(null);

        Assert.True(vm.ZeigtSuche);
        Assert.Contains(nameof(HydrantenkarteViewModel.ZeigtSuche), heard);
    }

    [Fact]
    public async Task The_bar_does_not_run_under_a_message_about_something_else()
    {
        var vm = await Open();
        await vm.FahrzeugHierCommand.ExecuteAsync(null);

        vm.LoadError = "Kaputt.";

        Assert.False(vm.ZeigtSuche);
    }

    [Fact]
    public async Task Without_a_location_service_only_the_map_sets_the_vehicle()
    {
        _library.Preinstall(FakeRegionPackLibrary.Pack("ffb", "Landkreis Fürstenfeldbruck"));
        var vm = new HydrantenkarteViewModel(_library, _settings);
        await vm.Loading;

        Assert.False(vm.ShowsFahrzeugHier);
        Assert.False(vm.FahrzeugHierCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_button_comes_with_the_first_kartenpaket()
    {
        var vm = new HydrantenkarteViewModel(_library, _settings, _location);
        Assert.False(vm.ShowsFahrzeugHier);
        var heard = new List<string?>();
        vm.PropertyChanged += (_, e) => heard.Add(e.PropertyName);
        var canExecuteChanged = 0;
        vm.FahrzeugHierCommand.CanExecuteChanged += (_, _) => canExecuteChanged++;

        await _library.InstallAsync(FakeRegionPackLibrary.Pack("ffb", "Landkreis Fürstenfeldbruck"));

        Assert.True(vm.ShowsFahrzeugHier);
        Assert.True(vm.FahrzeugHierCommand.CanExecute(null));
        Assert.Contains(nameof(HydrantenkarteViewModel.ShowsFahrzeugHier), heard);
        Assert.True(canExecuteChanged > 0, "The button is not told that it can be tapped now.");
    }

    [Fact]
    public async Task The_pin_in_the_middle_and_its_button_come_with_the_first_kartenpaket()
    {
        var vm = new HydrantenkarteViewModel(_library, _settings);
        Assert.False(vm.ShowsFahrzeugSetzen);
        Assert.False(vm.FahrzeugSetzenCommand.CanExecute(null));
        var heard = new List<string?>();
        vm.PropertyChanged += (_, e) => heard.Add(e.PropertyName);
        var canExecuteChanged = 0;
        vm.FahrzeugSetzenCommand.CanExecuteChanged += (_, _) => canExecuteChanged++;

        await _library.InstallAsync(FakeRegionPackLibrary.Pack("ffb", "Landkreis Fürstenfeldbruck"));

        Assert.True(vm.ShowsFahrzeugSetzen);
        Assert.True(vm.FahrzeugSetzenCommand.CanExecute(null));
        Assert.Contains(nameof(HydrantenkarteViewModel.ShowsFahrzeugSetzen), heard);
        Assert.True(canExecuteChanged > 0, "The button is not told that it can be tapped now.");
    }
}
