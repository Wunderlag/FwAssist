using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using FwAssist.AppLogic.Services.Map;
using FwAssist.Core.Map;

namespace FwAssist.Ui.Map;

/// <summary>
/// Draws a route as a line over a <see cref="MapCanvasControl"/> showing the same
/// <see cref="Center"/>, <see cref="Zoom"/> and <see cref="Rotation"/>, such as the Schlauchweg
/// from the vehicle to a hydrant. It belongs to the map, so it keeps its colours in the
/// light and the dark theme, as the map's own marks do: a violet dashed line, which no street, river
/// or mark of the map is, on a white casing that holds it apart from whatever lies under it.
/// Taps go through it to the map.
/// </summary>
public sealed class MapRouteLine : Control
{
    /// <summary>The width of the violet line, in dp; the casing is twice as wide.</summary>
    public const double LineWidth = 5;

    public static readonly StyledProperty<IReadOnlyList<GeoPoint>?> PointsProperty =
        AvaloniaProperty.Register<MapRouteLine, IReadOnlyList<GeoPoint>?>(nameof(Points));

    public static readonly StyledProperty<GeoPoint?> CenterProperty =
        AvaloniaProperty.Register<MapRouteLine, GeoPoint?>(nameof(Center));

    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<MapRouteLine, double>(nameof(Zoom), defaultValue: 13);

    public static readonly StyledProperty<double> RotationProperty =
        AvaloniaProperty.Register<MapRouteLine, double>(nameof(Rotation));

    /// <summary>How far short of its last point the line stops, in dp, so it ends at a mark's edge and not under its label (#261).</summary>
    public static readonly StyledProperty<double> EndClearanceProperty =
        AvaloniaProperty.Register<MapRouteLine, double>(nameof(EndClearance));

    /// <summary>The water point the line leads to, whose card is open: the line passes behind its flag and Hydrantenschild (#261).</summary>
    public static readonly StyledProperty<WaterPoint?> TargetProperty =
        AvaloniaProperty.Register<MapRouteLine, WaterPoint?>(nameof(Target));

    private static readonly IPen Casing = new ImmutablePen(
        new ImmutableSolidColorBrush(Colors.White), LineWidth * 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    private static readonly IPen Line = new ImmutablePen(
        new ImmutableSolidColorBrush(Color.FromRgb(0x6A, 0x1B, 0x9A)),
        LineWidth,
        new ImmutableDashStyle(new AvaloniaList<double> { 3, 1.6 }, 0),
        PenLineCap.Flat,
        PenLineJoin.Round);

    static MapRouteLine()
    {
        AffectsRender<MapRouteLine>(PointsProperty, CenterProperty, ZoomProperty, RotationProperty, EndClearanceProperty, TargetProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<MapRouteLine>(false);
        ClipToBoundsProperty.OverrideDefaultValue<MapRouteLine>(true);
    }

    public IReadOnlyList<GeoPoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public GeoPoint? Center
    {
        get => GetValue(CenterProperty);
        set => SetValue(CenterProperty, value);
    }

    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    public double Rotation
    {
        get => GetValue(RotationProperty);
        set => SetValue(RotationProperty, value);
    }

    public double EndClearance
    {
        get => GetValue(EndClearanceProperty);
        set => SetValue(EndClearanceProperty, value);
    }

    public WaterPoint? Target
    {
        get => GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    /// <summary>
    /// <paramref name="line"/> with <paramref name="clearance"/> pixels taken off its end, along
    /// the line; fewer than two points when the whole line is shorter than that.
    /// </summary>
    public static IReadOnlyList<Point> TrimEnd(IReadOnlyList<Point> line, double clearance)
    {
        ArgumentNullException.ThrowIfNull(line);
        var points = line.ToList();
        var left = clearance;
        while (left > 0 && points.Count > 1)
        {
            var (last, before) = (points[^1], points[^2]);
            var length = Point.Distance(before, last);
            if (length > left)
            {
                points[^1] = last + ((before - last) * (left / length));
                break;
            }

            left -= length;
            points.RemoveAt(points.Count - 1);
        }

        return points.Count > 1 ? points : [];
    }

    /// <summary>
    /// Up to <paramref name="count"/> points on <paramref name="line"/>, each <paramref name="step"/>
    /// pixels further back from its end along the line, in one walk however many points it has.
    /// </summary>
    public static IReadOnlyList<Point> BackFromEnd(IReadOnlyList<Point> line, double step, int count)
    {
        ArgumentNullException.ThrowIfNull(line);
        var points = new List<Point>(count);
        var next = line.Count - 2;
        var at = line.Count > 0 ? line[^1] : default;
        for (var i = 0; i < count; i++)
        {
            var left = step;
            while (next >= 0 && Point.Distance(at, line[next]) <= left)
            {
                left -= Point.Distance(at, line[next]);
                at = line[next];
                next--;
            }

            if (next < 0)
            {
                break;
            }

            at += (line[next] - at) * (left / Point.Distance(at, line[next]));
            points.Add(at);
        }

        return points;
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Points is not { Count: > 1 } points || Center is not { } center)
        {
            return;
        }

        var size = Bounds.Size;
        List<Point> course = [.. points.Select(p => MapDrawing.ToScreen(center, Zoom, size, p, Rotation))];
        var screen = TrimEnd(course, EndClearance);
        if (screen.Count < 2)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(screen[0], isFilled: false);
            for (var i = 1; i < screen.Count; i++)
            {
                g.LineTo(screen[i]);
            }

            g.EndFigure(isClosed: false);
        }

        using (context.PushGeometryClip(Uncovered(center, size, course)))
        {
            context.DrawGeometry(null, Casing, geometry);
            context.DrawGeometry(null, Line, geometry);
        }
    }

    // The map is one control beneath this one and draws the marker, so the line leaves its place free.
    private Geometry Uncovered(GeoPoint center, Size size, IReadOnlyList<Point> course)
    {
        var all = new RectangleGeometry(new Rect(size));
        if (Target is not { } target)
        {
            return all;
        }

        var at = MapDrawing.ToScreen(center, Zoom, size, target.Position, Rotation);
        var marker = WaterPointMarkers.Marker.For(target, WaterPointLayer.SelectedLevelAt(Zoom), at, isSelected: true, bare: true).ClearOf(course);
        var covered = new GeometryGroup { FillRule = FillRule.NonZero };
        covered.Children.Add(new RectangleGeometry(marker.Sign.Inflate(2)));
        covered.Children.Add(marker.Shaft);
        if (marker.IsFlag)
        {
            covered.Children.Add(new RectangleGeometry(marker.Body.Inflate(3)));
        }

        return new CombinedGeometry(GeometryCombineMode.Exclude, all, covered);
    }
}
