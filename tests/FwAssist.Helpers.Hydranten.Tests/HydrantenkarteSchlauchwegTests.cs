using FwAssist.AppLogic.Services;
using FwAssist.AppLogic.Services.Map;
using FwAssist.AppLogic.Services.Map.Routing;
using FwAssist.AppLogic.Tests;
using FwAssist.Core.Map;
using FwAssist.Testing;
using static FwAssist.Testing.RoadFixtures;

namespace FwAssist.Helpers.Hydranten.Tests;

// The Hydrantenkarte measures along the ways where the pack's road graph is on the phone (#60).
public sealed class HydrantenkarteSchlauchwegTests
{
    private static readonly RegionPackInfo Ffb = FakeRegionPackLibrary.Pack("ffb", "Landkreis Fürstenfeldbruck");

    // The vehicle on the Musterstraße, which runs east-west; the Gartenstraße runs parallel
    // 100 m north, and the Querweg joins them 250 m east.
    private static readonly GeoPoint Fahrzeug = At(0, 0);

    // 95 m north as the crow flies, but behind the houses: the hose goes round by the Querweg,
    // 600 m, and the last 5 m.
    private static readonly WaterPoint HinterDenHaeusern = Hydrant(At(0, 95));

    // 150 m east, 10 m off the Musterstraße: further as the crow flies, nearer by hose.
    private static readonly WaterPoint AnDerStrasse = Hydrant(At(150, -10));

    // In a field 400 m south, no way within reach.
    private static readonly WaterPoint ImFeld = Hydrant(At(0, -400));

    private readonly FakeRegionPackLibrary _library = new();
    private readonly InMemoryHelperSettings _settings = new();
    private int _opened;

    private static RoadNetwork Strassen() => new([
        Way(1, 1, 2, (-300, 0), (250, 0), name: "Musterstraße"),
        Way(2, 2, 3, (250, 0), (300, 0), name: "Musterstraße"),
        Way(3, 2, 4, (250, 0), (250, 100), name: "Querweg"),
        Way(4, 5, 4, (-300, 100), (250, 100), name: "Gartenstraße"),
    ]);

    private static WaterPoint Hydrant(GeoPoint at) =>
        new(at, WaterPointKind.Hydrant, string.Empty) { Details = [new WaterPointDetail(WaterPointDetail.TypeLabel, "Unterflur")] };

    private readonly FakeLocationSource _location = new();

    private async Task<HydrantenkarteViewModel> Open(bool roads = true, params WaterPoint[] more)
    {
        _library.Preinstall(new InstalledRegionPack(Ffb, Path.Join("regions", "ffb"), HasRoads: roads));
        _library.WaterPoints["ffb"] = [HinterDenHaeusern, AnDerStrasse, ImFeld, .. more];
        if (roads)
        {
            _library.Roads["ffb"] = Strassen();
        }

        var vm = new HydrantenkarteViewModel(_library, _settings, _location, new FakeCompass(), new FakeTimeProvider(), openSettings: () => _opened++);
        await vm.Loading;
        vm.TapCommand.Execute(Fahrzeug);
        return vm;
    }

    private static async Task<HydrantenkarteViewModel> Listed(HydrantenkarteViewModel vm)
    {
        vm.NaechsteHydrantenCommand.Execute(null);
        await vm.Routing;
        return vm;
    }

    [Fact]
    public async Task The_list_ranks_the_hydranten_by_schlauchweg_not_by_luftlinie()
    {
        var vm = await Listed(await Open());

        Assert.Equal([AnDerStrasse, HinterDenHaeusern, ImFeld], vm.Nearest.Select(r => r.Point));
        Assert.Equal([1, 2, 3], vm.Nearest.Select(r => r.Nummer));
        Assert.Equal([160, 605, null], vm.Nearest.Select(r => r.WegMetres));
        Assert.Equal([150, 95, 400], vm.Nearest.Select(r => r.Metres));
        Assert.Null(vm.WegHinweis);
    }

    [Fact]
    public async Task The_map_stays_where_it_is_when_measuring_only_reorders_the_list()
    {
        var vm = await Open();
        _library.RoadsReadGate = new TaskCompletionSource();
        vm.NaechsteHydrantenCommand.Execute(null);
        var shown = vm.Uebersicht;
        Assert.NotNull(shown);

        _library.RoadsReadGate.SetResult();
        await vm.Routing;

        // The same hydrants in another order: the user may have moved the map since.
        Assert.NotEqual(HinterDenHaeusern, vm.Nearest[0].Point);
        Assert.Same(shown, vm.Uebersicht);
    }

