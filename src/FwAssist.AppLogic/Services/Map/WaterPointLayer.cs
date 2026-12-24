using FwAssist.Core.Map;

namespace FwAssist.AppLogic.Services.Map;

/// <summary>
/// When the map shows the water points, how much of each, and which one a tap means. The drawing
/// and the tap use the same thresholds and sizes, so a point can be tapped exactly where it is seen.
/// </summary>
public static class WaterPointLayer
{
    /// <summary>Further out, a Landkreis' thousands of hydrants are a red carpet, not information.</summary>
    public const int MinZoom = 15;

    /// <summary>From here a point is a flag with its glyph and first line, not a disc.</summary>
    public const int MediumMinZoom = 16;

    /// <summary>From here a flag also says the Lage, the outlets and whether it is on private ground.</summary>
    public const int FullMinZoom = 18;

    /// <summary>
    /// How far from a symbol's centre a tap still means it: half of <see cref="TouchTarget"/>, a
    /// gloved fingertip. Where two hydrants are closer than that, the nearer one wins.
    /// </summary>
    public const double HitRadiusPixels = TouchTarget / 2;

    /// <summary>The smallest target Android asks for, in dp; a flag's body is at least this high to a finger.</summary>
    public const double TouchTarget = 48;

    /// <summary>How wide a flag's mast is where it meets the body; it narrows to a point at the foot.</summary>
    public const double MastWidth = 4;

    /// <summary>The flag at <see cref="WaterPointDetailLevel.Mittel"/>.</summary>
    public static readonly WaterPointFlag MediumFlag = new(MastLength: 8, BodyHeight: 20, NominalWidth: 64, NumberWidth: 18);

    /// <summary>The flag at <see cref="WaterPointDetailLevel.Voll"/>.</summary>
    public static readonly WaterPointFlag FullFlag = new(MastLength: 10, BodyHeight: 32, NominalWidth: 120, NumberWidth: 24);

    /// <summary>How much of a marker shows at <paramref name="zoom"/>; null below <see cref="MinZoom"/>, where none does.</summary>
    public static WaterPointDetailLevel? LevelAt(double zoom) => WebMercator.LevelOf(zoom) switch
    {
        < MinZoom => null,
        < MediumMinZoom => WaterPointDetailLevel.Punkt,
        < FullMinZoom => WaterPointDetailLevel.Mittel,
        _ => WaterPointDetailLevel.Voll,
    };

    /// <summary>
    /// How much of the water point whose card is open shows at <paramref name="zoom"/>: as much as
    /// of any other, and further out than <see cref="MinZoom"/>, where the others are hidden, still
    /// the disc, so zooming out never loses the one the crew has chosen.
    /// </summary>
    public static WaterPointDetailLevel SelectedLevelAt(double zoom) => LevelAt(zoom) ?? WaterPointDetailLevel.Punkt;

    /// <summary>
    /// How much of a water point that carries a number shows at <paramref name="zoom"/>: never less
    /// than the flag with its number, however far out. The hydrants offered for the vehicle may lie
    /// far from it, and the map that shows them together must still say which is which.
    /// </summary>
    public static WaterPointDetailLevel NumberedLevelAt(double zoom) =>
        LevelAt(zoom) is WaterPointDetailLevel.Voll ? WaterPointDetailLevel.Voll : WaterPointDetailLevel.Mittel;

    /// <summary>The flag a marker is drawn as at <paramref name="level"/>; null for the disc.</summary>
    public static WaterPointFlag? FlagFor(WaterPointDetailLevel level) => level switch
    {
        WaterPointDetailLevel.Mittel => MediumFlag,
        WaterPointDetailLevel.Voll => FullFlag,
        _ => null,
    };

    /// <summary>
    /// Where <paramref name="point"/>'s marker lies in the stack, lowest first: the one whose card
    /// is open, <paramref name="selected"/>, on top; under it an independent source, rarer and
    /// still there when the mains fail; then the hydrants by DN, the larger over the smaller, one of
    /// unknown DN lowest. The map draws its markers in this order, and a tap on markers that share
    /// a spot means the one on top.
    /// </summary>
    public static int StackRank(WaterPoint point, WaterPoint? selected)
    {
        ArgumentNullException.ThrowIfNull(point);
        const int independent = 10_000;
        if (ReferenceEquals(point, selected))
        {
            return independent + 1;
        }

        return point.IsIndependent ? independent : Math.Clamp(point.NominalDiameter ?? 0, 0, independent - 1);
    }

