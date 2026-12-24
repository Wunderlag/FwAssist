using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using FwAssist.AppLogic.Services.Map;
using FwAssist.Core.Map;

namespace FwAssist.Ui.Map;

/// <summary>
/// The Löschwasser markers on the map. Each is anchored exactly on its water point: from
/// <see cref="WaterPointLayer.MinZoom"/> a disc centred on it, from
/// <see cref="WaterPointLayer.MediumMinZoom"/> a flag whose mast foot stands on it and whose body
/// grows to the right, so the body never covers the spot and close masts stay apart. The glyph in
/// the coloured field says what it is, the colour whether it hangs on the Trinkwassernetz (red) or
/// is independent of it (blue), the text on white what OSM knows, and the body is as wide as its
/// text.
/// </summary>
public static class WaterPointMarkers
{
    // A glyph is drawn into a square this many units wide.
    private const double GlyphUnits = 12;

    private const double Halo = 3;

    // The zoom-15 disc: the coloured dot's radius, and how far its white contour reaches.
    private const double DiscRadius = 4;
    private const double DiscReach = 6;

    // How thick the outline of the chosen water point is.
    private const double SelectedOutline = 3.5;

    // The thickness of the blue frame of the Hydrantenschild at the chosen water point (#105).
    private const double SignFrame = 3;