    [Fact]
    public async Task The_map_shows_the_list_again_when_measuring_brings_another_hydrant_into_it()
    {
        // Five nearer than this one as the crow flies, but one of them lies behind the houses.
        var weiterOben = Hydrant(At(200, -10));
        var vm = await Open(roads: true, weiterOben, Hydrant(At(100, -10)), Hydrant(At(-100, -10)), Hydrant(At(-150, -10)));
        _library.RoadsReadGate = new TaskCompletionSource();
        vm.NaechsteHydrantenCommand.Execute(null);
        var shown = vm.Uebersicht;
        Assert.DoesNotContain(weiterOben, vm.Nearest.Select(r => r.Point));

        _library.RoadsReadGate.SetResult();
        await vm.Routing;

        // Four of the five stay, one is new: the map moves to the five the list now names.
        Assert.Contains(weiterOben, vm.Nearest.Select(r => r.Point));
        Assert.DoesNotContain(HinterDenHaeusern, vm.Nearest.Select(r => r.Point));
        Assert.NotSame(shown, vm.Uebersicht);
        Assert.Equal([Fahrzeug, .. vm.Nearest.Select(r => r.Point.Position)], vm.Uebersicht);
    }

    [Fact]
    public async Task A_row_with_a_schlauchweg_counts_its_b_schlaeuche_along_it_and_names_the_luftlinie_too()
    {
        var vm = await Listed(await Open());

        Assert.Equal("160 m Schlauchweg · 8 B-Schläuche (Luftlinie 150 m)", vm.Nearest[0].Text);
        Assert.Equal("605 m Schlauchweg · 31 B-Schläuche (Luftlinie 95 m)", vm.Nearest[1].Text);
    }

    [Fact]
    public async Task A_hydrant_no_way_reaches_keeps_its_luftlinie_and_comes_after_those_measured()
    {
        var vm = await Listed(await Open());

        Assert.False(vm.Nearest[^1].HasWeg);
        Assert.Equal("400 m Luftlinie · mind. 20 B-Schläuche", vm.Nearest[^1].Text);
    }

    [Fact]
    public async Task The_luftlinie_shows_at_once_and_the_schlauchweg_replaces_it_when_measured()
    {
        var vm = await Open();
        _library.RoadsReadGate = new TaskCompletionSource();

        vm.NaechsteHydrantenCommand.Execute(null);
        Assert.Equal([HinterDenHaeusern, AnDerStrasse, ImFeld], vm.Nearest.Select(r => r.Point));
        Assert.All(vm.Nearest, r => Assert.False(r.HasWeg));

        _library.RoadsReadGate.SetResult();
        await vm.Routing;
        Assert.Equal(AnDerStrasse, vm.Nearest[0].Point);
    }

    [Fact]
    public async Task A_list_closed_before_its_schlauchwege_are_measured_stays_closed()
    {
        var vm = await Open();
        _library.RoadsReadGate = new TaskCompletionSource();
        vm.NaechsteHydrantenCommand.Execute(null);

        vm.ListeSchliessenCommand.Execute(null);
        _library.RoadsReadGate.SetResult();
        await vm.Routing;

        Assert.False(vm.HasNearest);
    }

    [Fact]
    public async Task A_list_measured_behind_an_open_card_comes_back_with_its_schlauchwege()
    {
        var vm = await Open();
        _library.RoadsReadGate = new TaskCompletionSource();
        vm.NaechsteHydrantenCommand.Execute(null);
        var list = vm.Routing;
        vm.WaehleCommand.Execute(vm.Nearest[0]);

        _library.RoadsReadGate.SetResult();
        await list;
        Assert.False(vm.HasNearest);

        vm.KarteSchliessenCommand.Execute(null);
        Assert.Equal([160, 605, null], vm.Nearest.Select(r => r.WegMetres));
    }

    [Fact]
    public async Task Without_the_road_graph_the_list_stays_luftlinie_and_says_where_to_load_it()
    {
        var vm = await Listed(await Open(roads: false));

        Assert.Equal([HinterDenHaeusern, AnDerStrasse, ImFeld], vm.Nearest.Select(r => r.Point));
        Assert.All(vm.Nearest, r => Assert.False(r.HasWeg));
        Assert.Equal(HydrantenkarteViewModel.OhneStrassennetzText, vm.WegHinweis);
        Assert.True(vm.ZeigtKartenpakete);
        Assert.Empty(_library.RoadReads);

        vm.KartenpaketeOeffnenCommand.Execute(null);
        Assert.Equal(1, _opened);
    }

    [Fact]
    public async Task A_road_graph_that_cannot_be_read_leaves_the_luftlinie_and_says_why()
    {
        var vm = await Open();
        _library.Roads.Clear();

        await Listed(vm);

        Assert.All(vm.Nearest, r => Assert.False(r.HasWeg));
        Assert.Equal(RegionPackLibrary.NoRoadsText("Landkreis Fürstenfeldbruck"), vm.WegHinweis);
        Assert.False(vm.ZeigtKartenpakete);
    }

    [Fact]
    public async Task The_ways_around_one_vehicle_are_read_once_and_on_foot()
    {
        var vm = await Listed(await Open());
        await Listed(vm);
        vm.WaehleCommand.Execute(vm.Nearest[1]);
        vm.KarteSchliessenCommand.Execute(null);
        vm.TapCommand.Execute(AnDerStrasse.Position);
        await vm.Routing;

        var (window, mode) = Assert.Single(_library.RoadReads);
        Assert.Equal(Fortbewegung.ZuFuss, mode);
        Assert.Equal(2 * HydrantenkarteViewModel.SchlauchwegMaxMetres, window.SpanMetres, precision: 0);
        Assert.True(window.Contains(Fahrzeug));
    }

