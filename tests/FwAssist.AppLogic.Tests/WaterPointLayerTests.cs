using FwAssist.AppLogic.Services.Map;
using FwAssist.Core.Map;

namespace FwAssist.AppLogic.Tests;

public class WaterPointLayerTests
{
    private static readonly GeoPoint Marktplatz = new(48.1785, 11.2555);

    [Fact]
    public void A_tap_on_a_symbol_means_that_water_point()
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");

        Assert.Same(hydrant, WaterPointLayer.At([hydrant], Offset(Marktplatz, 17, 10), 17));
    }

    [Fact]
    public void A_tap_further_than_a_fingertip_means_none()
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");

        Assert.Null(WaterPointLayer.At([hydrant], Offset(Marktplatz, 17, WaterPointLayer.HitRadiusPixels + 2), 17));
    }

    [Fact]
    public void Of_two_points_in_reach_the_nearer_one_is_meant()
    {
        var near = new WaterPoint(Offset(Marktplatz, 17, 4), WaterPointKind.Hydrant, "near");
        var far = new WaterPoint(Offset(Marktplatz, 17, 12), WaterPointKind.Saugstelle, "far");

        Assert.Same(near, WaterPointLayer.At([far, near], Marktplatz, 17));
    }

    [Fact]
    public void Of_two_hydrants_on_the_same_spot_the_larger_dn_drawn_on_top_is_meant()
    {
        var small = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 80") { NominalDiameter = 80 };
        var large = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "ÜH 150") { NominalDiameter = 150 };

        Assert.Same(large, WaterPointLayer.At([small, large], Marktplatz, 17));
        Assert.Same(large, WaterPointLayer.At([large, small], Marktplatz, 17));
    }

    [Fact]
    public void An_independent_source_lies_over_a_hydrant_and_a_hydrant_of_unknown_dn_lies_lowest()
    {
        var unknown = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH");
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "ÜH 400") { NominalDiameter = 400 };
        var tank = new WaterPoint(Marktplatz, WaterPointKind.Loeschwasserbehaelter, "Z 3");

        Assert.True(WaterPointLayer.StackRank(unknown, null) < WaterPointLayer.StackRank(hydrant, null));
        Assert.Same(tank, WaterPointLayer.At([tank, hydrant, unknown], Marktplatz, 17));
    }

    [Fact]
    public void Of_two_points_on_the_same_spot_the_open_one_drawn_on_top_is_meant()
    {
        var small = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 80") { NominalDiameter = 80 };
        var tank = new WaterPoint(Marktplatz, WaterPointKind.Loeschwasserbehaelter, "Z 3");

        Assert.Same(small, WaterPointLayer.At([small, tank], Marktplatz, 17, selected: small));
    }

    [Fact]
    public void Of_two_equal_points_on_the_same_spot_the_later_one_drawn_over_the_other_is_meant()
    {
        var first = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100") { NominalDiameter = 100 };
        var second = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100") { NominalDiameter = 100 };

        Assert.Same(second, WaterPointLayer.At([first, second], Marktplatz, 17));
    }

    // Each edge of the full flag's body (mast 10, body 32 high, 120 wide). Left and right a finger
    // has 4 px to spare, and below; above 12, which makes the body 48 high to a finger (#129). 2 px
    // inside that reach still means the point, 2 px outside means none. Every tap is further from
    // the foot than a fingertip, so only the flag can catch it.
    [Theory]
    [InlineData(-2, -44, true)]
    [InlineData(-6, -44, false)]
    [InlineData(122, -26, true)]
    [InlineData(126, -26, false)]
    [InlineData(50, -52, true)]
    [InlineData(50, -56, false)]
    [InlineData(50, -8, true)]
    [InlineData(50, -4, false)]
    public void A_tap_within_a_finger_of_the_flag_s_body_still_means_it(double right, double down, bool meant)
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");

        var found = WaterPointLayer.At([hydrant], Offset(Marktplatz, 18, right, down), 18);

        Assert.Equal(meant, found is not null);
    }

    // The medium flag's body is 20 high on a mast of 8: a finger gets 24 px above it, 48 in all (#129).
    [Theory]
    [InlineData(30, -50, true)]
    [InlineData(30, -54, false)]
    [InlineData(30, -6, true)]
    [InlineData(30, -2, false)]
    public void A_small_flag_is_still_a_target_of_48_to_a_finger(double right, double down, bool meant)
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");

        var found = WaterPointLayer.At([hydrant], Offset(Marktplatz, 16, right, down), 16);

        Assert.Equal(meant, found is not null);
    }

    [Fact]
    public void A_tap_within_a_gloved_fingertip_of_a_disc_means_it()
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");

        Assert.Same(hydrant, WaterPointLayer.At([hydrant], Offset(Marktplatz, 15, 22), 15));
        Assert.Null(WaterPointLayer.At([hydrant], Offset(Marktplatz, 15, 26), 15));
    }

    [Fact]
    public void Where_no_symbols_are_drawn_no_tap_means_one()
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");

        Assert.Null(WaterPointLayer.At([hydrant], Marktplatz, WaterPointLayer.MinZoom - 1));
    }

    // Further out the chosen one is still drawn, as a disc, so it can still be tapped there (#69).
    [Fact]
    public void Where_only_the_chosen_point_is_drawn_only_it_can_be_tapped()
    {
        var chosen = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");
        var other = new WaterPoint(Offset(Marktplatz, WaterPointLayer.MinZoom - 1, 40), WaterPointKind.Hydrant, "UH 80");
        var zoom = WaterPointLayer.MinZoom - 1;

        Assert.Same(chosen, WaterPointLayer.At([chosen, other], Offset(Marktplatz, zoom, 10), zoom, selected: chosen));
        Assert.Null(WaterPointLayer.At([chosen, other], other.Position, zoom, selected: chosen));
        Assert.Null(WaterPointLayer.At([chosen, other], Offset(Marktplatz, zoom, WaterPointLayer.HitRadiusPixels + 2), zoom, selected: chosen));
    }

    // The hydrants offered for a vehicle far from them: the map shows them together from far out.
    [Theory]
    [InlineData(8)]
    [InlineData(14)]
    [InlineData(15)]
    public void A_numbered_point_is_a_flag_that_can_be_tapped_however_far_out(int zoom)
    {
        var numbered = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");
        var other = new WaterPoint(Offset(Marktplatz, zoom, -200), WaterPointKind.Hydrant, "UH 80");
        var numbers = new Dictionary<WaterPoint, int>(ReferenceEqualityComparer.Instance) { [numbered] = 1 };
        var flag = WaterPointLayer.MediumFlag;
        var onNumber = Offset(Marktplatz, zoom, flag.NominalWidth + flag.NumberWidth - 2, -(flag.MastLength + 4));

        Assert.Same(numbered, WaterPointLayer.At([numbered, other], onNumber, zoom, numbers: numbers));
        Assert.Null(WaterPointLayer.At([numbered, other], onNumber, zoom));
    }

    [Fact]
    public void Far_out_a_point_without_a_number_is_still_not_there_beside_the_numbered_ones()
    {
        var zoom = WaterPointLayer.MinZoom - 1;
        var numbered = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");
        var other = new WaterPoint(Offset(Marktplatz, zoom, -200), WaterPointKind.Hydrant, "UH 80");
        var numbers = new Dictionary<WaterPoint, int>(ReferenceEqualityComparer.Instance) { [numbered] = 1 };

        Assert.Null(WaterPointLayer.At([numbered, other], other.Position, zoom, numbers: numbers));
        Assert.Same(other, WaterPointLayer.At([numbered, other], other.Position, zoom, selected: other, numbers: numbers));
        Assert.Equal([numbered, other], WaterPointLayer.DrawnFarOut(other, numbers));
        Assert.Equal([numbered], WaterPointLayer.DrawnFarOut(numbered, numbers));
        Assert.Empty(WaterPointLayer.DrawnFarOut(null, null));
    }

    [Theory]
    [InlineData(8, WaterPointDetailLevel.Mittel)]
    [InlineData(15, WaterPointDetailLevel.Mittel)]
    [InlineData(16, WaterPointDetailLevel.Mittel)]
    [InlineData(18, WaterPointDetailLevel.Voll)]
    public void A_numbered_point_is_never_less_than_a_flag_with_its_number(int zoom, WaterPointDetailLevel level) =>
        Assert.Equal(level, WaterPointLayer.NumberedLevelAt(zoom));

    [Theory]
    [InlineData(14, WaterPointDetailLevel.Punkt)]
    [InlineData(8, WaterPointDetailLevel.Punkt)]
    [InlineData(15, WaterPointDetailLevel.Punkt)]
    [InlineData(16, WaterPointDetailLevel.Mittel)]
    [InlineData(18, WaterPointDetailLevel.Voll)]
    public void The_chosen_point_shows_as_any_other_and_further_out_still_as_a_disc(int zoom, WaterPointDetailLevel level) =>
        Assert.Equal(level, WaterPointLayer.SelectedLevelAt(zoom));

    [Theory]
    [InlineData(14, null)]
    [InlineData(15, WaterPointDetailLevel.Punkt)]
    [InlineData(16, WaterPointDetailLevel.Mittel)]
    [InlineData(17, WaterPointDetailLevel.Mittel)]
    [InlineData(18, WaterPointDetailLevel.Voll)]
    [InlineData(20, WaterPointDetailLevel.Voll)]
    public void The_zoom_sets_how_much_of_a_marker_shows(int zoom, WaterPointDetailLevel? level) =>
        Assert.Equal(level, WaterPointLayer.LevelAt(zoom));

    [Theory]
    [InlineData(17)]
    [InlineData(18)]
    public void A_tap_on_the_flag_s_body_up_and_right_of_the_point_means_it(int zoom)
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");
        var level = WaterPointLayer.LevelAt(zoom) ?? throw new InvalidOperationException("No marker at this zoom.");
        var flag = WaterPointLayer.FlagFor(level) ?? throw new InvalidOperationException("No flag at this zoom.");

        // Towards the body's far end, well beyond a fingertip from the point.
        var onBody = Offset(Marktplatz, zoom, flag.NominalWidth - 6, -(flag.MastLength + (flag.BodyHeight / 2)));

        Assert.Same(hydrant, WaterPointLayer.At([hydrant], onBody, zoom));
    }

    [Theory]
    [InlineData(17)]
    [InlineData(18)]
    public void A_numbered_flag_is_wider_and_a_tap_on_its_far_end_still_means_it(int zoom)
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");
        var level = WaterPointLayer.LevelAt(zoom) ?? throw new InvalidOperationException("No marker at this zoom.");
        var flag = WaterPointLayer.FlagFor(level) ?? throw new InvalidOperationException("No flag at this zoom.");

        // Past where an unnumbered flag ends, still on one that carries a number (#213).
        var beyond = Offset(Marktplatz, zoom, flag.NominalWidth + flag.NumberWidth - 2, -(flag.MastLength + (flag.BodyHeight / 2)));

        Assert.Null(WaterPointLayer.At([hydrant], beyond, zoom));
        Assert.Same(hydrant, WaterPointLayer.At([hydrant], beyond, zoom, numbers: new Dictionary<WaterPoint, int> { [hydrant] = 1 }));
    }

    [Fact]
    public void A_tap_left_of_the_mast_or_under_the_body_means_none()
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");

        Assert.Null(WaterPointLayer.At([hydrant], Offset(Marktplatz, 18, -30, -20), 18));
        Assert.Null(WaterPointLayer.At([hydrant], Offset(Marktplatz, 18, 60, 0), 18));
    }

    [Fact]
    public void At_zoom_15_the_disc_has_no_flag_to_tap()
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");

        Assert.Null(WaterPointLayer.At([hydrant], Offset(Marktplatz, 15, 50, -20), 15));
    }

    [Fact]
    public void On_a_turned_map_the_flag_stays_upright_and_a_tap_on_it_still_means_it()
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");

        // A quarter turn clockwise puts north on the right and west at the top: 60 px right and 20 px
        // up on the screen, inside the body, is 60 px north and 20 px west in the map.
        var onScreenBody = Offset(Marktplatz, 18, -20, -60);

        Assert.Same(hydrant, WaterPointLayer.At([hydrant], onScreenBody, 18, rotation: 90));
        Assert.Null(WaterPointLayer.At([hydrant], onScreenBody, 18));
    }

    // #261: with a hydrant open the flags carry no text, so their body is only the glyph's field.
    [Theory]
    [InlineData(17)]
    [InlineData(18)]
    public void With_a_hydrant_open_a_tap_where_a_flag_s_text_would_be_misses_it(int zoom)
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");
        var open = new WaterPoint(Offset(Marktplatz, zoom, 0, 400), WaterPointKind.Hydrant, "UH 150");
        var flag = WaterPointLayer.FlagFor(WaterPointLayer.LevelAt(zoom) ?? throw new InvalidOperationException("No marker at this zoom."))
            ?? throw new InvalidOperationException("No flag at this zoom.");
        var onText = Offset(Marktplatz, zoom, flag.NominalWidth - 6, -(flag.MastLength + (flag.BodyHeight / 2)));

        Assert.Same(hydrant, WaterPointLayer.At([hydrant, open], onText, zoom));
        Assert.Null(WaterPointLayer.At([hydrant, open], onText, zoom, selected: open));
    }

    [Theory]
    [InlineData(17)]
    [InlineData(18)]
    public void With_a_hydrant_open_a_tap_on_another_flag_s_field_opens_it(int zoom)
    {
        var hydrant = new WaterPoint(Marktplatz, WaterPointKind.Hydrant, "UH 100");
        var open = new WaterPoint(Offset(Marktplatz, zoom, 0, 400), WaterPointKind.Hydrant, "UH 150");
        var flag = WaterPointLayer.FlagFor(WaterPointLayer.LevelAt(zoom) ?? throw new InvalidOperationException("No marker at this zoom."))
            ?? throw new InvalidOperationException("No flag at this zoom.");

        // The field's far edge, above the body: beyond a fingertip from the point itself.
        var onField = Offset(Marktplatz, zoom, flag.BareWidth, -(flag.MastLength + flag.BodyHeight + 4));

        Assert.Same(hydrant, WaterPointLayer.At([hydrant, open], onField, zoom, selected: open));
    }

    [Fact]
    public void A_bare_flag_is_its_glyph_field_and_a_sliver_of_white()
    {
        Assert.Equal(18, WaterPointLayer.MediumFlag.FieldWidth, precision: 3);
        Assert.Equal(20, WaterPointLayer.MediumFlag.BareWidth, precision: 3);
        Assert.Equal(29, WaterPointLayer.FullFlag.FieldWidth, precision: 3);
    }

    private static GeoPoint Offset(GeoPoint point, int zoom, double pixelsEast, double pixelsSouth = 0)
    {
        var (x, y) = WebMercator.ToWorldPixel(point, zoom);
        return WebMercator.ToGeo(x + pixelsEast, y + pixelsSouth, zoom);
    }
}