    // A flag's number: bold and as large as the first line, so it reads before the DN.
    private const double NumberFontSize = 14;
    private const double FullNumberFontSize = 17;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly IPen HaloPen = new ImmutablePen(Brushes.White, Halo, lineJoin: PenLineJoin.Round);
    private static readonly IPen GlyphPen = new ImmutablePen(Brushes.White, 1.4, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IPen BlockingBar = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)), 2, lineCap: PenLineCap.Round);
    private static readonly Typeface Regular = new(FontFamily.Default);
    private static readonly Typeface Bold = new(FontFamily.Default, weight: FontWeight.Bold);
    private static readonly IPen SignHalo = new ImmutablePen(Brushes.White, 3, lineJoin: PenLineJoin.Round);

    /// <summary>A hydrant: fed from the Trinkwassernetz. 5.6:1 against the white body.</summary>
    public static IImmutableBrush MainsBrush { get; } = Solid(0xC6, 0x28, 0x28);

    /// <summary>
    /// The ink of a flag's text. With <see cref="Face"/> it is also the list's number badge, so the
    /// badge looks like the field it matches on the map, in the light and the dark theme alike (#213).
    /// </summary>
    public static IImmutableBrush Ink { get; } = Solid(0x21, 0x21, 0x21);

    /// <summary>The white of a flag's body.</summary>
    public static IImmutableBrush Face { get; } = Solid(0xFF, 0xFF, 0xFF);

    /// <summary>A Saugstelle, Brunnen, Behälter or Teich: independent of the mains. 5.7:1 against white.</summary>
    public static IImmutableBrush IndependentBrush { get; } = Solid(0x15, 0x65, 0xC0);

    /// <summary>Außer Betrieb: the colour gone, whatever the source.</summary>
    public static IImmutableBrush OutOfServiceBrush { get; } = Solid(0x8A, 0x91, 0x99);

    /// <summary>
    /// The Hydrantenschild over the chosen water point: a darker blue than an independent source's,
    /// 8.6:1 against its white face. Never the signal red, which is the vehicle pin's. Its white
    /// face and contour carry it over the day map's light water and the night map's dark water alike.
    /// </summary>
    public static IImmutableBrush SignBrush { get; } = Solid(0x0D, 0x47, 0xA1);

    /// <summary>UH: a lid with its key hole.</summary>
    public static Geometry UnterflurhydrantGlyph { get; } = Geometry.Parse(
        "M2,2.5 H10 A1.2,1.2 0 0 1 11.2,3.7 V8.3 A1.2,1.2 0 0 1 10,9.5 H2 A1.2,1.2 0 0 1 0.8,8.3 V3.7 A1.2,1.2 0 0 1 2,2.5 Z "
        + "M5,6 A1,1 0 1 0 7,6 A1,1 0 1 0 5,6 Z");

    /// <summary>ÜH: the pillar with its outlets.</summary>
    public static Geometry UeberflurhydrantGlyph { get; } = Geometry.Parse("M6,1.5 V10.5 M4.5,1.5 H7.5 M2.5,4.5 H9.5 M3,10.5 H9");

    /// <summary>WH: a coupling on a wall.</summary>
    public static Geometry WandhydrantGlyph { get; } = Geometry.Parse(
        "M1.8,1.5 V10.5 M5,6 A3,3 0 1 0 11,6 A3,3 0 1 0 5,6 Z M7.4,6 A0.6,0.6 0 1 0 8.6,6 A0.6,0.6 0 1 0 7.4,6 Z");

    /// <summary>SS: water drawn down into the strainer.</summary>
    public static Geometry SaugstelleGlyph { get; } = Geometry.Parse(
        "M1.5,6 A4.5,4.5 0 1 0 10.5,6 A4.5,4.5 0 1 0 1.5,6 Z M6,3 V8.5 M4,6.5 L6,8.5 L8,6.5");

    /// <summary>BR: a well shaft.</summary>
    public static Geometry LoeschwasserbrunnenGlyph { get; } = Geometry.Parse("M1.5,3 H10.5 M3,3 V10.5 H9 V3 M4.5,1.2 H7.5 M5,5 V8.5 M7,5 V8.5");

    /// <summary>ZI: a tank with water in it.</summary>
    public static Geometry ZisterneGlyph { get; } = Geometry.Parse(
        "M2,2.5 H10 A1.2,1.2 0 0 1 11.2,3.7 V8.3 A1.2,1.2 0 0 1 10,9.5 H2 A1.2,1.2 0 0 1 0.8,8.3 V3.7 A1.2,1.2 0 0 1 2,2.5 Z "
        + "M3,6.5 Q4.5,4.5 6,6.5 Q7.5,8.5 9,6.5");

    /// <summary>OW: open water.</summary>
    public static Geometry OffenesGewaesserGlyph { get; } = Geometry.Parse(
        "M1,3 Q2.5,1.5 4,3 Q5.5,4.5 7,3 Q8.5,1.5 10,3 L11,3 "
        + "M1,6 Q2.5,4.5 4,6 Q5.5,7.5 7,6 Q8.5,4.5 10,6 L11,6 "
        + "M1,9 Q2.5,7.5 4,9 Q5.5,10.5 7,9 Q8.5,7.5 10,9 L11,9");

    /// <summary>The colour of <paramref name="point"/>'s marker: by its source, grey out of service.</summary>
    public static IImmutableBrush SourceBrush(WaterPoint point)
    {
        ArgumentNullException.ThrowIfNull(point);
        return point.IsOutOfService ? OutOfServiceBrush : point.IsIndependent ? IndependentBrush : MainsBrush;
    }

    /// <summary>The glyph of <paramref name="symbol"/>, drawn into a 12-unit square.</summary>
    public static Geometry Glyph(WaterPointSymbol symbol) => symbol switch
    {
        WaterPointSymbol.Ueberflurhydrant => UeberflurhydrantGlyph,
        WaterPointSymbol.Wandhydrant => WandhydrantGlyph,
        WaterPointSymbol.Saugstelle => SaugstelleGlyph,
        WaterPointSymbol.Loeschwasserbrunnen => LoeschwasserbrunnenGlyph,
        WaterPointSymbol.Zisterne => ZisterneGlyph,
        WaterPointSymbol.OffenesGewaesser => OffenesGewaesserGlyph,
        _ => UnterflurhydrantGlyph,
    };

    /// <summary>
    /// The markers of the <paramref name="points"/> inside the visible map, in the order they are
    /// drawn: by <see cref="WaterPointLayer.StackRank"/>, and the one whose card is open last.
    /// Below <see cref="WaterPointLayer.MinZoom"/> only the one whose card is open and those in
    /// <paramref name="numbers"/>, which are flags with their number at every zoom. While a card is
    /// open the flags carry no text and its Hydrantenschild is the one label (#261), on the side
    /// the <paramref name="route"/> to it leaves free.
    /// </summary>
    internal static List<Marker> LayOut(IReadOnlyList<WaterPoint> points, GeoPoint center, double zoom, Size size, WaterPoint? selected, double rotation, IReadOnlyDictionary<WaterPoint, int>? numbers = null, IReadOnlyList<GeoPoint>? route = null)
    {
        var markers = new List<Marker>();
        if (WaterPointLayer.LevelAt(zoom) is null)
        {
            points = WaterPointLayer.DrawnFarOut(selected, numbers);
        }

        var level = WaterPointLayer.SelectedLevelAt(zoom);
        var numberedLevel = WaterPointLayer.NumberedLevelAt(zoom);
        var bare = WaterPointLayer.HasBareFlags(selected);

        // Compared in degrees first: thousands of points, a few dozen of them on screen. On a
        // turned map the screen's corners are no longer north-west and south-east, so take all four.
        // The margin covers a flag whose foot is just off the left or bottom edge.
        const double margin = 120;
        Point[] corners = [new(-margin, -margin), new(size.Width + margin, -margin), new(-margin, size.Height + margin), new(size.Width + margin, size.Height + margin)];
        var reach = corners.Select(c => MapDrawing.ToGeo(center, zoom, size, c, rotation)).ToList();
        var (north, south) = (reach.Max(g => g.Latitude), reach.Min(g => g.Latitude));
        var (west, east) = (reach.Min(g => g.Longitude), reach.Max(g => g.Longitude));
        foreach (var point in points)
        {
            var p = point.Position;
            if (p.Latitude > north || p.Latitude < south || p.Longitude < west || p.Longitude > east)
            {
                continue;
            }

            var at = MapDrawing.ToScreen(center, zoom, size, p, rotation);
            int? number = numbers is not null && numbers.TryGetValue(point, out var n) ? n : null;
            var marker = Marker.For(point, number is null ? level : numberedLevel, at, ReferenceEquals(point, selected), number, bare);
            markers.Add(marker.IsSelected && route is not null
                ? marker.ClearOf([.. route.Select(r => MapDrawing.ToScreen(center, zoom, size, r, rotation))])
                : marker);
        }

        return [.. markers.OrderBy(m => WaterPointLayer.StackRank(m.Point, selected))];
    }

    /// <summary>
    /// Paints <paramref name="marker"/>; the one whose card is open is outlined thick in
    /// <paramref name="selection"/>, the map style's, so it shows on a day and a night map alike,
    /// and a blue Hydrantenschild stands over it on a shaft whose point is the water point itself,
    /// so it is found at a glance. The shaft runs behind the marker, so a flag's mast continues it.
    /// The marker itself keeps its white body on either map: its numbers are read on white.
    /// </summary>
    internal static void Draw(DrawingContext context, Marker marker, IImmutableBrush selection)
    {
        var selected = new ImmutablePen(selection, SelectedOutline);
        if (marker.SignText is not null)
        {
            var shaft = marker.Shaft;
            context.DrawGeometry(null, SignHalo, shaft);
            context.DrawGeometry(SignBrush, null, shaft);
        }

        if (marker.Level == WaterPointDetailLevel.Punkt)
        {
            DrawDisc(context, marker, selected);
        }
        else
        {
            DrawFlag(context, marker, selected);
        }

        if (marker.SignText is { } code)
        {
            // A white face in a thick blue frame, the frame drawn just inside the sign's edge.
            var sign = marker.Sign;
            context.DrawRectangle(null, SignHalo, sign, 5, 5);
            context.DrawRectangle(Brushes.White, new ImmutablePen(SignBrush, SignFrame), sign.Deflate(SignFrame / 2), 4, 4);
            context.DrawText(code, new Point(sign.Center.X - (code.Width / 2), sign.Center.Y - (code.Height / 2)));
        }
    }

    // A dot in the source's colour on a white contour. No glyph: at zoom 15 a town's hydrants stand
    // a few pixels apart, and a glyph this small reads as a smudge. Red and blue stay apart for an
    // eye that cannot tell red from green.
    private static void DrawDisc(DrawingContext context, Marker marker, IPen selected)
    {
        var at = marker.At;
        context.DrawEllipse(Brushes.White, null, at, DiscReach, DiscReach);
        context.DrawEllipse(marker.Colour, null, at, DiscRadius, DiscRadius);
        if (marker.IsSelected)
        {
            context.DrawEllipse(null, selected, at, DiscReach + 2, DiscReach + 2);
        }
    }

    private static void DrawFlag(DrawingContext context, Marker marker, IPen selected)
    {
        var body = marker.Body;
        var colour = marker.Colour;
        var mast = new StreamGeometry();
        using (var path = mast.Open())
        {
            path.BeginFigure(body.BottomLeft, isFilled: true);
            path.LineTo(new Point(body.Left + WaterPointLayer.MastWidth, body.Bottom));
            path.LineTo(marker.At);
            path.EndFigure(isClosed: true);
        }

        // The light outer contour first, so the marker reads on an aerial photo and a dark map alike.
        context.DrawRectangle(null, HaloPen, body.Inflate(1), 3, 3);
        context.DrawGeometry(null, HaloPen, mast);

        var field = new Rect(body.Left, body.Top, marker.FieldWidth, body.Height);
        context.DrawRectangle(Face, null, body, 2, 2);
        context.DrawRectangle(colour, null, field, 2, 2);
        context.DrawRectangle(colour, null, new Rect(field.Right - 2, field.Top, 2, field.Height));
        context.DrawRectangle(null, marker.IsSelected ? selected : new ImmutablePen(colour, marker.Level == WaterPointDetailLevel.Voll ? 2 : 1.5), body, 2, 2);
        context.DrawGeometry(colour, null, mast);

        var glyph = Math.Min(field.Width, field.Height) * 0.62;
        DrawGlyph(context, marker.Point.Symbol, new Rect(field.Center.X - (glyph / 2), field.Center.Y - (glyph / 2), glyph, glyph));

        if (marker.Number is { } number)
        {
            // The number's own field after the glyph's, closed off from the text by a line in the
            // marker's colour, so "1" and "DN 100" never read as one figure.
            var cell = new Rect(field.Right, body.Top, marker.NumberWidth, body.Height);
            context.DrawText(number, new Point(cell.Center.X - (number.Width / 2), cell.Center.Y - (number.Height / 2)));
            context.DrawLine(new ImmutablePen(colour, 1.5), new Point(cell.Right, body.Top + 3), new Point(cell.Right, body.Bottom - 3));
        }

        var text = marker.TextLeft;
        if (marker.Secondary is { } secondary)
        {
            var top = body.Top + ((body.Height - marker.Primary.Height - secondary.Height) / 2);
            context.DrawText(marker.Primary, new Point(text, top));
            context.DrawText(secondary, new Point(text, top + marker.Primary.Height));
        }
        else
        {
            context.DrawText(marker.Primary, new Point(text, body.Top + ((body.Height - marker.Primary.Height) / 2)));
        }

        if (marker.Point.IsOutOfService)
        {
            context.DrawLine(BlockingBar, new Point(text - 1, body.Bottom - 3), new Point(body.Right - 3, body.Top + 3));
        }
    }

    private static void DrawGlyph(DrawingContext context, WaterPointSymbol symbol, Rect into)
    {
        var scale = into.Width / GlyphUnits;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(into.X, into.Y)))
        {
            context.DrawGeometry(null, GlyphPen, Glyph(symbol));
        }
    }

    private static ImmutableSolidColorBrush Solid(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));

    /// <summary>
    /// A water point's marker as laid out on the screen: the anchor <see cref="At"/>, and for a
    /// flag its <see cref="Body"/>, as wide as its longest line of text, and its
    /// <see cref="Number"/> when it carries one.
    /// </summary>
    internal sealed record Marker(WaterPoint Point, WaterPointDetailLevel Level, Point At, bool IsSelected, Rect Body, double FieldWidth, FormattedText Primary, FormattedText? Secondary, FormattedText? SignText, FormattedText? Number = null, double NumberWidth = 0, bool SignBelow = false)
    {
        // The Hydrantenschild (#105): its height, the room either side of its letters, how far it
        // keeps from the marker, and how wide its shaft is where it leaves the sign. The shaft narrows
        // from there to a point on the water point.
        private const double SignHeight = 34;
        private const double SignPadding = 8;
        private const double SignGap = 16;
        private const double SignFontSize = 19;
        private const double ShaftWidth = 9;

        /// <summary>
        /// Whether the marker carries text a map name must keep clear of: a flag with text or a
        /// number, and the chosen one's Hydrantenschild. A disc or a bare flag (#261) does not.
        /// </summary>
        public bool HasText => SignText is not null || (IsFlag && (Primary.Width > 0 || Secondary is not null || Number is not null));

        /// <summary>Whether the marker is a flag, with or without text, not a disc.</summary>
        public bool IsFlag => Level != WaterPointDetailLevel.Punkt;

        /// <summary>The marker's colour: its source's, or grey out of service.</summary>
        public IImmutableBrush Colour => SourceBrush(Point);

        /// <summary>Where the text starts, right of the coloured field and the number's.</summary>
        public double TextLeft => Body.Left + FieldWidth + NumberWidth + 5;

        /// <summary>
        /// The chosen marker's Hydrantenschild: centred over the water point and clear above the
        /// disc's outline or the flag's body, or below the point with <see cref="SignBelow"/>, as
        /// wide as its letters. Empty for any other marker.
        /// </summary>
        public Rect Sign
        {
            get
            {
                if (SignText is null)
                {
                    return default;
                }

                var width = Math.Ceiling(SignText.Width + (2 * (SignPadding + SignFrame)));
                if (SignBelow)
                {
                    return new Rect(At.X - (width / 2), At.Y + SelectedReach + SignGap, width, SignHeight);
                }

                var bottom = (IsFlag ? Body.Top - 1 - (SelectedOutline / 2) : At.Y - SelectedReach) - SignGap;
                return new Rect(At.X - (width / 2), bottom - SignHeight, width, SignHeight);
            }
        }

        /// <summary>The Hydrantenschild's shaft: from the sign's edge to a point on the water point.</summary>
        public Geometry Shaft
        {
            get
            {
                var foot = SignBelow ? Sign.Top : Sign.Bottom;
                var shaft = new StreamGeometry();
                using (var path = shaft.Open())
                {
                    path.BeginFigure(new Point(At.X - (ShaftWidth / 2), foot), isFilled: true);
                    path.LineTo(new Point(At.X + (ShaftWidth / 2), foot));
                    path.LineTo(At);
                    path.EndFigure(isClosed: true);
                }

                return shaft;
            }
        }

        /// <summary>Everything the marker covers, with its contour, and for the chosen one its outline and Hydrantenschild.</summary>
        public Rect Bounds
        {
            get
            {
                var bounds = IsFlag
                    ? Body.Union(new Rect(At.X, Body.Bottom, WaterPointLayer.MastWidth, At.Y - Body.Bottom)).Inflate(Halo)
                    : new Rect(At.X - Reach, At.Y - Reach, 2 * Reach, 2 * Reach);
                return SignText is null
                    ? bounds
                    : bounds.Union(SignReach.Inflate(SignHalo.Thickness / 2));
            }
        }

        // The sign and its shaft.
        private Rect SignReach => Sign.Union(new Rect(At.X - (ShaftWidth / 2), At.Y, ShaftWidth, 0));

        // How far the disc reaches from its point, with the chosen one's outline.
        private static double SelectedReach => DiscReach + 2 + (SelectedOutline / 2);

        private double Reach => IsSelected ? SelectedReach : DiscReach;

        /// <summary>
        /// This marker with its Hydrantenschild on the side where it hides less of
        /// <paramref name="route"/>, a line on the screen that ends at the water point: above, as
        /// without a route, unless below is better.
        /// </summary>
        public Marker ClearOf(IReadOnlyList<Point> route)
        {
            // The route's course every few pixels, back from the water point past the sign's far edge.
            const double step = 4;
            const int steps = 40;
            var course = MapRouteLine.BackFromEnd(route, step, steps);
            var below = this with { SignBelow = true };
            return course.Count(below.SignReach.Contains) < course.Count(SignReach.Contains) ? below : this;
        }

        public static Marker For(WaterPoint point, WaterPointDetailLevel level, Point at, bool isSelected, int? number = null, bool bare = false)
        {
            var primaryText = bare ? string.Empty : WaterPointMarking.PrimaryText(point);
            var sign = isSelected ? Text(WaterPointMarking.SignText(point), SignFontSize, SignBrush, Bold) : null;
            if (WaterPointLayer.FlagFor(level) is not { } flag)
            {
                return new Marker(point, level, at, isSelected, default, 0, Text(primaryText, 12, Ink), null, sign);
            }

            var fieldWidth = flag.FieldWidth;
            var full = level == WaterPointDetailLevel.Voll;
            var primary = Text(primaryText, full ? 14 : 13, Ink);
            var secondaryText = full && !bare ? WaterPointMarking.SecondaryText(point) : string.Empty;
            var secondary = secondaryText.Length > 0 ? Text(secondaryText, 10, Ink) : null;
            var numberText = number is { } n ? Text(n.ToString(De), full ? FullNumberFontSize : NumberFontSize, Ink, Bold) : null;
            var numberWidth = numberText is null ? 0 : flag.NumberWidth;
            var textWidth = Math.Max(primary.Width, secondary?.Width ?? 0);
            var width = textWidth > 0 ? Math.Ceiling(fieldWidth + numberWidth + 5 + textWidth + 6) : fieldWidth + numberWidth + WaterPointFlag.EmptyTextWidth;
            var body = new Rect(at.X, at.Y - flag.MastLength - flag.BodyHeight, width, flag.BodyHeight);
            return new Marker(point, level, at, isSelected, body, fieldWidth, primary, secondary, sign, numberText, numberWidth);
        }

        private static FormattedText Text(string text, double size, IImmutableBrush ink, Typeface? typeface = null) =>
            new(text, De, FlowDirection.LeftToRight, typeface ?? Regular, size, ink);
    }
}