    [Fact]
    public async Task A_chosen_hydrant_shows_its_schlauchweg_on_the_card_and_as_a_line_on_the_map()
    {
        var vm = await Listed(await Open());

        vm.WaehleCommand.Execute(vm.Nearest[1]);

        var strecke = Assert.IsType<HydrantRow>(vm.Strecke);
        Assert.Equal(605, strecke.WegMetres);
        Assert.Equal(Fahrzeug, vm.Schlauchweg[0]);
        Assert.Equal(HinterDenHaeusern.Position, vm.Schlauchweg[^1]);
        Assert.Contains(vm.Schlauchweg, p => GeoMath.Metres(p, At(250, 100)) < 0.1);
    }

    [Fact]
    public async Task A_hydrant_tapped_on_the_map_is_measured_too()
    {
        var vm = await Open();

        vm.TapCommand.Execute(AnDerStrasse.Position);
        Assert.Equal(150, vm.Strecke?.Metres);
        await vm.Routing;

        Assert.Equal(160, vm.Strecke?.WegMetres);
        Assert.NotEmpty(vm.Schlauchweg);
    }

    [Fact]
    public async Task Closing_the_card_takes_the_line_off_the_map()
    {
        var vm = await Listed(await Open());
        vm.WaehleCommand.Execute(vm.Nearest[0]);

        vm.KarteSchliessenCommand.Execute(null);

        Assert.Null(vm.Strecke);
        Assert.Empty(vm.Schlauchweg);
    }

    [Fact]
    public async Task Deleting_the_vehicle_takes_the_schlauchweg_with_it()
    {
        var vm = await Listed(await Open());
        vm.WaehleCommand.Execute(vm.Nearest[0]);

        vm.FahrzeugLoeschenCommand.Execute(null);
        vm.FahrzeugWirklichLoeschenCommand.Execute(null);

        Assert.Null(vm.Strecke);
        Assert.Empty(vm.Schlauchweg);
    }

    [Fact]
    public async Task The_card_works_the_hydrants_own_numbers_through()
    {
        var vm = await Listed(await Open());
        vm.WaehleCommand.Execute(vm.Nearest[0]);

        Assert.Equal(
            [
                "Schlauchweg: 160 m über Straßen und Wege, davon 10 m vom Weg zum Hydranten.",
                "B-Schläuche: 160 m ÷ 20 m = 8,0, aufgerundet 8.",
                "Luftlinie zum Vergleich: 150 m.",
            ],
            vm.Rechenweg);
    }

    private async Task<RichtungspfeilViewModel> PfeilVon(HydrantenkarteViewModel vm, GeoPoint phone)
    {
        await vm.PfeilStartenCommand.ExecuteAsync(null);
        var pfeil = Assert.IsType<RichtungspfeilViewModel>(vm.Pfeil);
        _location.Move(phone, DateTimeOffset.UnixEpoch);
        await pfeil.Suche;
        return pfeil;
    }

    [Fact]
    public async Task The_richtungspfeil_follows_the_way_on_foot_read_around_the_phone_and_the_hydrant()
    {
        var vm = await Listed(await Open());
        vm.WaehleCommand.Execute(vm.Nearest[1]);

        var pfeil = await PfeilVon(vm, At(-100, 0));

        Assert.NotNull(pfeil.Weg);
        Assert.Equal(705, pfeil.Metres ?? 0, precision: 0);
        var (window, mode) = _library.RoadReads[^1];
        Assert.Equal(Fortbewegung.ZuFuss, mode);
        Assert.True(window.Contains(At(-100 - 490, 0)) && window.Contains(At(0, 95 + 490)));
    }

    [Fact]
    public async Task Without_the_road_graph_the_richtungspfeil_says_it_points_in_luftlinie()
    {
        var vm = await Listed(await Open(roads: false));
        vm.WaehleCommand.Execute(vm.Nearest[0]);

        var pfeil = await PfeilVon(vm, At(-100, 0));

        Assert.Null(pfeil.Weg);
        Assert.Equal(HydrantenkarteViewModel.PfeilOhneStrassennetzText, pfeil.Hinweis);
    }

    [Fact]
    public async Task A_hydrant_too_far_to_walk_keeps_the_richtungspfeil_in_luftlinie()
    {
        var vm = await Listed(await Open());
        vm.WaehleCommand.Execute(vm.Nearest[0]);

        var pfeil = await PfeilVon(vm, At(-12_000, 0));

        Assert.Null(pfeil.Weg);
        Assert.Equal(HydrantenkarteViewModel.PfeilZuWeitText, pfeil.Hinweis);
        Assert.Single(_library.RoadReads);
    }
}