    /// <summary>
    /// The water point nearest to <paramref name="tap"/> whose marker the tap lands on, on a map at
    /// <paramref name="zoom"/> turned clockwise by <paramref name="rotation"/> degrees: within
    /// <see cref="HitRadiusPixels"/> of the point itself, or on its flag, which stays upright on a
    /// turned map. Of points on the same spot, the one drawn on top, by <see cref="StackRank"/>.
    /// Null when none is that close. Further out than <see cref="MinZoom"/> only
    /// <paramref name="selected"/> and the points in <paramref name="numbers"/> are drawn, so only
    /// they can be tapped there. A point in <paramref name="numbers"/> carries its number on a wider
    /// flag at every zoom (<see cref="NumberedLevelAt"/>), and the tap counts on that flag.
    /// While <paramref name="selected"/> is open every flag is drawn without text, and the tap counts
    /// on its <see cref="WaterPointFlag.BareWidth"/> (#261).
    /// </summary>
    public static WaterPoint? At(IReadOnlyList<WaterPoint> points, GeoPoint tap, double zoom, double rotation = 0, WaterPoint? selected = null, IReadOnlyDictionary<WaterPoint, int>? numbers = null)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(tap);
        if (LevelAt(zoom) is null)
        {
            points = DrawnFarOut(selected, numbers);
        }

        var plainFlag = FlagFor(SelectedLevelAt(zoom));
        var numberedFlag = FlagFor(NumberedLevelAt(zoom));
        var turn = rotation * Math.PI / 180;
        var (cos, sin) = (Math.Cos(turn), Math.Sin(turn));
        var (tapX, tapY) = WebMercator.ToWorldPixel(tap, zoom);
        WaterPoint? nearest = null;
        var nearestSquared = double.MaxValue;
        foreach (var point in points)
        {
            var (x, y) = WebMercator.ToWorldPixel(point.Position, zoom);
            var (dx, dy) = (tapX - x, tapY - y);
            var squared = (dx * dx) + (dy * dy);

            // Where the tap lies from the point on the screen, which the flag is upright on.
            var (screenX, screenY) = ((dx * cos) - (dy * sin), (dx * sin) + (dy * cos));
            var flag = numbers?.ContainsKey(point) == true ? numberedFlag : plainFlag;
            var hit = squared <= HitRadiusPixels * HitRadiusPixels || (flag is not null && OnFlag(flag, FlagWidth(flag, point, selected, numbers), screenX, screenY));

            // Later markers of the same rank are drawn over earlier ones, so a tie goes to the later.
            var onTop = nearest is not null && point.Position == nearest.Position && StackRank(point, selected) >= StackRank(nearest, selected);
            if (hit && (squared < nearestSquared || onTop))
            {
                nearest = point;
                nearestSquared = squared;
            }
        }

        return nearest;
    }

    /// <summary>
    /// The water points drawn further out than <see cref="MinZoom"/>: the one whose card is open,
    /// <paramref name="selected"/>, and those that carry a number.
    /// </summary>
    public static IReadOnlyList<WaterPoint> DrawnFarOut(WaterPoint? selected, IReadOnlyDictionary<WaterPoint, int>? numbers)
    {
        List<WaterPoint> drawn = [.. numbers?.Keys ?? []];
        if (selected is not null && !drawn.Any(p => ReferenceEquals(p, selected)))
        {
            drawn.Add(selected);
        }

        return drawn;
    }

    // How wide a tap counts the body of point's flag: bare while a card is open, else wider by a number.
    private static double FlagWidth(WaterPointFlag flag, WaterPoint point, WaterPoint? selected, IReadOnlyDictionary<WaterPoint, int>? numbers) =>
        HasBareFlags(selected) ? flag.BareWidth : flag.NominalWidth + (numbers?.ContainsKey(point) == true ? flag.NumberWidth : 0);

    /// <summary>
    /// Whether the flags carry no text: while a card is open, only its Hydrantenschild is labelled,
    /// so the one hydrant the crew works with stands out (#261).
    /// </summary>
    public static bool HasBareFlags(WaterPoint? selected) => selected is not null;

    // The body above and right of the foot, the mast from it down to the foot, each with a few
    // pixels to spare for a finger. Above, the body gets as much as makes it TouchTarget high.
    // Beside the mast, under the body, is still the map.
    private static bool OnFlag(WaterPointFlag flag, double width, double x, double y)
    {
        const double spare = 4;
        var above = Math.Max(spare, TouchTarget - flag.BodyHeight - spare);
        var onBody = x >= -spare && x <= width + spare
            && y >= -(flag.MastLength + flag.BodyHeight + above) && y <= -flag.MastLength + spare;
        var onMast = x >= -spare && x <= MastWidth + spare && y >= -flag.MastLength && y <= spare;
        return onBody || onMast;
    }
}
