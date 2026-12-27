using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using FwAssist.AppLogic.Services.Map;
using FwAssist.AppLogic.Services.Map.Tiles;
using FwAssist.AppLogic.ViewModels;
using FwAssist.Core.Map;
using FwAssist.Testing;
using FwAssist.Ui.Map;

namespace FwAssist.Acceptance.Tests;

public class MapCanvasControlTests
{
    private static readonly GeoPoint Fuerstenfeldbruck = new(48.1785, 11.2555);

    // The vector style's land and water, which a tile of one whole polygon shows.
    private static readonly Color Land = Color.FromRgb(0xF2, 0xEF, 0xE9);
    private static readonly Color Water = Color.FromRgb(0xAA, 0xD3, 0xDF);

    // A hydrant on the Trinkwassernetz, and a source independent of it.
    private static readonly Color Red = Color.FromRgb(0xC6, 0x28, 0x28);
    private static readonly Color Blue = Color.FromRgb(0x15, 0x65, 0xC0);

    // The Hydrantenschild over the water point whose card is open: a dark blue, never the signal red.
    private static readonly Color Schild = Color.FromRgb(0x0D, 0x47, 0xA1);

    // At zoom 16 the flag's body is 20 px high on an 8 px mast above the point at (200, 150), its top
    // at y = 122. The Hydrantenschild stands centred over x = 200 and clear above it, from about
    // y = 69 to 103, and its shaft runs from there down to the point (#105).
    private static readonly PixelRect MediumSign = new(185, 70, 30, 33);
    private static readonly PixelRect MediumShaft = new(198, 106, 5, 14);

    // A pixel inside a flag's coloured field at zoom 16, off its glyph: the body is 20 px high and
    // stands on an 8 px mast above the point at (200, 150).
    private static readonly PixelPoint MediumField = new(203, 125);

    [AvaloniaFact]
    public void The_tiles_of_the_pack_are_drawn_under_the_centre()
    {
        var (window, _, _) = Show(new SolidTiles());

        using var frame = window.CaptureRenderedFrame()!;

        Assert.Equal(Land, PixelAt(frame, 200, 150));
    }

    [AvaloniaFact]
    public void Without_a_pack_the_map_is_plain_land_colour()
    {
        var (window, _, _) = Show(null);

        using var frame = window.CaptureRenderedFrame()!;

        Assert.Equal(Color.FromRgb(0xE5, 0xE3, 0xDF), PixelAt(frame, 200, 150));
    }

    [AvaloniaFact]
    public void Switched_to_night_the_tiles_already_drawn_are_drawn_again_dark()
    {
        var (window, control, _) = Show(new SolidTiles());
        using (var day = window.CaptureRenderedFrame()!)
        {
            Assert.Equal(Land, PixelAt(day, 200, 150));
        }

        control.IsNight = true;
        Dispatcher.UIThread.RunJobs();

        using var night = window.CaptureRenderedFrame()!;
        Assert.Equal(Color.FromRgb(0x1C, 0x1E, 0x21), PixelAt(night, 200, 150));
    }

    [AvaloniaFact]
    public void At_night_a_map_without_a_pack_is_dark_too()
    {
        var (window, control, _) = Show(null);

        control.IsNight = true;
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;
        Assert.Equal(Color.FromRgb(0x14, 0x15, 0x18), PixelAt(frame, 200, 150));
    }

    [AvaloniaFact]
    public void Past_the_pack_s_finest_zoom_its_tiles_are_drawn_rather_than_missing()
    {
        var (window, _, viewport) = Show(new SolidTiles(maxZoom: 15));
        viewport.ChangeViewCommand.Execute(new MapViewChange(Fuerstenfeldbruck, 18));
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;

        Assert.Equal(Land, PixelAt(frame, 200, 150));
    }

    [AvaloniaFact]
    public void Dragging_moves_the_map_with_the_hand()
    {
        var (window, _, viewport) = Show(new SolidTiles());
        var before = viewport.Center;

        window.MouseDown(new Point(200, 150), MouseButton.Left);
        window.MouseMove(new Point(300, 200), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(300, 200), MouseButton.Left);

        // Dragged right and down: the map now shows what lay to the west and north.
        Assert.True(viewport.Center.Longitude < before.Longitude);
        Assert.True(viewport.Center.Latitude > before.Latitude);
        var (x0, y0) = WebMercator.ToWorldPixel(before, viewport.Zoom);
        var (x1, y1) = WebMercator.ToWorldPixel(viewport.Center, viewport.Zoom);
        Assert.Equal(-100, x1 - x0, precision: 3);
        Assert.Equal(-50, y1 - y0, precision: 3);
    }

    [AvaloniaFact]
    public void A_tap_is_sent_on_once_no_second_one_followed()
    {
        var (window, control, _) = Show(new SolidTiles());
        var (clock, taps) = CountTaps(control);

        Tap(window, new Point(240, 150));
        Assert.Empty(taps);
        clock.Advance(MapCanvasControl.DoubleTapWait);
        Dispatcher.UIThread.RunJobs();

        var tapped = Assert.Single(taps);
        Assert.Equal(control.ScreenToGeo(new Point(240, 150)), tapped);
    }

    [AvaloniaFact]
    public void Two_taps_zoom_a_level_in_around_the_spot_and_are_no_tap()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        var (clock, taps) = CountTaps(control);

        // The second tap lands a little beside the first, and it is the spot that stays put.
        var spot = new Point(304, 97);
        var under = control.ScreenToGeo(spot)!;

