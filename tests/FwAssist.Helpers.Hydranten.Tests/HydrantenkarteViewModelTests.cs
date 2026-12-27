using FwAssist.AppLogic.Services;
using FwAssist.AppLogic.Services.Location;
using FwAssist.AppLogic.Services.Map;
using FwAssist.AppLogic.Services.Map.Routing;
using FwAssist.AppLogic.Tests;
using FwAssist.Core.Map;
using FwAssist.Helpers.Stoppuhr.Tests;
using FwAssist.Testing;

namespace FwAssist.Helpers.Hydranten.Tests;

public class HydrantenkarteViewModelTests
{
    // Inside the fake pack's bounds (10.99–11.41 E, 48.08–48.29 N).
    private static readonly GeoPoint Marktplatz = new(48.1785, 11.2555);

    private static readonly RegionPackInfo Ffb = FakeRegionPackLibrary.Pack("ffb", "Landkreis Fürstenfeldbruck");

    private readonly FakeRegionPackLibrary _library = new();
    private readonly InMemoryHelperSettings _settings = new();

    private static WaterPoint Hydrant(double lat, double lon, string type = "Unterflur") =>
        new(new GeoPoint(lat, lon), WaterPointKind.Hydrant, string.Empty)
        {
            Details = [new WaterPointDetail(WaterPointDetail.TypeLabel, type)],
        };

    // Due north of the Marktplatz by about 11, 22, ... metres per step of 0.0001 degrees.
    private static WaterPoint North(int steps, string type = "Unterflur") =>
        Hydrant(Marktplatz.Latitude + (steps * 0.0001), Marktplatz.Longitude, type);

    private async Task<HydrantenkarteViewModel> Open(params WaterPoint[] points)
    {
        _library.Preinstall(Ffb);
        _library.WaterPoints["ffb"] = points;
        var vm = new HydrantenkarteViewModel(_library, _settings);
        await vm.Loading;
        return vm;
    }

    [Fact]
    public void Without_a_map_library_the_user_is_told_to_load_kartenpakete()
    {
        var vm = new HydrantenkarteViewModel(null);

        Assert.False(vm.HasMap);
        Assert.Equal(HydrantenkarteViewModel.NoMapText, vm.Status);
        Assert.Null(vm.Map.TileSource);
    }

    [Fact]
    public void Without_an_installed_pack_the_user_is_told_to_load_kartenpakete()
    {
        var vm = new HydrantenkarteViewModel(_library, _settings);

        Assert.Equal(HydrantenkarteViewModel.NoMapText, vm.Status);
    }

    [Fact]
    public async Task With_a_pack_and_no_vehicle_the_user_is_asked_to_tap_one()
    {
        var vm = await Open(North(1));

        Assert.True(vm.HasMap);
        Assert.True(vm.IsPlacing);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
        Assert.Empty(vm.FahrzeugMarks);
        Assert.False(vm.NaechsteHydrantenCommand.CanExecute(null));
    }

    [Fact]
    public async Task Only_hydrants_are_shown_not_saugstellen_or_loeschteiche()
    {
        var saugstelle = new WaterPoint(Marktplatz, WaterPointKind.Saugstelle, "Musterbach");
        var teich = new WaterPoint(Marktplatz, WaterPointKind.Loeschteich, string.Empty);

        var vm = await Open(North(1), saugstelle, teich);

        Assert.Equal(WaterPointKind.Hydrant, Assert.Single(vm.Hydranten).Kind);
    }

    [Fact]
    public async Task A_tap_while_placing_sets_the_vehicle_keeps_it_and_moves_the_map_there()
    {
        var vm = await Open(North(1));

        vm.TapCommand.Execute(Marktplatz);

        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.False(vm.IsPlacing);
        Assert.Null(vm.Status);
        Assert.Equal(Marktplatz, Assert.Single(vm.FahrzeugMarks));
        Assert.Equal(Marktplatz, vm.Map.Center);
        Assert.True(vm.Map.Zoom >= HydrantenkarteViewModel.CloseZoom);
        Assert.Equal(HydrantenkarteViewModel.Persisted(Marktplatz), _settings.Get(HydrantenkarteViewModel.FahrzeugKey));
    }

    [Fact]
    public async Task The_vehicle_survives_the_process_being_killed()
    {
        var first = await Open(North(1));
        first.TapCommand.Execute(Marktplatz);

        var again = new HydrantenkarteViewModel(_library, _settings);

        Assert.Equal(Marktplatz, again.Fahrzeug);
        Assert.False(again.IsPlacing);
        Assert.Equal(Marktplatz, again.Map.Center);
        Assert.Equal(HydrantenkarteViewModel.CloseZoom, again.Map.Zoom, precision: 6);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("48.1785")]
    [InlineData("48.1785,11.2555,3")]
    [InlineData("abc,11.2555")]
    [InlineData("48.1785,xyz")]
    [InlineData("91,11")]
    [InlineData("48,181")]
    [InlineData("NaN,11")]
    public void A_damaged_stored_vehicle_means_none(string? stored) =>
        Assert.Null(HydrantenkarteViewModel.Rehydrate(stored));

    [Fact]
    public void A_stored_vehicle_reads_back_exactly_whatever_the_culture()
    {
        var point = new GeoPoint(48.178512345678, -11.255598765432);

        Assert.Equal(point, HydrantenkarteViewModel.Rehydrate(HydrantenkarteViewModel.Persisted(point)));
        Assert.DoesNotContain(";", HydrantenkarteViewModel.Persisted(point), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Naechste_hydranten_lists_the_five_closest_closest_first_with_metres_and_b_schlaeuche()
    {
        var vm = await Open(North(30), North(2), North(10, "Überflur"), North(50), North(5), North(20), North(40));
        vm.TapCommand.Execute(Marktplatz);

        Assert.True(vm.NaechsteHydrantenCommand.CanExecute(null));
        vm.NaechsteHydrantenCommand.Execute(null);

        Assert.True(vm.HasNearest);
        Assert.Equal(HydrantenkarteViewModel.NearestCount, vm.Nearest.Count);
        Assert.Equal([22, 56, 111, 222, 334], vm.Nearest.Select(r => r.Metres));
        Assert.Equal([2, 3, 6, 12, 17], vm.Nearest.Select(r => r.BSchlaeuche));
        Assert.Equal("Überflurhydrant", vm.Nearest[2].Title);
        Assert.Equal("111 m Luftlinie · mind. 6 B-Schläuche", vm.Nearest[2].Text);
    }

    [Fact]
    public async Task The_list_numbers_its_rows_closest_first_and_hands_the_numbers_to_the_map()
    {
        var vm = await Open(North(30), North(2), North(10), North(50), North(5), North(20), North(40));
        vm.TapCommand.Execute(Marktplatz);
        Assert.Null(vm.Nummern);

        vm.NaechsteHydrantenCommand.Execute(null);

        Assert.Equal([1, 2, 3, 4, 5], vm.Nearest.Select(r => r.Nummer));
        var nummern = Assert.IsAssignableFrom<IReadOnlyDictionary<WaterPoint, int>>(vm.Nummern);
        Assert.Equal(vm.Nearest.Count, nummern.Count);
        Assert.All(vm.Nearest, r => Assert.Equal(r.Nummer, nummern[r.Point]));
        Assert.DoesNotContain(vm.Hydranten, h => !vm.Nearest.Any(r => ReferenceEquals(r.Point, h)) && nummern.ContainsKey(h));
    }

    [Fact]
    public async Task The_numbers_leave_the_map_with_the_list()
    {
        var vm = await Open(North(2), North(10));
        vm.TapCommand.Execute(Marktplatz);
        var changes = new List<string?>();
        vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        vm.NaechsteHydrantenCommand.Execute(null);
        Assert.NotNull(vm.Nummern);
        vm.ListeSchliessenCommand.Execute(null);
        Assert.Null(vm.Nummern);

        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[0]);
        Assert.Null(vm.Nummern);

        // The map draws the numbers from the binding, so every change of the list has to reach it.
        Assert.Equal(4, changes.Count(c => c == nameof(HydrantenkarteViewModel.Nummern)));
    }

    [Fact]
    public void A_hydrant_within_20_metres_needs_one_b_schlauch_and_says_so_in_the_singular()
    {
        var row = new HydrantRow(North(1), 11, 1);

        Assert.Equal("11 m Luftlinie · mind. 1 B-Schlauch", row.Text);
    }

    [Theory]
    [InlineData("Überflur", 150, "Überflurhydrant DN 150")]
    [InlineData("Unterflur", 80, "Unterflurhydrant DN 80")]
    [InlineData("Unterflur", null, "Unterflurhydrant")]
    [InlineData("unknown", 100, "Hydrant DN 100")]
    [InlineData("unknown", null, "Hydrant")]
    [InlineData("Unterflur", 1000, "Unterflurhydrant DN 1000")]
    public void A_row_is_headed_with_the_bauart_and_the_dn_and_leaves_out_what_osm_does_not_know(string type, int? dn, string title)
    {
        var row = new HydrantRow(North(1, type) with { NominalDiameter = dn }, 11, 1);

        Assert.Equal(title, row.Title);
    }

    [Fact]
    public async Task Choosing_a_hydrant_from_the_list_opens_its_card_closes_the_list_and_moves_the_map_to_it()
    {
        var far = North(40);
        var vm = await Open(North(2), far);
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);

        vm.WaehleCommand.Execute(vm.Nearest[1]);

        Assert.Same(far, vm.Selected);
        Assert.True(vm.HasSelected);
        Assert.False(vm.HasNearest);
        Assert.Equal(far.Position, vm.Map.Center);
    }

