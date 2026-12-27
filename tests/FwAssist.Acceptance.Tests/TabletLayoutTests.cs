using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FwAssist.Helpers.Hydranten;

namespace FwAssist.Acceptance.Tests;

// The Übersicht and the Hydrantenkarte use a tablet's screen. The sizes are an 11 inch iPad's,
// but only the window's size decides, so a browser window of that size gets the same.
public class TabletLayoutTests
{
    private const int Long = 1194;
    private const int Short = 834;

    // An iPhone Duo unfolded, 951 × 669, less the 84 dp iOS keeps on the right.
    private const int DuoWidth = 867;
    private const int DuoHeight = 669;

    private static PhoneRender Tablet(int width, int height)
    {
        var tablet = new PhoneRender();
        tablet.Window.Width = width;
        tablet.Window.Height = height;
        PhoneRender.Settle();
        return tablet;
    }

    private static Control Named(PhoneRender tablet, string name) =>
        tablet.Window.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);

    // Where a control lies in the window.
    private static Rect In(PhoneRender tablet, Control control)
    {
        var at = control.TranslatePoint(default, tablet.Window) ?? throw new InvalidOperationException($"{control.Name} is not in the window.");
        return new Rect(at, control.Bounds.Size);
    }

    private static List<Rect> Tiles(PhoneRender tablet) =>
        [.. tablet.Window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("tile")).Select(b => In(tablet, b))];

    private static int Columns(IEnumerable<Rect> tiles) => tiles.Select(t => Math.Round(t.X)).Distinct().Count();

    private static HydrantenkarteViewModel OpenNearest(PhoneRender tablet)
    {
        tablet.Shell.Open(HydrantenModule.HelperId);
        var vm = Assert.IsType<HydrantenkarteViewModel>(tablet.Shell.Current);
        PhoneRender.SettleUntil(() => vm.Hydranten.Count > 0);
        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        vm.NaechsteHydrantenCommand.Execute(null);
        PhoneRender.SettleUntil(() => vm.Nearest[0].HasWeg);
        return vm;
    }

    [AvaloniaTheory]
    [InlineData(Long, Short, 4, "uebersicht-tablet-quer.png")]
    [InlineData(Short, Long, 2, "uebersicht-tablet-hoch.png")]
    [InlineData(DuoWidth, DuoHeight, 4, "uebersicht-duo.png")]
    public void On_a_tablet_the_overview_shows_every_helper_without_scrolling(int width, int height, int columns, string picture)
    {
        var tablet = Tablet(width, height);

        var tiles = Tiles(tablet);
        var scroller = (ScrollViewer)Named(tablet, "Tiles");
        tablet.Capture(picture);

        Assert.Equal(tablet.Shell.Home.Groups.Sum(g => g.Tiles.Count), tiles.Count);
        Assert.Equal(columns, Columns(tiles));
        Assert.True(scroller.Extent.Height <= scroller.Viewport.Height + 0.5, $"{scroller.Extent.Height} dp of tiles in {scroller.Viewport.Height}");
        Assert.All(tiles, t => Assert.True(t.Height >= 48 && t.Right <= width, $"a tile lies at {t}"));
    }

    [AvaloniaTheory]
    [InlineData(412)]
    [InlineData(640)]
    public void Below_a_tablets_width_the_overview_keeps_one_column(int width)
    {
        Assert.Equal(1, Columns(Tiles(Tablet(width, 915))));
    }

    private static List<Button> Helferliste(PhoneRender tablet) =>
        [.. tablet.Window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("helfer") && b.IsEffectivelyVisible)];

    [AvaloniaFact]
    public void On_a_tablet_held_sideways_every_helper_is_one_tap_away_from_another()
    {
        var tablet = Tablet(Long, Short);
        Assert.Empty(Helferliste(tablet));

        tablet.Shell.Open("schaummittel");
        PhoneRender.Settle();
        var list = Helferliste(tablet);
        Assert.Equal(tablet.Shell.Home.Groups.Sum(g => g.Tiles.Count), list.Count);
        Assert.Equal("Schaummittel, geöffnet", AutomationProperties.GetName(Assert.Single(list, b => b.Classes.Contains("offen"))));
        Assert.All(list, b => Assert.True(b.Bounds.Height >= 48));

        list.Single(b => AutomationProperties.GetName(b) == "Sandsack").Command?.Execute(null);
        PhoneRender.Settle();

        Assert.Equal("Sandsack", tablet.Shell.Title);
        Assert.Equal("Sandsack, geöffnet", AutomationProperties.GetName(Assert.Single(Helferliste(tablet), b => b.Classes.Contains("offen"))));
    }

    [AvaloniaTheory]
    [InlineData(Long, Short, HydrantenModule.HelperId)]
    [InlineData(Short, Long, "sandsack")]
    [InlineData(412, 915, "sandsack")]
    public void Neither_the_map_nor_a_narrow_window_gives_width_to_the_list_of_helpers(int width, int height, string id)
    {
        var tablet = Tablet(width, height);

        tablet.Shell.Open(id);
        PhoneRender.Settle();

        Assert.Empty(Helferliste(tablet));
    }

    [AvaloniaFact]
    public void On_a_tablet_held_sideways_the_list_and_the_card_stand_beside_the_map()
    {
        var tablet = Tablet(Long, Short);
        var vm = OpenNearest(tablet);

        vm.WaehleCommand.Execute(vm.Nearest[1]);
        PhoneRender.Settle();
        tablet.Capture("hydrantenkarte-tablet-quer.png");

        var map = In(tablet, Named(tablet, "MapArea"));
        var list = In(tablet, Named(tablet, "NearestList"));
        var card = In(tablet, Named(tablet, "CardScroll"));
        var actions = In(tablet, Named(tablet, "Actions"));
        Assert.True(Named(tablet, "NearestList").IsEffectivelyVisible);
        Assert.True(Named(tablet, "HydrantCard").IsEffectivelyVisible);
        Assert.All([list, card, actions], r => Assert.True(r.Right <= map.X, $"{r} reaches into the map at {map}"));
        Assert.True(list.Bottom <= card.Y && card.Bottom <= actions.Y && actions.Bottom <= Short, $"{list}, {card}, {actions}");
        Assert.Equal(Short, map.Bottom, precision: 0);
        Assert.True(map.Width >= Long * 0.6, $"The map is {map.Width} wide.");
    }

    [AvaloniaFact]
    public void On_a_tablet_held_upright_the_list_stands_beside_the_card_under_the_map()
    {
        var tablet = Tablet(Short, Long);
        var vm = OpenNearest(tablet);

        vm.WaehleCommand.Execute(vm.Nearest[1]);
        PhoneRender.Settle();
        tablet.Capture("hydrantenkarte-tablet-hoch.png");

        var map = In(tablet, Named(tablet, "MapArea"));
        var list = In(tablet, Named(tablet, "PanelScroll"));
        var card = In(tablet, Named(tablet, "CardScroll"));
        var actions = In(tablet, Named(tablet, "Actions"));
        Assert.True(Named(tablet, "HydrantCard").IsEffectivelyVisible);
        Assert.True(list.Right <= card.X, $"{list}, {card}");
        Assert.True(card.Bottom <= actions.Y && actions.Bottom <= Long, $"{card}, {actions}");
        Assert.True(map.Bottom <= list.Y && map.Height >= Long / 2.0, $"The map lies at {map}.");
    }

    [AvaloniaFact]
    public void On_an_unfolded_phone_what_is_tapped_is_on_the_right()
    {
        var duo = Tablet(DuoWidth, DuoHeight);
        var vm = OpenNearest(duo);
        duo.Capture("hydrantenkarte-duo-liste.png");
        var map = In(duo, Named(duo, "MapArea"));

        Assert.True(In(duo, Named(duo, "NearestList")).X >= map.Right);
        Assert.True(In(duo, Named(duo, "Actions")).X >= map.Right);
        Assert.True(In(duo, Named(duo, "HomeButton")).X >= map.Right);

        vm.WaehleCommand.Execute(vm.Nearest[1]);
        PhoneRender.Settle();
        duo.Capture("hydrantenkarte-duo.png");

        Assert.True(In(duo, Named(duo, "HydrantCard")).X >= map.Right);
        Assert.True(In(duo, Named(duo, "Actions")).Bottom <= DuoHeight);
    }

    [AvaloniaTheory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    [InlineData(Long, Short)]
    [InlineData(Short, Long)]
    public void Elsewhere_the_way_back_stays_on_the_left(int width, int height)
    {
        var tablet = Tablet(width, height);

        tablet.Shell.Open("sandsack");
        PhoneRender.Settle();

        Assert.True(In(tablet, Named(tablet, "HomeButton")).X < 48);
    }

    // The chosen row is framed twice as thick, so it does not rest on colour alone.
    [AvaloniaFact]
    public void The_row_of_the_open_card_is_marked_in_the_list()
    {
        var tablet = Tablet(Long, Short);
        var vm = OpenNearest(tablet);

        vm.WaehleCommand.Execute(vm.Nearest[1]);
        PhoneRender.Settle();

        var rows = Named(tablet, "NearestRows").GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal([false, true, false], rows.Select(r => r.Classes.Contains("gewaehlt")));
    }

    [AvaloniaTheory]
    [InlineData(Long, Short)]
    [InlineData(Short, Long)]
    public void At_a_large_font_the_buttons_stay_on_the_tablets_screen(int width, int height)
    {
        var tablet = Tablet(width, height);
        tablet.Shell.TextSize.SystemScale = 1.5;
        var vm = OpenNearest(tablet);

        vm.WaehleCommand.Execute(vm.Nearest[1]);
        PhoneRender.Settle();
        tablet.Capture($"hydrantenkarte-tablet-{width}-gross.png");

        var card = In(tablet, Named(tablet, "CardScroll"));
        var actions = In(tablet, Named(tablet, "Actions"));
        var list = In(tablet, Named(tablet, "PanelScroll"));
        Assert.True(actions.Bottom <= height, $"The buttons end at {actions.Bottom} of {height}.");
        Assert.True(card.Bottom <= actions.Y, $"{card} covers {actions}");
        Assert.False(list.Intersects(card), $"{list} covers {card}");
    }
}