        Tap(window, new Point(300, 100));
        Tap(window, spot);
        clock.Advance(MapCanvasControl.DoubleTapWait);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(14, viewport.Zoom, precision: 9);
        Assert.Empty(taps);
        var after = control.ScreenToGeo(spot)!;
        Assert.Equal(under.Latitude, after.Latitude, precision: 4);
        Assert.Equal(under.Longitude, after.Longitude, precision: 4);
    }

    // As with the zoom keys: a pinch can stop a hair short of a level, and two taps still go there.
    [AvaloniaFact]
    public void Two_taps_reach_the_next_whole_level_from_right_beside_it()
    {
        var (window, _, viewport) = Show(new SolidTiles());
        viewport.ChangeViewCommand.Execute(new MapViewChange(viewport.Center, 13.9995));

        Tap(window, new Point(200, 100));
        Tap(window, new Point(200, 100));

        Assert.Equal(14, viewport.Zoom, precision: 6);
    }

    [AvaloniaFact]
    public void A_second_tap_held_and_dragged_zooms_with_one_finger()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        var (clock, taps) = CountTaps(control);
        var spot = new Point(200, 100);
        var under = control.ScreenToGeo(spot)!;
        var centre = viewport.Center;

        // Down by half a level's drag: closer by half a level, around the spot tapped.
        Tap(window, spot);
        window.MouseDown(spot, MouseButton.Left);
        window.MouseMove(new Point(200, 100 + (MapCanvasControl.DragPerZoomLevel / 2)), RawInputModifiers.LeftMouseButton);
        Assert.Equal(13.5, viewport.Zoom, precision: 9);
        var after = control.ScreenToGeo(spot)!;
        Assert.Equal(under.Latitude, after.Latitude, precision: 4);
        Assert.Equal(under.Longitude, after.Longitude, precision: 4);

        // And up past the start: further away. Letting go leaves the zoom and sends no tap.
        window.MouseMove(new Point(200, 100 - MapCanvasControl.DragPerZoomLevel), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(200, 100 - MapCanvasControl.DragPerZoomLevel), MouseButton.Left);
        clock.Advance(MapCanvasControl.DoubleTapWait);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(12, viewport.Zoom, precision: 9);
        Assert.Empty(taps);
        Assert.NotEqual(centre, viewport.Center);
    }

    [AvaloniaFact]
    public void A_tap_somewhere_else_is_a_tap_of_its_own()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        var (clock, taps) = CountTaps(control);

        Tap(window, new Point(60, 60));
        Tap(window, new Point(300, 200));
        Assert.Single(taps);
        clock.Advance(MapCanvasControl.DoubleTapWait);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, taps.Count);
        Assert.Equal(13, viewport.Zoom, precision: 9);
    }

    [AvaloniaFact]
    public void A_tap_after_the_wait_does_not_zoom()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        var (clock, taps) = CountTaps(control);

        Tap(window, new Point(200, 150));
        clock.Advance(MapCanvasControl.DoubleTapWait);
        Dispatcher.UIThread.RunJobs();
        Tap(window, new Point(200, 150));
        clock.Advance(MapCanvasControl.DoubleTapWait);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, taps.Count);
        Assert.Equal(13, viewport.Zoom, precision: 9);
    }

    [AvaloniaFact]
    public void A_new_overview_moves_the_map_so_that_every_place_shows_clear_of_the_buttons()
    {
        var (_, control, viewport) = Show(new SolidTiles());
        GeoPoint[] places =
        [
            new(Fuerstenfeldbruck.Latitude + 0.02, Fuerstenfeldbruck.Longitude + 0.03),
            new(Fuerstenfeldbruck.Latitude + 0.021, Fuerstenfeldbruck.Longitude + 0.034),
            new(Fuerstenfeldbruck.Latitude + 0.018, Fuerstenfeldbruck.Longitude + 0.031),
        ];

        control.Overview = places;
        Dispatcher.UIThread.RunJobs();

        // Closer than before, and each place inside the map with room for its flag, left of the round buttons.
        Assert.True(viewport.Zoom > 13);
        Assert.All(places, place =>
        {
            var at = MapDrawing.ToScreen(viewport.Center, viewport.Zoom, control.Bounds.Size, place, viewport.Rotation);
            Assert.InRange(at.X, 8 + 24, 400 - 64 - 56);
            Assert.InRange(at.Y, 8 + 52, 300 - 48 - 12);
        });

        // One zoom closer they would no longer fit.
        var closer = places.Select(p => MapDrawing.ToScreen(viewport.Center, viewport.Zoom + 1, control.Bounds.Size, p, 0)).ToList();
        Assert.True(closer.Max(p => p.X) - closer.Min(p => p.X) > 400 - 8 - 64 - 24 - 56 || closer.Max(p => p.Y) - closer.Min(p => p.Y) > 300 - 8 - 48 - 52 - 12);
    }

    [AvaloniaFact]
    public void Moving_without_a_button_held_does_not_pan()
    {
        var (window, _, viewport) = Show(new SolidTiles());
        var before = viewport.Center;

        window.MouseMove(new Point(300, 200));

        Assert.Equal(before, viewport.Center);
    }

    [AvaloniaFact]
    public void The_wheel_zooms_and_keeps_the_spot_under_the_pointer_in_place()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        var pointer = new Point(300, 100);
        var before = GeoUnder(control, viewport, pointer);

        window.MouseWheel(pointer, new Vector(0, 1));

        Assert.Equal(14, viewport.Zoom, precision: 6);
        var after = GeoUnder(control, viewport, pointer);
        Assert.Equal(before.Latitude, after.Latitude, precision: 5);
        Assert.Equal(before.Longitude, after.Longitude, precision: 5);
    }

    [AvaloniaFact]
    public void A_map_inside_a_scrolling_page_zooms_on_the_wheel_only_with_ctrl()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        control.WheelZoomNeedsControl = true;

        window.MouseWheel(new Point(200, 150), new Vector(0, 1));
        Assert.Equal(13, viewport.Zoom, precision: 6);

        window.MouseWheel(new Point(200, 150), new Vector(0, 1), RawInputModifiers.Control);
        Assert.Equal(14, viewport.Zoom, precision: 6);
    }

    [AvaloniaFact]
    public void The_keyboard_zooms_and_pans()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        control.Focus();
        var before = viewport.Center;

        window.KeyPressQwerty(PhysicalKey.NumPadAdd, RawInputModifiers.None);
        Assert.Equal(14, viewport.Zoom, precision: 6);

        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Assert.True(viewport.Center.Longitude > before.Longitude);
    }

    // A pinch can stop a hair short of a level; the key still goes there instead of doing nothing.
    [AvaloniaTheory]
    [InlineData(13.9995, PhysicalKey.NumPadAdd)]
    [InlineData(14.0005, PhysicalKey.NumPadSubtract)]
    public void A_zoom_key_reaches_the_next_whole_level_from_right_beside_it(double zoom, PhysicalKey key)
    {
        var (window, control, viewport) = Show(new SolidTiles());
        viewport.ChangeViewCommand.Execute(new MapViewChange(viewport.Center, zoom));
        control.Focus();

        window.KeyPressQwerty(key, RawInputModifiers.None);

        Assert.Equal(14, viewport.Zoom, precision: 6);
    }

    // The map's upright box is larger than a turned screen; the tiles in its corners would push
    // the visible ones out of the cache.
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(45)]
    [InlineData(100)]
    public void A_map_between_two_levels_asks_for_exactly_the_tiles_on_screen(double rotation)
    {
        const double zoom = 15.55;
        const int level = 16;
        var tiles = new RecordingTiles();
        var (window, control, viewport) = Show(tiles);
        tiles.Asked.Clear();

        viewport.ChangeViewCommand.Execute(new MapViewChange(Fuerstenfeldbruck, zoom, rotation));
        using var frame = window.CaptureRenderedFrame()!;

        var onScreen = new HashSet<(int X, int Y)>();
        for (var x = 0.0; x <= control.Bounds.Width; x++)
        {
            for (var y = 0.0; y <= control.Bounds.Height; y++)
            {
                var at = MapDrawing.ToGeo(viewport.Center, zoom, control.Bounds.Size, new Point(x, y), rotation);
                var (worldX, worldY) = WebMercator.ToWorldPixel(at, level);
                onScreen.Add(WebMercator.ToTileIndex(worldX, worldY));
            }
        }

        Assert.Equal(onScreen.Order(), tiles.Asked.Where(t => t.Zoom == level).Select(t => (t.X, t.Y)).Distinct().Order());
    }

    [AvaloniaTheory]
    [InlineData(1.0, 0)]
    [InlineData(2.0, 1)]
    [InlineData(4.0, 2)]
    [InlineData(0.5, -1)]
    [InlineData(1.3, 0.3785)]
    [InlineData(0.0, -6.6439)]
    [InlineData(double.NaN, 0)]
    public void A_pinch_to_twice_the_size_is_one_zoom_level_and_anything_between_a_part_of_one(double scale, double delta) =>
        Assert.Equal(delta, MapCanvasControl.PinchScaleToZoomDelta(scale), precision: 4);

    // Avalonia reports a pinch's origin in the control's own pixels, halfway between the fingers (#68).
    [AvaloniaTheory]
    [InlineData(2.0, 14)]
    [InlineData(0.5, 12)]
    [InlineData(1.5, 13.585)]
    [InlineData(0.8, 12.678)]
    public void A_pinch_zooms_without_steps_and_keeps_the_spot_between_the_fingers_in_place(double scale, double zoom)
    {
        var (_, control, viewport) = Show(new SolidTiles());
        var fingers = new Point(300, 100);
        var before = GeoUnder(control, viewport, fingers);

        control.RaiseEvent(new PinchEventArgs(scale, fingers, 0, 0));
        control.RaiseEvent(new PinchEndedEventArgs());

        // The map stays where the fingers let go; it does not snap to a whole level.
        Assert.Equal(zoom, viewport.Zoom, precision: 3);
        var after = GeoUnder(control, viewport, fingers);
        Assert.Equal(before.Latitude, after.Latitude, precision: 5);
        Assert.Equal(before.Longitude, after.Longitude, precision: 5);
    }

    [AvaloniaFact]
    public void A_pinch_follows_the_fingers_from_where_it_began_not_from_the_last_step()
    {
        var (_, control, viewport) = Show(new SolidTiles());
        var fingers = new Point(200, 150);

        control.RaiseEvent(new PinchEventArgs(1.2, fingers, 0, 0));
        control.RaiseEvent(new PinchEventArgs(1.5, fingers, 0, 0));
        control.RaiseEvent(new PinchEventArgs(1.0, fingers, 0, 0));

        Assert.Equal(13, viewport.Zoom, precision: 6);
    }

    [AvaloniaFact]
    public void A_pinch_past_the_closest_zoom_stops_there_with_the_spot_still_under_the_fingers()
    {
        var (_, control, viewport) = Show(new SolidTiles());
        viewport.ChangeViewCommand.Execute(new MapViewChange(viewport.Center, MapViewport.MaxZoom - 0.5));
        var fingers = new Point(300, 100);
        var before = GeoUnder(control, viewport, fingers);

        control.RaiseEvent(new PinchEventArgs(4.0, fingers, 0, 0));

        Assert.Equal(MapViewport.MaxZoom, viewport.Zoom, precision: 6);
        var after = GeoUnder(control, viewport, fingers);
        Assert.Equal(before.Latitude, after.Latitude, precision: 6);
        Assert.Equal(before.Longitude, after.Longitude, precision: 6);
    }

    // Between two levels the nearer level's tiles are drawn larger or smaller, edge to edge.
    [AvaloniaTheory]
    [InlineData(12.6)]
    [InlineData(13.45)]
    public void Between_two_levels_the_tiles_still_cover_the_whole_map(double zoom)
    {
        var (window, control, viewport) = Show(new SolidTiles("earth"));
        viewport.ChangeViewCommand.Execute(new MapViewChange(viewport.Center, zoom));
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;

        foreach (var (x, y) in new[] { (2, 2), (200, 150), ((int)control.Bounds.Width - 3, (int)control.Bounds.Height - 3) })
        {
            Assert.Equal(Land, PixelAt(frame, x, y));
        }
    }

    // Each pack's tiles are cut to its area, so the packs are simply drawn in order, the later on top.
    [AvaloniaFact]
    public void Several_packs_are_drawn_one_over_the_other_in_their_order()
    {
        var (waterOnTop, _, _) = Show(new CombinedMapTileSource([new SolidTiles("earth"), new SolidTiles("water")]));
        var (landOnTop, _, _) = Show(new CombinedMapTileSource([new SolidTiles("water"), new SolidTiles("earth")]));

        using var water = waterOnTop.CaptureRenderedFrame()!;
        using var land = landOnTop.CaptureRenderedFrame()!;

        Assert.Equal(Water, PixelAt(water, 200, 150));
        Assert.Equal(Land, PixelAt(land, 200, 150));
    }

    // A vehicle far from any hydrant: the map shows it with the five offered from far out, and
    // each still has to be found by its number.
    [AvaloniaTheory]
    [InlineData(10)]
    [InlineData(14)]
    [InlineData(15)]
    public void A_numbered_water_point_is_a_flag_with_its_number_however_far_out(int zoom)
    {
        var numbered = Hydrant();
        var (x, y) = WebMercator.ToWorldPixel(Fuerstenfeldbruck, zoom);
        var other = new WaterPoint(WebMercator.ToGeo(x - 100, y, zoom), WaterPointKind.Hydrant, "UH 80") { NominalDiameter = 80 };
        var (window, control, _) = ShowWaterPoints(zoom, numbered, other);
        using (var plain = window.CaptureRenderedFrame()!)
        {
            Assert.False(Has(plain, new PixelRect(220, 124, 30, 16), Colors.White));
        }

        control.WaterPointNumbers = new Dictionary<WaterPoint, int>(ReferenceEqualityComparer.Instance) { [numbered] = 1 };
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;
        AssertNear(Red, PixelAt(frame, MediumField.X, MediumField.Y));
        Assert.True(Has(frame, new PixelRect(220, 124, 30, 16), Colors.White));

        // The one without a number, 100 px to the west, gets no flag by it.
        Assert.False(Has(frame, new PixelRect(120, 124, 30, 16), Colors.White));
    }

    [AvaloniaFact]
    public void From_zoom_16_a_water_point_is_a_flag_whose_mast_foot_stands_on_it()
    {
        var (window, _, _) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, Hydrant());

        using var frame = window.CaptureRenderedFrame()!;

        // The mast narrows to the point; left of it and below it is the map.
        AssertNear(Red, PixelAt(frame, 200, 147));
        Assert.Equal(Land, PixelAt(frame, 194, 147));
        Assert.Equal(Land, PixelAt(frame, 200, 158));

        // The body is above and right of the point: the coloured field, then white.
        AssertNear(Red, PixelAt(frame, MediumField.X, MediumField.Y));
        Assert.True(Has(frame, new PixelRect(220, 124, 30, 16), Colors.White));
    }

    [AvaloniaTheory]
    [InlineData(WaterPointKind.Hydrant, 0xC62828)]
    [InlineData(WaterPointKind.Saugstelle, 0x1565C0)]
    [InlineData(WaterPointKind.Loeschwasserbehaelter, 0x1565C0)]
    [InlineData(WaterPointKind.Loeschteich, 0x1565C0)]
    public void The_source_colours_the_flag_s_field_red_on_the_mains_and_blue_independent_of_it(WaterPointKind kind, uint rgb)
    {
        var (window, _, _) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, Hydrant() with { Kind = kind, Label = "Amper" });

        using var frame = window.CaptureRenderedFrame()!;

        AssertNear(Color.FromUInt32(0xFF000000 | rgb), PixelAt(frame, MediumField.X, MediumField.Y));
    }

    [AvaloniaFact]
    public void An_independent_source_lies_over_a_hydrant_on_the_same_spot()
    {
        var (window, _, _) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, Hydrant() with { Kind = WaterPointKind.Loeschwasserbehaelter }, Hydrant());

        using var frame = window.CaptureRenderedFrame()!;

        AssertNear(Blue, PixelAt(frame, MediumField.X, MediumField.Y));
    }

    [AvaloniaFact]
    public void At_zoom_15_a_water_point_is_a_dot_in_its_source_s_colour()
    {
        var (window, _, _) = ShowWaterPoints(WaterPointLayer.MinZoom, Hydrant());

        using var frame = window.CaptureRenderedFrame()!;

        AssertNear(Red, PixelAt(frame, 200, 150));
        AssertNear(Red, PixelAt(frame, 203, 150));
        AssertNear(Colors.White, PixelAt(frame, 205, 150));

        // No flag.
        Assert.Equal(Land, PixelAt(frame, 215, 125));
    }

    [AvaloniaFact]
    public void The_full_flag_s_two_lines_stay_inside_its_frame()
    {
        var (window, _, _) = ShowWaterPoints(WaterPointLayer.FullMinZoom, Hydrant() with { Lage = "Fahrbahn", Outlets = "A, 2×B", IsPrivate = true });

        using var frame = window.CaptureRenderedFrame()!;

        // Body rows: the mast's 10 px above the point, then 32 px of body.
        var (top, bottom) = (150 - 10 - 32, 150 - 10);
        var frameRight = Enumerable.Range(200, 200).Last(x => IsNear(Red, PixelAt(frame, x, (top + bottom) / 2)));
        Assert.True(HasText(frame, new PixelRect(230, top, frameRight - 230, (bottom - top) / 2)));
        Assert.True(HasText(frame, new PixelRect(230, (top + bottom) / 2, frameRight - 230, (bottom - top) / 2)));
        Assert.False(HasText(frame, new PixelRect(frameRight + 1, top - 4, 399 - frameRight, bottom - top + 8)));
    }

    // #261: with a card open the other hydrants keep their glyph and lose their DN.
    [AvaloniaFact]
    public void With_a_card_open_another_flag_shows_its_glyph_but_no_dn()
    {
        var other = Hydrant();
        var open = Hydrant() with { Position = new GeoPoint(Fuerstenfeldbruck.Latitude - 0.01, Fuerstenfeldbruck.Longitude) };
        var (window, control, _) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, other, open);
        var textArea = new PixelRect(225, 122, 40, 20);
        using (var labelled = window.CaptureRenderedFrame()!)
        {
            Assert.True(HasText(labelled, textArea));
        }

        control.SelectedWaterPoint = open;
        Dispatcher.UIThread.RunJobs();

        using var bare = window.CaptureRenderedFrame()!;
        AssertNear(Red, PixelAt(bare, MediumField.X, MediumField.Y));
        Assert.False(HasText(bare, textArea));
    }

    [Fact]
    public void The_schlauchweg_stops_short_of_its_end_by_the_clearance()
    {
        Point[] line = [new(0, 0), new(100, 0), new(100, 10)];

        Assert.Equal([new Point(0, 0), new Point(86, 0)], MapRouteLine.TrimEnd(line, 24));
        Assert.Equal(line, MapRouteLine.TrimEnd(line, 0));
        Assert.Empty(MapRouteLine.TrimEnd(line, 200));

        // The same way back in steps, around the bend and no further than the start.
        IReadOnlyList<Point> bent = [new Point(0, 0), new Point(10, 0), new Point(10, 10), new Point(10, 15)];
        Assert.Equal([new Point(10, 7), new Point(9, 0), new Point(1, 0)], MapRouteLine.BackFromEnd(bent, 8, 9));
        Assert.Equal([new Point(10, 7)], MapRouteLine.BackFromEnd(bent, 8, 1));
        Assert.Empty(MapRouteLine.BackFromEnd([], 8, 9));
    }

    // #261: a way that runs past the hydrant and turns back to it is under the sign on either side.
    [AvaloniaFact]
    public void The_schlauchweg_passes_behind_the_open_hydrant_s_schild()
    {
        var hydrant = Hydrant();
        var violet = Color.FromRgb(0x6A, 0x1B, 0x9A);
        var (window, control, _) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, hydrant);
        control.SelectedWaterPoint = hydrant;
        var line = new MapRouteLine
        {
            Points = [new GeoPoint(Fuerstenfeldbruck.Latitude + 0.01, Fuerstenfeldbruck.Longitude), new GeoPoint(Fuerstenfeldbruck.Latitude - 0.002, Fuerstenfeldbruck.Longitude), hydrant.Position],
            Center = Fuerstenfeldbruck,
            Zoom = WaterPointLayer.MediumMinZoom,
            EndClearance = WaterPointLayer.HitRadiusPixels,
        };
        window.Content = null;
        window.Content = new Panel { Children = { control, line } };
        Dispatcher.UIThread.RunJobs();
        using (var over = window.CaptureRenderedFrame()!)
        {
            Assert.True(Has(over, MediumSign, violet));
        }

        line.Target = hydrant;
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;
        Assert.False(Has(frame, MediumSign, violet));
        Assert.True(Has(frame, MediumSign, Schild));
        Assert.True(Has(frame, new PixelRect(195, 10, 10, 50), violet));
    }

    [AvaloniaFact]
    public void Out_of_service_the_flag_loses_its_colour_and_is_struck_through_red()
    {
        var (window, _, _) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, Hydrant() with { IsOutOfService = true });

        using var frame = window.CaptureRenderedFrame()!;

        AssertNear(Color.FromRgb(0x8A, 0x91, 0x99), PixelAt(frame, MediumField.X, MediumField.Y));
        Assert.True(Has(frame, new PixelRect(220, 122, 40, 20), Color.FromRgb(0xD3, 0x2F, 0x2F)));
    }

    [AvaloniaFact]
    public void The_water_point_whose_card_is_open_is_framed_dark()
    {
        var hydrant = Hydrant();
        var (window, control, _) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, hydrant);

        // With its card open the flag carries no text (#261): the frame runs along the field, x 200 to 220.
        var frameTop = new PixelRect(204, 119, 12, 6);
        using (var before = window.CaptureRenderedFrame()!)
        {
            Assert.False(Has(before, frameTop, Color.FromRgb(0x21, 0x21, 0x21)));
        }

        control.SelectedWaterPoint = hydrant;
        Dispatcher.UIThread.RunJobs();

        using var after = window.CaptureRenderedFrame()!;
        Assert.True(Has(after, frameTop, Color.FromRgb(0x21, 0x21, 0x21)));
    }

    [AvaloniaFact]
    public void A_blue_hydrantenschild_stands_over_the_open_card_s_flag_on_a_shaft_down_to_it()
    {
        var hydrant = Hydrant();
        var (window, control, _) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, hydrant);
        using (var before = window.CaptureRenderedFrame()!)
        {
            Assert.False(Has(before, MediumSign, Schild));
            Assert.False(Has(before, MediumShaft, Schild));
        }

        control.SelectedWaterPoint = hydrant;
        Dispatcher.UIThread.RunJobs();

        using var after = window.CaptureRenderedFrame()!;
        Assert.True(Has(after, MediumSign, Schild));
        Assert.True(Has(after, MediumSign, Colors.White));
        Assert.True(Has(after, MediumShaft, Schild));
    }

    // The vehicle stood north of the hydrant, and the sign hid nearly all of the way to it.
    [AvaloniaTheory]
    [InlineData(0.001, 0, true)]
    [InlineData(-0.001, 0, false)]
    [InlineData(0, 0.002, false)]
    [InlineData(0.001, 180, false)]
    [InlineData(-0.001, 180, true)]
    public void The_hydrantenschild_stands_on_the_side_the_way_leaves_free(double north, double rotation, bool below)
    {
        var hydrant = Hydrant();
        var (window, control, viewport) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, hydrant);
        control.SelectedWaterPoint = hydrant;
        var east = north is > 0 or < 0 ? 0 : 0.002;
        control.Route = [new GeoPoint(Fuerstenfeldbruck.Latitude + north, Fuerstenfeldbruck.Longitude + east), hydrant.Position];
        Dispatcher.UIThread.RunJobs();
        viewport.ChangeViewCommand.Execute(new MapViewChange(Fuerstenfeldbruck, WaterPointLayer.MediumMinZoom, rotation));
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;

        Assert.Equal(!below, Has(frame, MediumSign, Schild));
        Assert.Equal(below, Has(frame, new PixelRect(185, 178, 30, 33), Schild));
        Assert.Equal(below, Has(frame, new PixelRect(198, 160, 5, 14), Schild));
    }

    [AvaloniaTheory]
    [InlineData(0.0006, 0.0002, 0)]
    [InlineData(-0.0006, 0.0002, 0)]
    [InlineData(0.0002, -0.0008, 0)]
    [InlineData(0.008, 0.004, 0)]
    [InlineData(0.0006, 0.0002, 60)]
    public void A_new_route_moves_the_map_so_that_all_of_it_shows_as_large_as_it_fits(double north, double east, double rotation)
    {
        var hydrant = Hydrant();
        var (_, control, viewport) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, hydrant);
        viewport.ChangeViewCommand.Execute(new MapViewChange(new GeoPoint(48.3, 11.4), 12, rotation));
        control.SelectedWaterPoint = hydrant;
        var start = new GeoPoint(Fuerstenfeldbruck.Latitude + north, Fuerstenfeldbruck.Longitude + east);

        control.Route = [start, hydrant.Position];
        Dispatcher.UIThread.RunJobs();

        Point At(GeoPoint p, double zoom) => MapDrawing.ToScreen(viewport.Center, zoom, control.Bounds.Size, p, viewport.Rotation);
        var shown = new Rect(control.Bounds.Size).Deflate(new Thickness(8, 8, 64, 48));
        var (from, to) = (At(start, viewport.Zoom), At(hydrant.Position, viewport.Zoom));
        Assert.True(shown.Contains(from - new Vector(0, 48)), $"The pin at {from} is cut off.");
        Assert.True(shown.Contains(from));
        Assert.True(shown.Contains(to));
        Assert.Equal(rotation, viewport.Rotation, precision: 6);

        // One level closer the two ends lie twice as far apart: that no longer fits, or is close enough.
        var closer = (to - from) * 2;
        Assert.True(Math.Abs(viewport.Zoom - 19) < 0.001 || Math.Abs(closer.X) + 48 > shown.Width || Math.Abs(closer.Y) + 64 + 50 > shown.Height, $"Zoom {viewport.Zoom} leaves room.");
    }

    // The sources' button is as high as a finger, higher than the licence line beside it.
    [AvaloniaFact]
    public void A_route_s_bend_stays_clear_of_the_button_in_the_lower_corner()
    {
        var hydrant = Hydrant();
        var (_, control, viewport) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, hydrant);
        control.SelectedWaterPoint = hydrant;
        for (var south = 0.0004; south < 0.0009; south += 0.00002)
        {
            var bend = new GeoPoint(Fuerstenfeldbruck.Latitude - south, Fuerstenfeldbruck.Longitude - 0.0004);

            control.Route = [new GeoPoint(Fuerstenfeldbruck.Latitude, Fuerstenfeldbruck.Longitude - 0.0004), bend, hydrant.Position];
            Dispatcher.UIThread.RunJobs();

            var at = MapDrawing.ToScreen(viewport.Center, viewport.Zoom, control.Bounds.Size, bend, viewport.Rotation);
            Assert.True(at.Y <= control.Bounds.Height - 48, $"The bend at {at} is under the button.");
        }
    }

    [AvaloniaFact]
    public void The_view_stays_the_user_s_after_a_route_was_shown_and_when_the_map_opens_with_one()
    {
        var hydrant = Hydrant();
        IReadOnlyList<GeoPoint> route = [new GeoPoint(Fuerstenfeldbruck.Latitude + 0.0006, Fuerstenfeldbruck.Longitude), hydrant.Position];
        var (window, control, viewport) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, hydrant);
        control.SelectedWaterPoint = hydrant;
        control.Route = route;
        Dispatcher.UIThread.RunJobs();
        var elsewhere = new MapViewChange(new GeoPoint(48.3, 11.4), 14);
        viewport.ChangeViewCommand.Execute(elsewhere);

        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        window.Content = control;
        Dispatcher.UIThread.RunJobs();
        control.Route = [];
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(elsewhere.Center, viewport.Center);
        Assert.Equal(14, viewport.Zoom, precision: 6);
    }

    [AvaloniaFact]
    public void The_hydrantenschild_stays_over_its_water_point_on_a_turned_map()
    {
        var hydrant = Hydrant();
        var (window, control, viewport) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, hydrant);
        control.SelectedWaterPoint = hydrant;
        viewport.ChangeViewCommand.Execute(new MapViewChange(Fuerstenfeldbruck, WaterPointLayer.MediumMinZoom, 90));
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;

        Assert.True(Has(frame, MediumSign, Schild));
        Assert.True(Has(frame, MediumShaft, Schild));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Over_water_the_hydrantenschild_keeps_its_white_face_and_blue_frame_by_day_and_night(bool night)
    {
        var hydrant = Hydrant();
        var (window, control, _) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, "water", hydrant);
        control.IsNight = night;
        control.SelectedWaterPoint = hydrant;
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;

        Assert.True(Has(frame, MediumSign, Schild));
        Assert.True(Has(frame, MediumSign, Colors.White));
    }

    [AvaloniaFact]
    public void Further_out_than_zoom_15_the_open_card_s_water_point_is_still_drawn_with_its_hydrantenschild()
    {
        var chosen = Hydrant();
        var other = new WaterPoint(new GeoPoint(Fuerstenfeldbruck.Latitude, Fuerstenfeldbruck.Longitude + 0.002), WaterPointKind.Hydrant, "UH 80") { NominalDiameter = 80 };
        var (window, control, _) = ShowWaterPoints(WaterPointLayer.MinZoom - 1, chosen, other);
        control.SelectedWaterPoint = chosen;
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;

        AssertNear(Red, PixelAt(frame, 200, 150));

        // The dot's chosen outline reaches about 10 px; the sign stands clear above it.
        Assert.True(Has(frame, new PixelRect(185, 92, 30, 30), Schild));
        var (x, _) = WebMercator.ToWorldPixel(other.Position, WaterPointLayer.MinZoom - 1);
        var (centreX, _) = WebMercator.ToWorldPixel(Fuerstenfeldbruck, WaterPointLayer.MinZoom - 1);
        Assert.Equal(Land, PixelAt(frame, 200 + (int)Math.Round(x - centreX), 150));
    }

    [AvaloniaFact]
    public void On_the_night_map_the_open_card_s_flag_keeps_its_colour_and_is_framed_light()
    {
        var hydrant = Hydrant();
        var (window, control, _) = ShowWaterPoints(WaterPointLayer.MediumMinZoom, hydrant);
        control.IsNight = true;
        control.SelectedWaterPoint = hydrant;
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;

        Assert.True(Has(frame, new PixelRect(204, 119, 12, 6), Color.FromRgb(0xE4, 0xE4, 0xE4)));
        AssertNear(Red, PixelAt(frame, MediumField.X, MediumField.Y));
    }

    [AvaloniaFact]
    public void A_place_name_gives_way_to_a_hydrant_s_label()
    {
        // The name is centred on the screen; left of the middle is its first half, clear of the hydrant's dot and label.
        var (window, control, viewport) = Show(new PlaceNameTiles(Fuerstenfeldbruck, "Musterstadt", zoom: WaterPointLayer.MediumMinZoom));
        viewport.ChangeViewCommand.Execute(new MapViewChange(Fuerstenfeldbruck, WaterPointLayer.MediumMinZoom));
        var farAway = WebMercator.ToGeo(WebMercator.ToWorldPixel(Fuerstenfeldbruck, WaterPointLayer.MediumMinZoom).X, WebMercator.ToWorldPixel(Fuerstenfeldbruck, WaterPointLayer.MediumMinZoom).Y + 100, WaterPointLayer.MediumMinZoom);
        control.WaterPoints = [new WaterPoint(farAway, WaterPointKind.Hydrant, "UH 100")];
        Dispatcher.UIThread.RunJobs();
        using (var named = window.CaptureRenderedFrame()!)
        {
            Assert.True(HasInk(named, 160, 140, 185, 160));
        }

        control.WaterPoints = [new WaterPoint(Fuerstenfeldbruck, WaterPointKind.Hydrant, "UH 100")];
        Dispatcher.UIThread.RunJobs();

        using var covered = window.CaptureRenderedFrame()!;
        Assert.False(HasInk(covered, 160, 140, 185, 160));
    }

    [AvaloniaFact]
    public void Further_out_than_zoom_15_no_water_point_is_drawn()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        control.WaterPoints = [new WaterPoint(Fuerstenfeldbruck, WaterPointKind.Hydrant, "UH 100")];
        viewport.ChangeViewCommand.Execute(new MapViewChange(Fuerstenfeldbruck, WaterPointLayer.MinZoom - 1));
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;

        Assert.Equal(Land, PixelAt(frame, 200, 150));
    }

    [AvaloniaFact]
    public void Shift_and_the_wheel_turn_the_map_a_step_and_leave_the_zoom_alone()
    {
        var (window, _, viewport) = Show(new SolidTiles());

        window.MouseWheel(new Point(200, 150), new Vector(0, 1), RawInputModifiers.Shift);
        Assert.Equal(15, viewport.Rotation, precision: 9);

        window.MouseWheel(new Point(200, 150), new Vector(0, -1), RawInputModifiers.Shift);
        window.MouseWheel(new Point(200, 150), new Vector(0, -1), RawInputModifiers.Shift);
        Assert.Equal(345, viewport.Rotation, precision: 9);
        Assert.Equal(13, viewport.Zoom, precision: 6);
    }

    [AvaloniaFact]
    public void A_touchpad_s_small_shift_scrolls_turn_the_map_by_as_much_as_was_scrolled()
    {
        var (window, _, viewport) = Show(new SolidTiles());

        // A two-finger swipe arrives as many fractions of a wheel notch, not as notches.
        for (var i = 0; i < 5; i++)
        {
            window.MouseWheel(new Point(200, 150), new Vector(0, 0.2), RawInputModifiers.Shift);
        }

        Assert.Equal(15, viewport.Rotation, precision: 6);
        Assert.Equal(13, viewport.Zoom, precision: 6);
    }

    [AvaloniaFact]
    public void A_shift_scroll_the_system_sends_sideways_turns_the_map_too()
    {
        var (window, _, viewport) = Show(new SolidTiles());

        window.MouseWheel(new Point(200, 150), new Vector(1, 0), RawInputModifiers.Shift);

        Assert.Equal(15, viewport.Rotation, precision: 6);
    }

    [AvaloniaFact]
    public void Shift_and_the_arrows_turn_the_map_and_plain_arrows_still_pan()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        control.Focus();
        var before = viewport.Center;

        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        Assert.Equal(15, viewport.Rotation, precision: 9);
        Assert.Equal(before, viewport.Center);

        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.Shift);
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.Shift);
        Assert.Equal(345, viewport.Rotation, precision: 9);

        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Assert.NotEqual(before, viewport.Center);
        Assert.Equal(345, viewport.Rotation, precision: 9);
    }

    [AvaloniaFact]
    public void On_a_turned_map_a_point_east_of_the_centre_is_drawn_below_it_at_a_quarter_turn()
    {
        var east = WebMercator.ToGeo(WebMercator.ToWorldPixel(Fuerstenfeldbruck, 13).X + 100, WebMercator.ToWorldPixel(Fuerstenfeldbruck, 13).Y, 13);
        var size = new Size(400, 300);

        var at = MapDrawing.ToScreen(Fuerstenfeldbruck, 13, size, east, rotation: 90);

        Assert.Equal(200, at.X, precision: 6);
        Assert.Equal(250, at.Y, precision: 6);
        var back = MapDrawing.ToGeo(Fuerstenfeldbruck, 13, size, at, rotation: 90);
        Assert.Equal(east.Latitude, back.Latitude, precision: 9);
        Assert.Equal(east.Longitude, back.Longitude, precision: 9);
    }

    [AvaloniaFact]
    public void On_a_turned_map_dragging_keeps_the_grabbed_spot_under_the_hand()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        viewport.ChangeViewCommand.Execute(new MapViewChange(viewport.Center, 13, 60));
        Dispatcher.UIThread.RunJobs();
        var grabbed = control.ScreenToGeo(new Point(200, 150))!;

        window.MouseDown(new Point(200, 150), MouseButton.Left);
        window.MouseMove(new Point(300, 200), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(300, 200), MouseButton.Left);

        var under = control.ScreenToGeo(new Point(300, 200))!;
        Assert.Equal(grabbed.Latitude, under.Latitude, precision: 6);
        Assert.Equal(grabbed.Longitude, under.Longitude, precision: 6);
        Assert.Equal(60, viewport.Rotation, precision: 9);
    }

    [AvaloniaFact]
    public void On_a_turned_map_the_wheel_zooms_towards_the_spot_under_the_pointer()
    {
        var (window, control, viewport) = Show(new SolidTiles());
        viewport.ChangeViewCommand.Execute(new MapViewChange(viewport.Center, 13, 200));
        Dispatcher.UIThread.RunJobs();
        var pointer = new Point(300, 100);
        var before = control.ScreenToGeo(pointer)!;

        window.MouseWheel(pointer, new Vector(0, 1));

        var after = control.ScreenToGeo(pointer)!;
        Assert.Equal(14, viewport.Zoom, precision: 6);
        Assert.Equal(before.Latitude, after.Latitude, precision: 5);
        Assert.Equal(before.Longitude, after.Longitude, precision: 5);
    }

    [AvaloniaFact]
    public void A_turned_map_still_fills_every_corner_of_the_screen()
    {
        var (window, _, viewport) = Show(new SolidTiles());
        viewport.ChangeViewCommand.Execute(new MapViewChange(viewport.Center, 13, 45));
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame()!;

        Assert.All([(1, 1), (398, 1), (1, 298), (398, 298)], c => Assert.Equal(Land, PixelAt(frame, c.Item1, c.Item2)));
    }

    [AvaloniaTheory]
    [InlineData(10, 40, 30)]
    [InlineData(40, 10, -30)]
    [InlineData(350, 10, 20)] // across north: a small turn, not nearly a whole one back
    [InlineData(10, 350, -20)]
    public void A_twist_is_measured_the_short_way_round(double start, double angle, double twist) =>
        Assert.Equal(twist, MapCanvasControl.TwistBetween(start, angle), precision: 9);

    private static (Window Window, MapCanvasControl Control, MapViewport Viewport) Show(IMapTileSource? tiles)
    {
        var viewport = new MapViewport { TileSource = tiles, Center = Fuerstenfeldbruck, Zoom = 13 };
        var control = new MapCanvasControl
        {
            [!MapCanvasControl.TileSourceProperty] = new Avalonia.Data.Binding(nameof(MapViewport.TileSource)),
            [!MapCanvasControl.CenterProperty] = new Avalonia.Data.Binding(nameof(MapViewport.Center)),
            [!MapCanvasControl.ZoomProperty] = new Avalonia.Data.Binding(nameof(MapViewport.Zoom)),
            [!MapCanvasControl.RotationProperty] = new Avalonia.Data.Binding(nameof(MapViewport.Rotation)),
            ViewChangedCommand = viewport.ChangeViewCommand,
            DataContext = viewport,
        };
        var window = new Window { Content = control, Width = 400, Height = 300 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, control, viewport);
    }

    // The taps the control sends on, by a clock the test moves.
    private static (FakeTimeProvider Clock, List<GeoPoint> Taps) CountTaps(MapCanvasControl control)
    {
        var clock = new FakeTimeProvider();
        List<GeoPoint> taps = [];
        control.Clock = clock;
        control.TappedCommand = new CommunityToolkit.Mvvm.Input.RelayCommand<GeoPoint>(at => taps.Add(at!));
        return (clock, taps);
    }

    private static void Tap(Window window, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
    }

    private static WaterPoint Hydrant() =>
        new(Fuerstenfeldbruck, WaterPointKind.Hydrant, "UH 100") { NominalDiameter = 100 };

    private static (Window Window, MapCanvasControl Control, MapViewport Viewport) ShowWaterPoints(int zoom, params WaterPoint[] points) =>
        ShowWaterPoints(zoom, "earth", points);

    private static (Window Window, MapCanvasControl Control, MapViewport Viewport) ShowWaterPoints(int zoom, string layer, params WaterPoint[] points)
    {
        var (window, control, viewport) = Show(new SolidTiles(layer));
        control.WaterPoints = points;
        viewport.ChangeViewCommand.Execute(new MapViewChange(Fuerstenfeldbruck, zoom));
        Dispatcher.UIThread.RunJobs();
        return (window, control, viewport);
    }

    private static bool IsNear(Color expected, Color actual) =>
        Math.Abs(expected.R - actual.R) <= 12 && Math.Abs(expected.G - actual.G) <= 12 && Math.Abs(expected.B - actual.B) <= 12;

    private static void AssertNear(Color expected, Color actual) =>
        Assert.True(IsNear(expected, actual), $"Expected about {expected}, was {actual}.");

    // Whether any pixel in the box is about `colour`.
    private static bool Has(WriteableBitmap frame, PixelRect box, Color colour)
    {
        for (var x = box.X; x < box.Right; x++)
        {
            for (var y = box.Y; y < box.Bottom; y++)
            {
                if (IsNear(colour, PixelAt(frame, x, y)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Whether any pixel in the box is as dark as the marker's numbers, and grey rather than a class colour.
    private static bool HasText(WriteableBitmap frame, PixelRect box)
    {
        for (var x = box.X; x < box.Right; x++)
        {
            for (var y = box.Y; y < box.Bottom; y++)
            {
                var c = PixelAt(frame, x, y);
                if (c.R < 0x70 && c.G < 0x70 && c.B < 0x70 && Math.Abs(c.R - c.G) < 0x18)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static GeoPoint GeoUnder(MapCanvasControl control, MapViewport viewport, Point screen)
    {
        var (x, y) = WebMercator.ToWorldPixel(viewport.Center, viewport.Zoom);
        return WebMercator.ToGeo(x + screen.X - (control.Bounds.Width / 2), y + screen.Y - (control.Bounds.Height / 2), viewport.Zoom);
    }

    private static Color PixelAt(WriteableBitmap frame, int x, int y)
    {
        using var buffer = frame.Lock();
        Assert.Equal(PixelFormat.Rgba8888, buffer.Format);
        var offset = (y * buffer.RowBytes) + (x * 4);
        return Color.FromArgb(
            Marshal.ReadByte(buffer.Address, offset + 3),
            Marshal.ReadByte(buffer.Address, offset),
            Marshal.ReadByte(buffer.Address, offset + 1),
            Marshal.ReadByte(buffer.Address, offset + 2));
    }

    // Whether any pixel in the box is as dark as a name's glyphs.
    private static bool HasInk(WriteableBitmap frame, int left, int top, int right, int bottom)
    {
        for (var x = left; x < right; x++)
        {
            for (var y = top; y < bottom; y++)
            {
                if (PixelAt(frame, x, y).R < 0x80)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>One town named <paramref name="name"/> at <paramref name="at"/>, on its tile at <paramref name="zoom"/> only.</summary>
    private sealed class PlaceNameTiles(GeoPoint at, string name, int zoom) : IMapTileSource
    {
        private readonly int _zoom = zoom;
        private readonly (int X, int Y) _tile = WebMercator.ToTileIndex(WebMercator.ToWorldPixel(at, zoom).X, WebMercator.ToWorldPixel(at, zoom).Y);
        private readonly byte[] _bytes = VectorTileFixtures.Tile(
            "places",
            (VectorGeometryType.Point, [("kind", "locality"), ("name", name)], [[InTile(at, zoom)]]));

        public byte[]? GetTile(int zoom, int x, int y) => zoom == _zoom && (x, y) == _tile ? _bytes : null;

        public (int Zoom, int MinX, int MaxX, int MinY, int MaxY)? GetTileBounds() => null;

        public int? GetMaxZoom() => _zoom;

        // Where the point lies on its tile, in the tile's 4096 units.
        private static (int X, int Y) InTile(GeoPoint point, int level)
        {
            var (x, y) = WebMercator.ToWorldPixel(point, level);
            const double unitsPerPixel = 4096.0 / WebMercator.TileSizePixels;
            return ((int)Math.Round((x % WebMercator.TileSizePixels) * unitsPerPixel), (int)Math.Round((y % WebMercator.TileSizePixels) * unitsPerPixel));
        }
    }

    /// <summary>
    /// Every tile one polygon of <paramref name="layer"/> covering it whole, down to
    /// <paramref name="maxZoom"/> and none finer, so the map shows that layer's colour.
    /// </summary>
    private sealed class SolidTiles(string layer = "earth", int maxZoom = 19) : IMapTileSource
    {
        private readonly byte[] _tile = VectorTileFixtures.Tile(
            layer,
            (VectorGeometryType.Polygon, [("kind", layer)], [[(0, 0), (4096, 0), (4096, 4096), (0, 4096)]]));

        public byte[]? GetTile(int zoom, int x, int y) => zoom <= maxZoom ? _tile : null;

        public (int Zoom, int MinX, int MaxX, int MinY, int MaxY)? GetTileBounds() => null;

        public int? GetMaxZoom() => maxZoom;
    }

    /// <summary>No tile anywhere, and a note of each one the map asked for.</summary>
    private sealed class RecordingTiles : IMapTileSource
    {
        public List<(int Zoom, int X, int Y)> Asked { get; } = [];

        public byte[]? GetTile(int zoom, int x, int y)
        {
            Asked.Add((zoom, x, y));
            return null;
        }

        public (int Zoom, int MinX, int MaxX, int MinY, int MaxY)? GetTileBounds() => null;

        public int? GetMaxZoom() => 19;
    }
}