    [Fact]
    public async Task Choosing_nothing_changes_nothing()
    {
        var vm = await Open(North(2));
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);

        vm.WaehleCommand.Execute(null);
        vm.TapCommand.Execute(null);

        Assert.Null(vm.Selected);
        Assert.True(vm.HasNearest);
    }

    [Fact]
    public async Task The_list_and_the_card_can_be_closed()
    {
        var vm = await Open(North(2));
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[0]);
        vm.NaechsteHydrantenCommand.Execute(null);

        vm.ListeSchliessenCommand.Execute(null);
        vm.KarteSchliessenCommand.Execute(null);

        Assert.False(vm.HasNearest);
        Assert.False(vm.HasSelected);
    }

    [Fact]
    public async Task The_list_of_the_nearest_shows_the_vehicle_and_its_hydrants_on_the_map_together()
    {
        var vm = await Open(North(2), North(40), North(300));
        vm.TapCommand.Execute(Marktplatz);
        Assert.Null(vm.Uebersicht);

        vm.NaechsteHydrantenCommand.Execute(null);

        Assert.Equal([Marktplatz, .. vm.Nearest.Select(r => r.Point.Position)], vm.Uebersicht);
    }

    [Fact]
    public async Task Closing_a_hydrant_chosen_from_the_list_shows_all_of_the_list_on_the_map_again()
    {
        var vm = await Open(North(2), North(40));
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        var first = vm.Uebersicht;
        vm.WaehleCommand.Execute(vm.Nearest[1]);
        Assert.Same(first, vm.Uebersicht);

        vm.KarteSchliessenCommand.Execute(null);

        // A list of its own, so the map moves again though the places are the same.
        Assert.NotSame(first, vm.Uebersicht);
        Assert.Equal(first, vm.Uebersicht);
    }

    [Fact]
    public async Task Closing_a_hydrant_opened_on_the_bare_map_leaves_the_map_where_it_is()
    {
        var near = North(2);
        var vm = await Open(near);
        vm.TapCommand.Execute(Marktplatz);
        vm.TapCommand.Execute(near.Position);
        Assert.True(vm.HasSelected);

        vm.KarteSchliessenCommand.Execute(null);

        Assert.Null(vm.Uebersicht);
    }

    [Fact]
    public async Task Closing_a_hydrant_chosen_from_the_list_brings_the_list_and_its_numbers_back()
    {
        var vm = await Open(North(2), North(40));
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        var listed = vm.Nearest;
        vm.WaehleCommand.Execute(vm.Nearest[1]);
        Assert.False(vm.HasNearest);

        vm.KarteSchliessenCommand.Execute(null);

        Assert.False(vm.HasSelected);
        Assert.Equal(listed, vm.Nearest);
        Assert.NotNull(vm.Nummern);

        // Without a card there is nothing to close, and the list stays.
        vm.KarteSchliessenCommand.Execute(null);
        Assert.True(vm.HasNearest);

        vm.ListeSchliessenCommand.Execute(null);
        vm.KarteSchliessenCommand.Execute(null);
        Assert.False(vm.HasNearest);
    }

    [Fact]
    public async Task A_tap_beside_a_hydrant_opened_over_the_list_brings_the_list_back_too()
    {
        var near = North(2);
        var other = North(40);
        var vm = await Open(near, other);
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.TapCommand.Execute(near.Position);
        vm.TapCommand.Execute(other.Position);
        Assert.Same(other, vm.Selected);

        vm.TapCommand.Execute(new GeoPoint(Marktplatz.Latitude - 0.01, Marktplatz.Longitude));

        Assert.False(vm.HasSelected);
        Assert.Equal([near, other], vm.Nearest.Select(r => r.Point));
    }

    [Fact]
    public async Task A_hydrant_opened_from_the_bare_map_closes_to_the_map()
    {
        var near = North(2);
        var vm = await Open(near);
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[0]);
        vm.KarteSchliessenCommand.Execute(null);
        vm.ListeSchliessenCommand.Execute(null);

        vm.TapCommand.Execute(near.Position);
        vm.KarteSchliessenCommand.Execute(null);

        Assert.False(vm.HasSelected);
        Assert.False(vm.HasNearest);
    }

    [Fact]
    public async Task A_list_measured_from_another_vehicle_does_not_come_back()
    {
        var vm = await Open(North(2));
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[0]);

        vm.FahrzeugLoeschenCommand.Execute(null);
        vm.FahrzeugWirklichLoeschenCommand.Execute(null);
        vm.KarteSchliessenCommand.Execute(null);

        Assert.False(vm.HasNearest);
    }

    [Fact]
    public async Task A_tap_on_a_hydrant_after_placing_opens_its_card_and_a_tap_beside_it_closes_it()
    {
        var hydrant = North(30);
        var vm = await Open(hydrant);
        vm.TapCommand.Execute(Marktplatz);

        vm.TapCommand.Execute(hydrant.Position);
        Assert.Same(hydrant, vm.Selected);
        Assert.Equal(Marktplatz, vm.Fahrzeug);

        vm.TapCommand.Execute(Marktplatz);
        Assert.Null(vm.Selected);
    }

    [Fact]
    public async Task Verschieben_moves_the_vehicle_by_the_button_alone_and_clears_the_old_list()
    {
        var vm = await Open(North(2));
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        Assert.False(vm.VerschiebenAbbrechenCommand.CanExecute(null));

        vm.FahrzeugVerschiebenCommand.Execute(null);
        Assert.True(vm.ShowsAbbrechen);
        Assert.False(vm.FahrzeugVerschiebenCommand.CanExecute(null));
        Assert.False(vm.NaechsteHydrantenCommand.CanExecute(null));
        Assert.Equal(HydrantenkarteViewModel.MovingText, vm.Status);

        // A tap does nothing here: a finger that only meant to move the map must not set the vehicle.
        var moved = new GeoPoint(48.18, 11.26);
        vm.TapCommand.Execute(moved);
        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.True(vm.IsPlacing);
        Assert.Equal(HydrantenkarteViewModel.Persisted(Marktplatz), _settings.Get(HydrantenkarteViewModel.FahrzeugKey));

        vm.Map.ChangeViewCommand.Execute(new MapViewChange(moved, vm.Map.Zoom));
        vm.FahrzeugSetzenCommand.Execute(null);

        Assert.Equal(moved, vm.Fahrzeug);
        Assert.False(vm.ShowsAbbrechen);
        Assert.False(vm.HasNearest);
        Assert.Equal(HydrantenkarteViewModel.Persisted(moved), _settings.Get(HydrantenkarteViewModel.FahrzeugKey));
    }

    [Fact]
    public async Task Moving_can_be_called_off_and_the_vehicle_stays()
    {
        var vm = await Open(North(2));
        vm.TapCommand.Execute(Marktplatz);
        vm.FahrzeugVerschiebenCommand.Execute(null);

        vm.VerschiebenAbbrechenCommand.Execute(null);

        Assert.False(vm.IsPlacing);
        Assert.Equal(Marktplatz, vm.Fahrzeug);
    }

    [Fact]
    public async Task Loeschen_removes_the_vehicle_for_good_and_asks_for_a_new_one()
    {
        var vm = await Open(North(2));
        Assert.False(vm.FahrzeugLoeschenCommand.CanExecute(null));
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);

        vm.FahrzeugLoeschenCommand.Execute(null);
        vm.FahrzeugWirklichLoeschenCommand.Execute(null);

        Assert.False(vm.IsConfirmingLoeschen);
        Assert.Null(vm.Fahrzeug);
        Assert.True(vm.IsPlacing);
        Assert.False(vm.ShowsAbbrechen);
        Assert.False(vm.HasNearest);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
        Assert.Null(new HydrantenkarteViewModel(_library, _settings).Fahrzeug);
    }

    [Fact]
    public async Task A_vehicle_outside_every_pack_says_that_a_pack_is_missing()
    {
        var vm = await Open(North(2));

        vm.TapCommand.Execute(new GeoPoint(52.52, 13.40));

        Assert.Equal(HydrantenkarteViewModel.NoPackForFahrzeugText, vm.Status);
    }

    [Fact]
    public async Task Without_hydrants_there_is_nothing_to_list()
    {
        var vm = await Open();
        vm.TapCommand.Execute(Marktplatz);

        Assert.False(vm.NaechsteHydrantenCommand.CanExecute(null));
    }

    [Fact]
    public async Task Water_points_that_cannot_be_read_say_why()
    {
        _library.WaterFailure = new RegionPackException("Die Wasserentnahmestellen des Kartenpakets sind beschädigt.");

        var vm = await Open(North(2));

        Assert.Equal("Die Wasserentnahmestellen des Kartenpakets sind beschädigt.", vm.Status);
        Assert.Empty(vm.Hydranten);
    }

    [Fact]
    public async Task A_pack_installed_under_einstellungen_shows_on_the_open_map_at_once()
    {
        var vm = new HydrantenkarteViewModel(_library, _settings);
        Assert.False(vm.HasMap);
        _library.WaterPoints["ffb"] = [North(2)];

        await _library.InstallAsync(Ffb);
        await vm.Loading;

        Assert.True(vm.HasMap);
        Assert.NotNull(vm.Map.TileSource);
        Assert.Single(vm.Hydranten);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
    }

    [Fact]
    public async Task A_pack_removed_under_einstellungen_leaves_the_map()
    {
        var vm = await Open(North(2));

        _library.Remove(_library.GetInstalled()[0]);
        await vm.Loading;

        Assert.False(vm.HasMap);
        Assert.Empty(vm.Hydranten);
        Assert.Equal(HydrantenkarteViewModel.NoMapText, vm.Status);
    }

    [Fact]
    public async Task A_slow_load_that_finishes_after_a_newer_one_does_not_win()
    {
        _library.Preinstall(Ffb);
        _library.WaterPoints["ffb"] = [North(2)];
        var gate = new TaskCompletionSource<IReadOnlyList<WaterPoint>>();
        var slow = new GatedLibrary(_library, gate.Task);
        var vm = new HydrantenkarteViewModel(slow, _settings);
        var first = vm.Loading;

        slow.Gate = null;
        _library.WaterPoints["ffb"] = [North(2), North(3)];
        slow.RaiseChanged();
        await vm.Loading;
        gate.SetResult([North(9), North(10), North(11)]);
        await first;

        Assert.Equal(2, vm.Hydranten.Count);
    }

    [Fact]
    public void A_folder_that_cannot_be_read_says_why()
    {
        var vm = new HydrantenkarteViewModel(new BrokenLibrary(), _settings);

        Assert.Equal("Die installierten Kartenpakete sind nicht lesbar.", vm.Status);
        Assert.False(vm.HasMap);
    }

    [Fact]
    public async Task Without_a_location_service_no_richtungspfeil_is_offered()
    {
        var vm = await Open(North(2));
        vm.TapCommand.Execute(North(2).Position);

        Assert.False(vm.CanGuide);
        Assert.False(vm.PfeilStartenCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_richtungspfeil_opens_on_the_chosen_hydrant_and_closes_with_beenden()
    {
        var hydrant = North(30);
        _library.Preinstall(Ffb);
        _library.WaterPoints["ffb"] = [hydrant];
        var location = new FakeLocationSource();
        var compass = new FakeCompass();
        var vm = new HydrantenkarteViewModel(_library, _settings, location, compass, new FakeTimeProvider());
        await vm.Loading;
        vm.TapCommand.Execute(Marktplatz);
        Assert.True(vm.CanGuide);
        Assert.False(vm.PfeilStartenCommand.CanExecute(null));
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[0]);

        await vm.PfeilStartenCommand.ExecuteAsync(null);

        var pfeil = Assert.IsType<RichtungspfeilViewModel>(vm.Pfeil);
        Assert.True(vm.HasPfeil);
        Assert.Same(hydrant, pfeil.Target);
        Assert.True(location.IsRunning);
        Assert.True(compass.IsRunning);
        Assert.False(vm.PfeilStartenCommand.CanExecute(null));

        vm.PfeilBeendenCommand.Execute(null);

        Assert.Null(vm.Pfeil);
        Assert.False(location.IsRunning);
        Assert.False(compass.IsRunning);
    }

    [Fact]
    public async Task Leaving_the_page_stops_the_gps_and_the_compass()
    {
        var hydrant = North(30);
        _library.Preinstall(Ffb);
        _library.WaterPoints["ffb"] = [hydrant];
        var location = new FakeLocationSource();
        var compass = new FakeCompass();
        var vm = new HydrantenkarteViewModel(_library, _settings, location, compass);
        await vm.Loading;
        vm.TapCommand.Execute(Marktplatz);
        vm.TapCommand.Execute(hydrant.Position);
        await vm.PfeilStartenCommand.ExecuteAsync(null);

        vm.Leave();

        Assert.Null(vm.Pfeil);
        Assert.False(location.IsRunning);
        Assert.False(compass.IsRunning);
    }

    [Fact]
    public async Task Leaving_the_page_without_a_pfeil_changes_nothing()
    {
        var vm = await Open(North(2));
        vm.TapCommand.Execute(Marktplatz);

        vm.Leave();

        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.Null(vm.Pfeil);
    }

    // What the banner says is missing, it now also leads to (#129).
    [Fact]
    public void Without_a_map_the_banner_leads_to_the_kartenpakete()
    {
        var opened = 0;
        var vm = new HydrantenkarteViewModel(_library, _settings, openSettings: () => opened++);

        Assert.Equal(HydrantenkarteViewModel.NoMapText, vm.Status);
        Assert.Equal(HydrantenkarteViewModel.KartenpaketeLabel, vm.StatusActionLabel);
        Assert.False(vm.CanDecline);

        vm.StatusActionCommand.Execute(null);

        Assert.Equal(1, opened);
    }

    [Fact]
    public void Without_a_way_to_einstellungen_the_banner_has_no_button()
    {
        var vm = new HydrantenkarteViewModel(_library, _settings);

        Assert.Equal(HydrantenkarteViewModel.NoMapText, vm.Status);
        Assert.Null(vm.StatusActionLabel);
        vm.StatusActionCommand.Execute(null);
    }

    [Fact]
    public async Task A_vehicle_outside_every_pack_leads_to_the_kartenpakete_too()
    {
        var opened = 0;
        _library.Preinstall(Ffb);
        var vm = new HydrantenkarteViewModel(_library, _settings, openSettings: () => opened++);
        await vm.Loading;
        var heard = new List<string?>();
        vm.PropertyChanged += (_, e) => heard.Add(e.PropertyName);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
        Assert.Null(vm.StatusActionLabel);

        vm.TapCommand.Execute(new GeoPoint(50.0, 8.0));

        Assert.Equal(HydrantenkarteViewModel.NoPackForFahrzeugText, vm.Status);
        Assert.Equal(HydrantenkarteViewModel.KartenpaketeLabel, vm.StatusActionLabel);
        Assert.Contains(nameof(HydrantenkarteViewModel.StatusActionLabel), heard);
        vm.StatusActionCommand.Execute(null);
        Assert.Equal(1, opened);
    }

    [Fact]
    public void Packs_that_cannot_be_read_offer_no_button()
    {
        var vm = new HydrantenkarteViewModel(new BrokenLibrary(), _settings, openSettings: () => { }, systemSettings: new FakeSystemSettings());

        Assert.NotNull(vm.LoadError);
        Assert.Null(vm.StatusActionLabel);
    }

    [Fact]
    public async Task A_pack_installed_later_takes_the_button_away()
    {
        var vm = new HydrantenkarteViewModel(_library, _settings, openSettings: () => { });
        var heard = new List<string?>();
        vm.PropertyChanged += (_, e) => heard.Add(e.PropertyName);

        await _library.InstallAsync(Ffb);

        Assert.Null(vm.StatusActionLabel);
        Assert.Contains(nameof(HydrantenkarteViewModel.StatusActionLabel), heard);
    }

    // The card and the list open together left 53 dp of map on a small phone (#129).
    [Fact]
    public async Task Naechste_hydranten_closes_an_open_card()
    {
        var near = North(2);
        var vm = await Open(near, North(5));
        vm.TapCommand.Execute(Marktplatz);
        vm.TapCommand.Execute(near.Position);
        Assert.Same(near, vm.Selected);

        vm.NaechsteHydrantenCommand.Execute(null);

        Assert.Null(vm.Selected);
        Assert.True(vm.HasNearest);
    }

    [Fact]
    public async Task A_hydrant_tapped_on_the_map_closes_the_list_and_a_tap_beside_every_hydrant_leaves_it_open()
    {
        var near = North(2);
        var vm = await Open(near, North(5));
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);

        vm.TapCommand.Execute(new GeoPoint(Marktplatz.Latitude - 0.01, Marktplatz.Longitude));

        Assert.Null(vm.Selected);
        Assert.True(vm.HasNearest);

        vm.TapCommand.Execute(near.Position);

        Assert.Same(near, vm.Selected);
        Assert.False(vm.HasNearest);
    }

    private async Task<(HydrantenkarteViewModel Vm, FakeLocationSource Location, FakeSystemSettings System)> OpenWithSettings(bool withSystem = true)
    {
        _library.Preinstall(Ffb);
        _library.WaterPoints["ffb"] = [North(2)];
        var location = new FakeLocationSource();
        var system = new FakeSystemSettings();
        var vm = new HydrantenkarteViewModel(_library, _settings, location, new FakeCompass(), new FakeTimeProvider(), systemSettings: withSystem ? system : null);
        await vm.Loading;
        return (vm, location, system);
    }

    // Android: say what the position is for before asking a second time (#129).
    [Fact]
    public async Task Refused_once_mein_standort_says_what_it_is_for_before_it_asks_again()
    {
        var (vm, location, _) = await OpenWithSettings();
        location.NeedsExplanation = true;

        await vm.StandortZeigenCommand.ExecuteAsync(null);

        Assert.Equal(0, location.Starts);
        Assert.False(vm.IsLocating);
        Assert.Equal(HydrantenkarteViewModel.StandortErklaerungText, vm.Status);
        Assert.Equal(HydrantenkarteViewModel.FreigebenLabel, vm.StatusActionLabel);
        Assert.True(vm.CanDecline);

        await vm.StatusActionCommand.ExecuteAsync(null);

        Assert.Equal(1, location.Starts);
        Assert.True(vm.IsLocating);
        Assert.Equal(HydrantenkarteViewModel.StandortSuchtText, vm.Status);
        Assert.Null(vm.StatusActionLabel);
        Assert.False(vm.CanDecline);
    }

    [Fact]
    public async Task Nicht_jetzt_closes_the_explanation_without_asking()
    {
        var (vm, location, _) = await OpenWithSettings();
        location.NeedsExplanation = true;
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        var heard = new List<string?>();
        vm.PropertyChanged += (_, e) => heard.Add(e.PropertyName);

        vm.StandortAblehnenCommand.Execute(null);

        Assert.Equal(0, location.Starts);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
        Assert.Null(vm.StatusActionLabel);
        Assert.False(vm.CanDecline);
        Assert.Contains(nameof(HydrantenkarteViewModel.CanDecline), heard);
        Assert.Contains(nameof(HydrantenkarteViewModel.StatusActionLabel), heard);
    }

    [Fact]
    public async Task Nicht_jetzt_leaves_any_other_message_alone()
    {
        var (vm, location, _) = await OpenWithSettings();
        location.Access = LocationAccess.Denied;
        await vm.StandortZeigenCommand.ExecuteAsync(null);

        vm.StandortAblehnenCommand.Execute(null);

        Assert.Equal(HydrantenkarteViewModel.StandortVerweigertText, vm.Status);
    }

    [Fact]
    public async Task Refused_in_the_dialog_while_android_would_still_ask_it_explains_and_offers_the_dialog_again()
    {
        var (vm, location, _) = await OpenWithSettings();
        location.Access = LocationAccess.Denied;
        location.NeedsExplanationAfterDenial = true;

        await vm.StandortZeigenCommand.ExecuteAsync(null);

        Assert.Equal(1, location.Starts);
        Assert.Equal(HydrantenkarteViewModel.StandortErklaerungText, vm.Status);
        Assert.Equal(HydrantenkarteViewModel.FreigebenLabel, vm.StatusActionLabel);

        location.Access = LocationAccess.Granted;
        await vm.StatusActionCommand.ExecuteAsync(null);

        Assert.Equal(2, location.Starts);
        Assert.True(vm.IsLocating);
    }

    [Fact]
    public async Task Refused_for_good_the_banner_opens_the_app_s_page_in_android_s_settings()
    {
        var (vm, location, system) = await OpenWithSettings();
        location.Access = LocationAccess.Denied;

        await vm.StandortZeigenCommand.ExecuteAsync(null);

        Assert.Equal(HydrantenkarteViewModel.StandortVerweigertText, vm.Status);
        Assert.Equal(HydrantenkarteViewModel.AppEinstellungenLabel, vm.StatusActionLabel);
        Assert.False(vm.CanDecline);

        await vm.StatusActionCommand.ExecuteAsync(null);

        Assert.Equal(1, system.AppSettings);
        Assert.Equal(0, system.LocationSettings);
        Assert.Equal(1, location.Starts);
        Assert.Equal(HydrantenkarteViewModel.StandortVerweigertText, vm.Status);
    }

    [Fact]
    public async Task With_location_switched_off_the_banner_opens_android_s_location_settings()
    {
        var (vm, location, system) = await OpenWithSettings();
        location.Access = LocationAccess.SwitchedOff;

        await vm.StandortZeigenCommand.ExecuteAsync(null);

        Assert.Equal(HydrantenkarteViewModel.StandortAusText, vm.Status);
        Assert.Equal(HydrantenkarteViewModel.StandortEinschaltenLabel, vm.StatusActionLabel);

        await vm.StatusActionCommand.ExecuteAsync(null);

        Assert.Equal(0, system.AppSettings);
        Assert.Equal(1, system.LocationSettings);
        Assert.Equal(HydrantenkarteViewModel.StandortAusText, vm.Status);
    }

    [Theory]
    [InlineData(LocationAccess.Denied)]
    [InlineData(LocationAccess.SwitchedOff)]
    public async Task Without_a_way_to_android_s_settings_the_message_has_no_button(LocationAccess access)
    {
        var (vm, location, _) = await OpenWithSettings(withSystem: false);
        location.Access = access;

        await vm.StandortZeigenCommand.ExecuteAsync(null);

        Assert.Null(vm.StatusActionLabel);
    }

    [Theory]
    [InlineData(LocationAccess.Denied)]
    [InlineData(LocationAccess.SwitchedOff)]
    public async Task Settings_that_do_not_open_say_so(LocationAccess access)
    {
        var (vm, location, system) = await OpenWithSettings();
        system.Opens = false;
        location.Access = access;
        await vm.StandortZeigenCommand.ExecuteAsync(null);

        await vm.StatusActionCommand.ExecuteAsync(null);

        Assert.Equal(HydrantenkarteViewModel.EinstellungenFehlerText, vm.Status);
        Assert.Null(vm.StatusActionLabel);
    }

    // A dot drawn as if it were exact, a kilometre or two off (#129).
    [Fact]
    public async Task With_only_the_approximate_position_the_dot_comes_with_a_warning_and_the_way_to_the_permission()
    {
        var (vm, location, system) = await OpenWithSettings();
        location.IsApproximate = true;
        await vm.StandortZeigenCommand.ExecuteAsync(null);

        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch, accuracy: 1800);

        Assert.NotNull(vm.Standort);
        Assert.False(vm.IsLocating);
        Assert.Equal(HydrantenkarteViewModel.StandortUngefaehrText, vm.Status);
        Assert.Equal(HydrantenkarteViewModel.AppEinstellungenLabel, vm.StatusActionLabel);

        await vm.StatusActionCommand.ExecuteAsync(null);

        Assert.Equal(1, system.AppSettings);
    }

    // The arrow is followed on foot; a dark screen would also stop the GPS (#129).
    [Fact]
    public async Task The_richtungspfeil_keeps_the_screen_on_until_it_is_closed_or_the_page_is_left()
    {
        _library.Preinstall(Ffb);
        var near = North(2);
        _library.WaterPoints["ffb"] = [near];
        var awake = new FakeScreenAwake();
        var vm = new HydrantenkarteViewModel(_library, _settings, new FakeLocationSource(), new FakeCompass(), new FakeTimeProvider(), awake: awake);
        await vm.Loading;
        vm.TapCommand.Execute(Marktplatz);
        vm.TapCommand.Execute(near.Position);
        Assert.False(awake.IsOn);

        await vm.PfeilStartenCommand.ExecuteAsync(null);

        Assert.Equal([HydrantenModule.HelperId], awake.Holders);

        vm.PfeilBeendenCommand.Execute(null);

        Assert.False(awake.IsOn);

        await vm.PfeilStartenCommand.ExecuteAsync(null);
        vm.Leave();

        Assert.False(awake.IsOn);
        Assert.Equal(2, awake.Holds);
        Assert.Equal(2, awake.Releases);
    }

    private Task<(HydrantenkarteViewModel Vm, FakeLocationSource Location)> OpenWithLocation(params WaterPoint[] points) =>
        OpenWithLocation(new FakeTimeProvider(), points);

    private async Task<(HydrantenkarteViewModel Vm, FakeLocationSource Location)> OpenWithLocation(FakeTimeProvider clock, params WaterPoint[] points)
    {
        _library.Preinstall(Ffb);
        _library.WaterPoints["ffb"] = points;
        var location = new FakeLocationSource();
        var vm = new HydrantenkarteViewModel(_library, _settings, location, new FakeCompass(), clock);
        await vm.Loading;
        return (vm, location);
    }

    [Fact]
    public async Task Mein_standort_centres_on_the_first_fix_marks_it_and_switches_the_gps_off()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        var here = new GeoPoint(48.20, 11.30);

        var locating = vm.StandortZeigenCommand.ExecuteAsync(null);
        await locating;
        Assert.True(vm.IsLocating);
        Assert.Equal(HydrantenkarteViewModel.StandortSuchtText, vm.Status);
        Assert.False(vm.StandortZeigenCommand.CanExecute(null));
        location.Move(here, DateTimeOffset.UnixEpoch);

        Assert.Equal(here, vm.Standort);
        Assert.Equal(here, Assert.Single(vm.StandortMarks));
        Assert.Equal(here, vm.Map.Center);
        Assert.True(vm.Map.Zoom >= HydrantenkarteViewModel.CloseZoom);
        Assert.False(vm.IsLocating);
        Assert.False(location.IsRunning);
        Assert.Equal(1, location.Stops);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
        Assert.True(vm.StandortZeigenCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_later_fix_does_not_move_the_map_again()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 14));

        location.Move(new GeoPoint(48.21, 11.31), DateTimeOffset.UnixEpoch);

        Assert.Equal(Marktplatz, vm.Map.Center);
        Assert.Equal(new GeoPoint(48.20, 11.30), vm.Standort);
    }

    [Fact]
    public async Task A_coarse_first_fix_is_refined_until_one_is_accurate_enough()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        var coarse = new GeoPoint(48.20, 11.30);
        var exact = new GeoPoint(48.2001, 11.3002);
        await vm.StandortZeigenCommand.ExecuteAsync(null);

        location.Move(coarse, DateTimeOffset.UnixEpoch, accuracy: 40);

        Assert.Equal(coarse, vm.Standort);
        Assert.Equal(coarse, vm.Map.Center);
        Assert.True(vm.IsLocating);
        Assert.True(location.IsRunning);
        Assert.Equal(HydrantenkarteViewModel.StandortVerfeinertText(40), vm.Status);

        location.Move(exact, DateTimeOffset.UnixEpoch, accuracy: 6);

        Assert.Equal(exact, vm.Standort);
        Assert.Equal(6, vm.StandortGenauigkeit);
        Assert.Equal(coarse, vm.Map.Center);
        Assert.False(vm.IsLocating);
        Assert.False(location.IsRunning);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
    }

    [Fact]
    public async Task A_worse_fix_while_refining_does_not_replace_a_better_one()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        var better = new GeoPoint(48.20, 11.30);
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(better, DateTimeOffset.UnixEpoch, accuracy: 25);

        location.Move(new GeoPoint(48.21, 11.31), DateTimeOffset.UnixEpoch, accuracy: 60);

        Assert.Equal(better, vm.Standort);
        Assert.Equal(25, vm.StandortGenauigkeit);
    }

    [Fact]
    public async Task Without_an_accurate_fix_the_search_ends_after_its_time_with_the_best_one_and_says_so()
    {
        var clock = new FakeTimeProvider();
        var (vm, location) = await OpenWithLocation(clock, North(2));
        var best = new GeoPoint(48.20, 11.30);
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(best, DateTimeOffset.UnixEpoch, accuracy: 100);

        clock.Advance(HydrantenkarteViewModel.SuchdauerMax);
        location.Move(new GeoPoint(48.21, 11.31), DateTimeOffset.UnixEpoch, accuracy: 120);

        Assert.Equal(best, vm.Standort);
        Assert.False(vm.IsLocating);
        Assert.False(location.IsRunning);
        Assert.Equal(HydrantenkarteViewModel.StandortUngenauText(100), vm.Status);
        Assert.Equal("± 100 m", vm.StandortBadge);
    }

    [Fact]
    public async Task Mein_standort_while_refining_brings_the_map_back_to_the_dot()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        var coarse = new GeoPoint(48.20, 11.30);
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(coarse, DateTimeOffset.UnixEpoch, accuracy: 40);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 14));

        Assert.True(vm.StandortZeigenCommand.CanExecute(null));
        await vm.StandortZeigenCommand.ExecuteAsync(null);

        Assert.Equal(coarse, vm.Map.Center);
        Assert.True(vm.Map.Zoom >= HydrantenkarteViewModel.CloseZoom);
        Assert.True(vm.IsLocating);
        Assert.Equal(1, location.Starts);
    }

    [Fact]
    public async Task A_newer_fix_as_accurate_as_the_best_moves_the_dot()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        var later = new GeoPoint(48.2002, 11.3001);
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch, accuracy: 30);

        location.Move(later, DateTimeOffset.UnixEpoch, accuracy: 30);

        Assert.Equal(later, vm.Standort);
    }

    [Fact]
    public async Task A_fix_exactly_as_accurate_as_needed_ends_the_search()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        await vm.StandortZeigenCommand.ExecuteAsync(null);

        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch, accuracy: HydrantenkarteViewModel.GenauGenugMetres);

        Assert.False(vm.IsLocating);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
    }

    [Fact]
    public async Task The_accuracy_circle_has_the_fixs_radius_at_the_maps_scale()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch, accuracy: 40);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(vm.Map.Center, 18));

        var kreis = Assert.Single(vm.StandortKreise);
        var expected = 2 * 40 / WebMercator.MetresPerPixel(48.20, 18);
        Assert.True(Math.Abs(kreis.Durchmesser - expected) <= 0.01);

        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(vm.Map.Center, 19));
        Assert.Contains(nameof(HydrantenkarteViewModel.StandortKreise), changed);
        Assert.True(Math.Abs(Assert.Single(vm.StandortKreise).Durchmesser - (2 * expected)) <= 0.01);
    }

    [Fact]
    public async Task An_accuracy_circle_no_bigger_than_the_dot_is_not_drawn()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch, accuracy: 5);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(vm.Map.Center, 14));

        Assert.Empty(vm.StandortKreise);
    }

    [Theory]
    [InlineData(LocationAccess.Denied, HydrantenkarteViewModel.StandortVerweigertText)]
    [InlineData(LocationAccess.SwitchedOff, HydrantenkarteViewModel.StandortAusText)]
    public async Task Without_a_position_mein_standort_says_why_and_moves_nothing(LocationAccess access, string text)
    {
        var (vm, location) = await OpenWithLocation(North(2));
        location.Access = access;
        var centre = vm.Map.Center;

        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch);

        Assert.Equal(text, vm.Status);
        Assert.False(vm.IsLocating);
        Assert.Null(vm.Standort);
        Assert.Equal(centre, vm.Map.Center);
        Assert.False(location.IsRunning);
    }

    [Fact]
    public void Without_a_location_service_there_is_no_mein_standort() =>
        Assert.False(new HydrantenkarteViewModel(_library, _settings).StandortZeigenCommand.CanExecute(null));

    [Fact]
    public async Task Leaving_the_page_while_locating_switches_the_gps_off_and_the_dot_goes_with_it()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch);
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        Assert.True(location.IsRunning);

        vm.Leave();
        location.Move(new GeoPoint(48.21, 11.31), DateTimeOffset.UnixEpoch);

        Assert.False(location.IsRunning);
        Assert.False(vm.IsLocating);
        Assert.Null(vm.Standort);
        Assert.Empty(vm.StandortMarks);
        Assert.Null(vm.StandortMeldung);
    }

    [Fact]
    public async Task Left_while_the_permission_dialog_is_open_the_gps_does_not_run_on()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        location.PermissionGate = new TaskCompletionSource();
        var centre = vm.Map.Center;
        var locating = vm.StandortZeigenCommand.ExecuteAsync(null);

        vm.Leave();
        location.PermissionGate.SetResult();
        await locating;
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch);

        Assert.False(location.IsRunning);
        Assert.Equal(centre, vm.Map.Center);
        Assert.Null(vm.Standort);
    }

    [Fact]
    public async Task The_richtungspfeil_takes_the_gps_over_from_a_locate_still_waiting()
    {
        var hydrant = North(30);
        var (vm, location) = await OpenWithLocation(hydrant);
        vm.TapCommand.Execute(Marktplatz);
        vm.TapCommand.Execute(hydrant.Position);
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        var stops = location.Stops;

        await vm.PfeilStartenCommand.ExecuteAsync(null);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch);

        Assert.False(vm.IsLocating);
        Assert.Null(vm.Standort);
        Assert.Equal(stops, location.Stops);
        Assert.True(location.IsRunning);
        Assert.NotNull(vm.Pfeil?.Fix);
        Assert.False(vm.StandortZeigenCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_richtungspfeil_opened_during_the_permission_dialog_keeps_the_gps()
    {
        var hydrant = North(30);
        var (vm, location) = await OpenWithLocation(hydrant);
        vm.TapCommand.Execute(Marktplatz);
        vm.TapCommand.Execute(hydrant.Position);
        location.PermissionGate = new TaskCompletionSource();
        var locating = vm.StandortZeigenCommand.ExecuteAsync(null);

        var arrow = vm.PfeilStartenCommand.ExecuteAsync(null);
        location.PermissionGate.SetResult();
        await locating;
        await arrow;

        Assert.True(location.IsRunning);
        Assert.Equal(0, location.Stops);
    }

    // Opening the map shows where the phone is, as MEIN STANDORT would (#180).
    [Fact]
    public async Task Coming_to_the_page_without_a_vehicle_centres_the_map_on_the_phone()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        var here = new GeoPoint(48.20, 11.30);

        vm.Enter();
        Assert.True(vm.IsLocating);
        location.Move(here, DateTimeOffset.UnixEpoch);

        Assert.Equal(here, vm.Standort);
        Assert.Equal(here, vm.Map.Center);
        Assert.True(vm.Map.Zoom >= HydrantenkarteViewModel.CloseZoom);
        Assert.False(location.IsRunning);
        Assert.Equal(1, location.Stops);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
    }

    [Fact]
    public async Task Coming_to_the_page_with_a_vehicle_leaves_the_map_on_it()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        vm.TapCommand.Execute(Marktplatz);

        vm.Enter();

        Assert.Equal(0, location.Starts);
        Assert.False(vm.IsLocating);
        Assert.Equal(Marktplatz, vm.Map.Center);
    }

    [Fact]
    public async Task Coming_to_the_page_without_the_permission_does_not_ask_for_it()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        location.IsGranted = false;

        vm.Enter();

        Assert.Equal(0, location.Starts);
        Assert.False(vm.IsLocating);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
        Assert.True(vm.StandortZeigenCommand.CanExecute(null));
    }

    // The search on opening is not announced: it would be said every time the map is opened.
    [Fact]
    public async Task Coming_to_the_page_searches_without_a_word()
    {
        var (vm, location) = await OpenWithLocation(North(2));

        vm.Enter();

        Assert.True(location.IsRunning);
        Assert.Null(vm.StandortMeldung);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
    }

    [Theory]
    [InlineData(LocationAccess.Denied)]
    [InlineData(LocationAccess.SwitchedOff)]
    public async Task Coming_to_the_page_without_a_position_says_nothing(LocationAccess access)
    {
        var (vm, location) = await OpenWithLocation(North(2));
        location.Access = access;

        vm.Enter();

        Assert.False(vm.IsLocating);
        Assert.Null(vm.StandortMeldung);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
        Assert.True(vm.StandortZeigenCommand.CanExecute(null));
    }

    // Indoors the first fix can take long; MEIN STANDORT then says that it searches, without a second start.
    [Fact]
    public async Task Mein_standort_during_the_search_on_opening_says_it_searches_and_starts_nothing_more()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        vm.Enter();
        Assert.True(vm.StandortZeigenCommand.CanExecute(null));

        await vm.StandortZeigenCommand.ExecuteAsync(null);

        Assert.Equal(1, location.Starts);
        Assert.Equal(HydrantenkarteViewModel.StandortSuchtText, vm.Status);
        Assert.False(vm.StandortZeigenCommand.CanExecute(null));
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
        Assert.True(vm.StandortZeigenCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_vehicle_set_during_the_search_on_opening_ends_it_and_keeps_the_map_on_the_pin()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        vm.Enter();

        vm.TapCommand.Execute(Marktplatz);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch);

        Assert.False(vm.IsLocating);
        Assert.False(location.IsRunning);
        Assert.Null(vm.Standort);
        Assert.Equal(Marktplatz, vm.Map.Center);
    }

    [Fact]
    public async Task Leaving_during_the_search_on_opening_switches_the_gps_off_and_coming_back_searches_again()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        vm.Enter();

        vm.Leave();
        Assert.False(location.IsRunning);
        Assert.False(vm.IsLocating);

        vm.Enter();
        Assert.Equal(2, location.Starts);
        Assert.True(vm.IsLocating);
    }

    [Fact]
    public void Without_a_location_service_coming_to_the_page_changes_nothing()
    {
        var vm = new HydrantenkarteViewModel(_library, _settings);

        vm.Enter();

        Assert.False(vm.IsLocating);
    }

    // The fake library, with the water points of a load held back until a test lets them go.
    private sealed class GatedLibrary(FakeRegionPackLibrary inner, Task<IReadOnlyList<WaterPoint>>? gate) : IRegionPackLibrary
    {
        public event EventHandler? InstalledChanged;

        public Task<IReadOnlyList<WaterPoint>>? Gate { get; set; } = gate;

        public void RaiseChanged() => InstalledChanged?.Invoke(this, EventArgs.Empty);

        public Task<IReadOnlyList<RegionPackInfo>> GetCatalogAsync(CancellationToken cancellationToken = default) => inner.GetCatalogAsync(cancellationToken);

        public IReadOnlyList<InstalledRegionPack> GetInstalled() => inner.GetInstalled();

        public Task<InstalledRegionPack> InstallAsync(RegionPackInfo pack, IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
            inner.InstallAsync(pack, progress, cancellationToken);

        public Task<InstalledRegionPack> InstallRoadsAsync(InstalledRegionPack pack, RegionPackRoads roads, IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
            inner.InstallRoadsAsync(pack, roads, progress, cancellationToken);

        public Task<RoadNetwork> GetRoadsAsync(InstalledRegionPack pack, GeoBox window, Fortbewegung mode, CancellationToken cancellationToken = default) =>
            inner.GetRoadsAsync(pack, window, mode, cancellationToken);

        public Task<IReadOnlyList<WaterPoint>> GetWaterPointsAsync(InstalledRegionPack pack, CancellationToken cancellationToken = default) =>
            Gate ?? inner.GetWaterPointsAsync(pack, cancellationToken);

        public void Remove(InstalledRegionPack pack) => inner.Remove(pack);
    }

    private sealed class BrokenLibrary : IRegionPackLibrary
    {
        public event EventHandler? InstalledChanged
        {
            add { }
            remove { }
        }

        public Task<IReadOnlyList<RegionPackInfo>> GetCatalogAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IReadOnlyList<InstalledRegionPack> GetInstalled() => throw new RegionPackException("Die installierten Kartenpakete sind nicht lesbar.");

        public Task<InstalledRegionPack> InstallAsync(RegionPackInfo pack, IProgress<double>? progress = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstalledRegionPack> InstallRoadsAsync(InstalledRegionPack pack, RegionPackRoads roads, IProgress<double>? progress = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<RoadNetwork> GetRoadsAsync(InstalledRegionPack pack, GeoBox window, Fortbewegung mode, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<WaterPoint>> GetWaterPointsAsync(InstalledRegionPack pack, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public void Remove(InstalledRegionPack pack) => throw new NotSupportedException();
    }

    // The vehicle is Einsatz data, and FZG LÖSCHEN sits beside FZG VERSCHIEBEN (#129).
    [Fact]
    public async Task Fzg_loeschen_asks_first_and_behalten_keeps_everything()
    {
        var reader = new FakeScreenReader();
        _library.Preinstall(Ffb);
        _library.WaterPoints["ffb"] = [North(2)];
        var vm = new HydrantenkarteViewModel(_library, _settings, screenReader: reader);
        await vm.Loading;
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        Assert.True(vm.ShowsActions);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.FahrzeugLoeschenCommand.Execute(null);

        Assert.True(vm.IsConfirmingLoeschen);
        Assert.False(vm.ShowsActions);
        Assert.Contains(nameof(vm.ShowsActions), changed);
        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.True(vm.HasNearest);
        Assert.Equal(HydrantenkarteViewModel.LoeschenFrage, reader.Said[^1]);
        Assert.Equal(HydrantenkarteViewModel.Persisted(Marktplatz), _settings.Get(HydrantenkarteViewModel.FahrzeugKey));

        vm.FahrzeugBehaltenCommand.Execute(null);

        Assert.False(vm.IsConfirmingLoeschen);
        Assert.True(vm.ShowsActions);
        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.False(vm.IsPlacing);
        Assert.True(vm.HasNearest);
    }

    [Fact]
    public async Task Wirklich_loeschen_does_nothing_unless_the_question_is_open()
    {
        var vm = await Open(North(2));
        vm.TapCommand.Execute(Marktplatz);

        vm.FahrzeugWirklichLoeschenCommand.Execute(null);

        Assert.Equal(Marktplatz, vm.Fahrzeug);
        Assert.False(vm.IsPlacing);

        vm.FahrzeugLoeschenCommand.Execute(null);
        vm.FahrzeugBehaltenCommand.Execute(null);
        vm.FahrzeugWirklichLoeschenCommand.Execute(null);

        Assert.Equal(Marktplatz, vm.Fahrzeug);
    }

    [Fact]
    public async Task While_the_vehicle_is_placed_the_actions_are_not_shown()
    {
        var vm = await Open(North(2));
        Assert.False(vm.ShowsActions);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.TapCommand.Execute(Marktplatz);

        Assert.True(vm.ShowsActions);
        Assert.Contains(nameof(vm.ShowsActions), changed);
    }

    // #261: one hydrant, one action. The bar under the card offers only the way to it.
    [Fact]
    public async Task Opening_a_hydrant_hides_the_vehicle_actions_and_offers_the_pfeil()
    {
        var (vm, _) = await OpenWithLocation(North(30));
        vm.TapCommand.Execute(Marktplatz);
        Assert.True(vm.ShowsActions);
        Assert.False(vm.ShowsPfeil);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.TapCommand.Execute(North(30).Position);

        Assert.True(vm.HasSelected);
        Assert.False(vm.ShowsActions);
        Assert.True(vm.ShowsPfeil);
        Assert.Contains(nameof(vm.ShowsActions), changed);
        Assert.Contains(nameof(vm.ShowsPfeil), changed);
    }

    [Fact]
    public async Task Opening_a_hydrant_over_the_loeschen_question_drops_the_question()
    {
        var (vm, _) = await OpenWithLocation(North(30));
        vm.TapCommand.Execute(Marktplatz);
        vm.FahrzeugLoeschenCommand.Execute(null);

        vm.TapCommand.Execute(North(30).Position);

        Assert.True(vm.ShowsPfeil);
        Assert.False(vm.IsConfirmingLoeschen);
        vm.FahrzeugWirklichLoeschenCommand.Execute(null);
        Assert.Equal(Marktplatz, vm.Fahrzeug);

        vm.KarteSchliessenCommand.Execute(null);

        Assert.True(vm.ShowsActions);
    }

    [Fact]
    public async Task Closing_the_hydrant_brings_the_vehicle_actions_back()
    {
        var (vm, _) = await OpenWithLocation(North(30));
        vm.TapCommand.Execute(Marktplatz);
        vm.TapCommand.Execute(North(30).Position);

        vm.KarteSchliessenCommand.Execute(null);

        Assert.True(vm.ShowsActions);
        Assert.False(vm.ShowsPfeil);
    }

    [Fact]
    public async Task Back_ends_the_pfeil_then_closes_the_card_to_the_list_and_then_leaves_the_page()
    {
        var (vm, _) = await OpenWithLocation(North(30));
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[0]);
        await vm.PfeilStartenCommand.ExecuteAsync(null);
        Assert.True(vm.HasPfeil);

        Assert.True(vm.TryGoBack());
        Assert.False(vm.HasPfeil);
        Assert.True(vm.HasSelected);

        Assert.True(vm.TryGoBack());
        Assert.False(vm.HasSelected);
        Assert.True(vm.HasNearest);

        Assert.False(vm.TryGoBack());
    }

    [Fact]
    public async Task Without_a_location_service_an_open_hydrant_offers_no_pfeil()
    {
        var vm = await Open(North(30));
        vm.TapCommand.Execute(Marktplatz);

        vm.TapCommand.Execute(North(30).Position);

        Assert.False(vm.ShowsPfeil);
        Assert.False(vm.ShowsActions);
    }

    // #261: the circle already says it; a badge on MEIN STANDORT keeps the number, the map stays free.
    [Fact]
    public async Task A_search_ending_good_enough_for_a_way_shows_a_badge_not_a_sentence()
    {
        var clock = new FakeTimeProvider();
        var (vm, location) = await OpenWithLocation(clock, North(2));
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch, accuracy: 30);
        Assert.Null(vm.StandortBadge);

        clock.Advance(HydrantenkarteViewModel.SuchdauerMax);
        location.Move(new GeoPoint(48.21, 11.31), DateTimeOffset.UnixEpoch, accuracy: 45);

        Assert.False(vm.IsLocating);
        Assert.Equal("± 30 m", vm.StandortBadge);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, vm.Status);
    }

    [Fact]
    public async Task An_accurate_fix_needs_no_badge()
    {
        var (vm, location) = await OpenWithLocation(North(2));
        await vm.StandortZeigenCommand.ExecuteAsync(null);

        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch, accuracy: 6);

        Assert.Null(vm.StandortBadge);
    }

    [Fact]
    public async Task The_badge_leaves_with_the_page()
    {
        var clock = new FakeTimeProvider();
        var (vm, location) = await OpenWithLocation(clock, North(2));
        await vm.StandortZeigenCommand.ExecuteAsync(null);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch, accuracy: 30);
        clock.Advance(HydrantenkarteViewModel.SuchdauerMax);
        location.Move(new GeoPoint(48.20, 11.30), DateTimeOffset.UnixEpoch, accuracy: 30);
        Assert.NotNull(vm.StandortBadge);

        vm.Leave();

        Assert.Null(vm.StandortBadge);
    }

    // #261: the licence line takes one line on the map; the full text is one tap away.
    [Fact]
    public async Task The_sources_open_and_close_and_are_closed_on_leaving()
    {
        var vm = await Open(North(2));
        Assert.False(vm.ZeigtQuellen);

        vm.QuellenZeigenCommand.Execute(null);
        Assert.True(vm.ZeigtQuellen);

        vm.QuellenZeigenCommand.Execute(null);
        Assert.False(vm.ZeigtQuellen);

        vm.QuellenZeigenCommand.Execute(null);
        vm.Leave();
        Assert.False(vm.ZeigtQuellen);
    }

    [Fact]
    public async Task Back_closes_the_sources_then_the_hydrant_under_them_then_leaves()
    {
        var vm = await Open(North(30));
        vm.TapCommand.Execute(Marktplatz);
        vm.TapCommand.Execute(North(30).Position);
        vm.QuellenZeigenCommand.Execute(null);

        Assert.True(vm.TryGoBack());
        Assert.False(vm.ZeigtQuellen);
        Assert.True(vm.HasSelected);

        Assert.True(vm.TryGoBack());
        Assert.False(vm.HasSelected);

        Assert.False(vm.TryGoBack());
    }

    // A Back that is shown before it happens asks first: each of the three alone is something to close.
    [Fact]
    public async Task The_page_has_something_for_back_to_close_while_the_sources_a_hydrant_or_the_pfeil_is_open()
    {
        var (vm, _) = await OpenWithLocation(North(30));
        vm.TapCommand.Execute(Marktplatz);
        Assert.False(vm.CanGoBack);

        vm.QuellenZeigenCommand.Execute(null);
        Assert.False(vm.HasSelected);
        Assert.True(vm.CanGoBack);

        vm.QuellenZeigenCommand.Execute(null);
        Assert.False(vm.CanGoBack);

        vm.TapCommand.Execute(North(30).Position);
        Assert.True(vm.HasSelected);
        Assert.True(vm.CanGoBack);

        await vm.PfeilStartenCommand.ExecuteAsync(null);
        Assert.True(vm.HasPfeil);
        Assert.True(vm.CanGoBack);

        Assert.True(vm.TryGoBack());
        Assert.True(vm.TryGoBack());
        Assert.False(vm.CanGoBack);
    }

    // #261: the result is the biggest text, the B-Schläuche and the Luftlinie under it.
    [Fact]
    public void A_row_with_a_schlauchweg_leads_with_it_and_says_the_rest_under_it()
    {
        var row = new HydrantRow(North(1), 93, 0, 105);

        Assert.Equal("105 m Schlauchweg", row.ErgebnisText);
        Assert.Equal("6 B-Schläuche · Luftlinie 93 m", row.NebenText);
    }

    [Fact]
    public void A_row_without_a_schlauchweg_leads_with_the_luftlinie_and_says_mindestens()
    {
        var row = new HydrantRow(North(1), 11, 0);

        Assert.Equal("11 m Luftlinie", row.ErgebnisText);
        Assert.Equal("mind. 1 B-Schlauch", row.NebenText);
    }

    // #261: the card says Bauart and DN once, in its heading, and Lage and Abgänge on one line.
    [Fact]
    public async Task The_card_is_headed_with_type_and_dn_and_lists_only_what_the_heading_and_the_lage_line_leave()
    {
        var hydrant = North(30) with
        {
            NominalDiameter = 150,
            Lage = "Gehweg",
            Outlets = "2×B",
            IsPrivate = true,
            Details =
            [
                new WaterPointDetail(WaterPointDetail.TypeLabel, "Überflur"),
                new WaterPointDetail("Durchmesser", "DN 150"),
                new WaterPointDetail("Druck", "6 bar"),
                new WaterPointDetail("Abgänge", "2×B"),
                new WaterPointDetail("Lage", "Gehweg"),
                new WaterPointDetail("Nummer", "H 12"),
                new WaterPointDetail("Zugang", "privat"),
            ],
        };
        var vm = await Open(hydrant);
        vm.TapCommand.Execute(Marktplatz);
        Assert.Null(vm.KartenTitel);

        vm.TapCommand.Execute(hydrant.Position);

        Assert.Equal("Überflurhydrant DN 150", vm.KartenTitel);
        Assert.Equal("Gehweg · 2×B · privat", vm.KartenLage);
        Assert.Equal(["Druck", "Nummer"], vm.WeitereAngaben.Select(d => d.Label));
    }

    [Fact]
    public async Task A_card_keeps_a_bauart_or_a_diameter_its_heading_cannot_say()
    {
        var hydrant = North(30) with
        {
            Details =
            [
                new WaterPointDetail(WaterPointDetail.TypeLabel, "Steigrohr"),
                new WaterPointDetail("Durchmesser", "Rohr groß"),
            ],
        };
        var vm = await Open(hydrant);
        vm.TapCommand.Execute(Marktplatz);

        vm.TapCommand.Execute(hydrant.Position);

        Assert.Equal("Hydrant", vm.KartenTitel);
        Assert.Null(vm.KartenLage);
        Assert.Equal([WaterPointDetail.TypeLabel, "Durchmesser"], vm.WeitereAngaben.Select(d => d.Label));
    }

    // OSM's access=no makes the hydrant private, which the Lage line says, but "kein" Zugang says more.
    [Fact]
    public async Task A_card_keeps_a_zugang_the_word_privat_does_not_cover()
    {
        var hydrant = North(30) with
        {
            IsPrivate = true,
            Details = [new WaterPointDetail("Zugang", "kein")],
        };
        var vm = await Open(hydrant);
        vm.TapCommand.Execute(Marktplatz);

        vm.TapCommand.Execute(hydrant.Position);

        Assert.Equal("privat", vm.KartenLage);
        Assert.Equal(["Zugang"], vm.WeitereAngaben.Select(d => d.Label));
    }

    [Theory]
    [InlineData(412, 852, Kartenanordnung.Gestapelt)]
    [InlineData(915, 350, Kartenanordnung.Seite)]
    [InlineData(1194, 774, Kartenanordnung.SeiteMitKarte)]
    [InlineData(834, 1134, Kartenanordnung.Spalten)]
    [InlineData(800, 500, Kartenanordnung.Gestapelt)]
    [InlineData(1024, 1306, Kartenanordnung.Spalten)]
    [InlineData(867, 609, Kartenanordnung.Seite)]
    [InlineData(840, 660, Kartenanordnung.SeiteMitKarte)]
    [InlineData(840, 659, Kartenanordnung.Seite)]
    [InlineData(839, 800, Kartenanordnung.Spalten)]
    [InlineData(840, 840, Kartenanordnung.Spalten)]
    [InlineData(700, 800, Kartenanordnung.Spalten)]
    [InlineData(700, 799, Kartenanordnung.Gestapelt)]
    [InlineData(699, 800, Kartenanordnung.Gestapelt)]
    public void The_size_of_the_page_decides_the_layout(double width, double height, Kartenanordnung expected) =>
        Assert.Equal(expected, HydrantenkarteViewModel.AnordnungFuer(width, height));

    [Fact]
    public async Task With_room_for_both_the_list_and_its_numbers_stay_beside_the_card()
    {
        var vm = await Open(North(1), North(2));
        vm.Passe(1194, 774);
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);

        vm.WaehleCommand.Execute(vm.Nearest[1]);

        Assert.True(vm.HasSelected);
        Assert.Equal(2, vm.Nearest.Count);
        Assert.NotNull(vm.Nummern);
        Assert.True(vm.ShowsActions);

        vm.KarteSchliessenCommand.Execute(null);

        Assert.False(vm.HasSelected);
        Assert.Equal(2, vm.Nearest.Count);
    }

    [Fact]
    public async Task Turning_the_tablet_with_a_card_open_loses_neither_the_card_nor_the_list()
    {
        var vm = await Open(North(1), North(2));
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[1]);
        Assert.False(vm.HasNearest);

        vm.Passe(1194, 774);

        Assert.True(vm.HasSelected);
        Assert.Equal(2, vm.Nearest.Count);

        vm.Passe(412, 852);

        Assert.True(vm.HasSelected);
        Assert.False(vm.HasNearest);

        vm.KarteSchliessenCommand.Execute(null);

        Assert.Equal(2, vm.Nearest.Count);
    }

    [Fact]
    public async Task Turning_a_tablet_between_its_two_layouts_keeps_the_list_beside_the_card()
    {
        var vm = await Open(North(1), North(2));
        vm.Passe(1194, 774);
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[1]);

        vm.Passe(834, 1134);

        Assert.True(vm.HasSelected);
        Assert.Equal(2, vm.Nearest.Count);
    }

    [Fact]
    public async Task Without_a_card_the_open_list_stays_when_the_page_gets_smaller()
    {
        var vm = await Open(North(1), North(2));
        vm.Passe(1194, 774);
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);

        vm.Passe(412, 852);

        Assert.Equal(2, vm.Nearest.Count);
    }

    [Theory]
    [InlineData(915, 350, true, true)]
    [InlineData(1194, 774, true, false)]
    [InlineData(834, 1134, false, false)]
    [InlineData(412, 852, false, false)]
    public async Task Only_a_wide_page_has_its_panel_beside_the_map_and_a_phone_has_it_on_the_right(double width, double height, bool seite, bool rechts)
    {
        var vm = await Open(North(1));

        vm.Passe(width, height);

        Assert.Equal(seite, vm.IsSeite);
        Assert.Equal(rechts, vm.IsRechts);
    }

    [Fact]
    public async Task Held_upright_a_tablet_has_two_columns_only_with_a_list_to_put_in_one()
    {
        var vm = await Open(North(1), North(2));
        vm.Passe(834, 1134);
        vm.TapCommand.Execute(Marktplatz);
        Assert.False(vm.IsSpalten);

        vm.NaechsteHydrantenCommand.Execute(null);
        Assert.True(vm.IsSpalten);

        vm.Passe(1194, 774);
        Assert.False(vm.IsSpalten);
    }

    [Fact]
    public async Task Moving_or_deleting_the_vehicle_beside_an_open_card_closes_the_card()
    {
        var vm = await Open(North(1), North(2));
        vm.Passe(1194, 774);
        vm.TapCommand.Execute(Marktplatz);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[0]);

        vm.FahrzeugVerschiebenCommand.Execute(null);

        Assert.True(vm.IsPlacing);
        Assert.False(vm.HasSelected);
        Assert.False(vm.HasNearest);

        vm.VerschiebenAbbrechenCommand.Execute(null);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[0]);
        vm.FahrzeugLoeschenCommand.Execute(null);

        Assert.True(vm.IsConfirmingLoeschen);
        Assert.False(vm.HasSelected);
    }
}
