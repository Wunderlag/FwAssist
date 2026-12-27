using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using FwAssist.AppLogic.Services.Map;
using FwAssist.AppLogic.Services.Map.Tiles;
using FwAssist.AppLogic.ViewModels;
using FwAssist.Core.Map;

namespace FwAssist.Ui.Map;

/// <summary>
/// An offline map: the tiles of a Kartenpaket around <see cref="Center"/> at <see cref="Zoom"/>,
/// turned by <see cref="Rotation"/>. Dragging pans, the wheel and a pinch zoom towards the pointer,
/// a pinch without steps, following the fingers; a double tap zooms a level in, and a second tap
/// that stays down and drags zooms with one finger, down for closer;
/// twisting two fingers, Shift+wheel and Shift+arrow turn it. The control never changes its own
/// view; it reports each pan, zoom or turn through <see cref="ViewChangedCommand"/> and redraws
/// when the view model hands the new view back.
/// </summary>
public sealed class MapCanvasControl : Control
{
    /// <summary>A second tap this far down, in pixels, zooms one level in; as far up, one level out.</summary>
    public const double DragPerZoomLevel = 100;

    public static readonly StyledProperty<IMapTileSource?> TileSourceProperty =
        AvaloniaProperty.Register<MapCanvasControl, IMapTileSource?>(nameof(TileSource));

    public static readonly StyledProperty<GeoPoint?> CenterProperty =
        AvaloniaProperty.Register<MapCanvasControl, GeoPoint?>(nameof(Center));

    /// <summary>How close the map is. It need not be a whole level: a pinch leaves it wherever the fingers let go.</summary>
    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<MapCanvasControl, double>(nameof(Zoom), defaultValue: 13);

    /// <summary>How far the map is turned clockwise, in degrees; 0 is north up.</summary>
    public static readonly StyledProperty<double> RotationProperty =
        AvaloniaProperty.Register<MapCanvasControl, double>(nameof(Rotation));

    /// <summary>
    /// Zoom on the wheel only with Ctrl held. For a map inside a scrolling page, where a plain
    /// wheel has to scroll the page rather than catch on the map wherever the pointer lands.
    /// </summary>
    public static readonly StyledProperty<bool> WheelZoomNeedsControlProperty =
        AvaloniaProperty.Register<MapCanvasControl, bool>(nameof(WheelZoomNeedsControl));

    public static readonly StyledProperty<ICommand?> ViewChangedCommandProperty =
        AvaloniaProperty.Register<MapCanvasControl, ICommand?>(nameof(ViewChangedCommand));

    /// <summary>Hydranten and other Wasserentnahmestellen drawn over the tiles; null draws none.</summary>
    public static readonly StyledProperty<IReadOnlyList<WaterPoint>?> WaterPointsProperty =
        AvaloniaProperty.Register<MapCanvasControl, IReadOnlyList<WaterPoint>?>(nameof(WaterPoints));

    /// <summary>The water point whose card is open, drawn with a ring; null marks none.</summary>
    public static readonly StyledProperty<WaterPoint?> SelectedWaterPointProperty =
        AvaloniaProperty.Register<MapCanvasControl, WaterPoint?>(nameof(SelectedWaterPoint));

    /// <summary>
    /// The number each water point carries on its flag, as the Hydrantenkarte's list of the nearest
    /// numbers them; null or a point missing from it carries none.
    /// </summary>
    public static readonly StyledProperty<IReadOnlyDictionary<WaterPoint, int>?> WaterPointNumbersProperty =
        AvaloniaProperty.Register<MapCanvasControl, IReadOnlyDictionary<WaterPoint, int>?>(nameof(WaterPointNumbers));

    /// <summary>
    /// The way to <see cref="SelectedWaterPoint"/>, which a <see cref="MapRouteLine"/> draws over the
    /// map; null or empty for none. A new one while the map is on screen moves the map so that all of
    /// it shows, as large as it fits. The view stays the user's after that, and one the map opens
    /// with, on coming back to the page, moves nothing.
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<GeoPoint>?> RouteProperty =
        AvaloniaProperty.Register<MapCanvasControl, IReadOnlyList<GeoPoint>?>(nameof(Route));

    /// <summary>
    /// Places the map has to show together, such as the vehicle and the hydrants offered for it;
    /// null or empty for none. A new list while the map is on screen moves the map so that all of
    /// them show, as large as they fit. The view stays the user's after that.
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<GeoPoint>?> OverviewProperty =
        AvaloniaProperty.Register<MapCanvasControl, IReadOnlyList<GeoPoint>?>(nameof(Overview));

    /// <summary>Draws the map in <see cref="MapStyle.Night"/> instead of <see cref="MapStyle.Day"/>.</summary>
    public static readonly StyledProperty<bool> IsNightProperty =
        AvaloniaProperty.Register<MapCanvasControl, bool>(nameof(IsNight));

    public static readonly StyledProperty<ICommand?> TappedCommandProperty =
        AvaloniaProperty.Register<MapCanvasControl, ICommand?>(nameof(TappedCommand));

    /// <summary>
    /// How long a tap waits for a second one before it counts as a tap: long enough for a quick
    /// double tap, short enough that a hydrant's card still opens at once.
    /// </summary>
    public static readonly TimeSpan DoubleTapWait = TimeSpan.FromMilliseconds(250);

    // An arrow key moves the map by a fifth of a tile.
    private const double PanStep = WebMercator.TileSizePixels / 5.0;

    // A finger rests a little unsteadily; a press that moves less than this is a tap, not a pan.
    private const double TapSlop = 6;

    // Shift+arrow and a Shift+wheel notch turn the map by this many degrees.
    private const double RotationStep = 15;

    // Two fingers that only pinch still turn a little against each other; less than this is no turn.
    private const double TwistSlop = 10;

    // A second tap lands beside the first, not on it; further away it is a tap of its own.
    private const double DoubleTapSlop = 40;

    // The closest zoom a short route is shown at: closer, there is no street left to know it by.
    private const int RouteMaxZoom = 19;

    // What the page lays over the map's edges: the round buttons on the right, the sources' button below.
    private static readonly Thickness RouteInset = new(8, 8, 64, 48);

    // The room a route's points need around them: the start's pin stands 48 px above its point.
    private static readonly Thickness RoutePointRoom = new(24, 52, 24, 12);

    // The room the places of an overview need: a numbered flag stands above and right of its point.
    private static readonly Thickness OverviewPointRoom = new(24, 52, 56, 12);

    private readonly MapTileCache _tiles = new();

    // Where a drag started, on screen and on the map; null while no drag is under way.
    private Point? _dragStart;
    private GeoPoint? _dragStartCenter;
    private bool _dragMoved;

    // A pinch reports its scale relative to where it began, so the zoom is derived from the start;
    // its angle is absolute, so the turn is measured from the angle it began with.
    private double? _pinchStartZoom;
    private double _pinchStartRotation;
    private double? _pinchStartAngle;
    private bool _twisting;

    // A tap that still waits for a second one: where it was, on screen and on the map.
    private (Point Screen, GeoPoint Geo)? _pendingTap;
    private ITimer? _tapWait;

    // Counts the taps that waited, so the timer of one already sent or forgotten is told apart.
    private int _tapRun;

    // Where a second tap went down and the zoom it found; null unless one finger zooms.
    private Point? _zoomDragStart;
    private double _zoomDragStartZoom;

    static MapCanvasControl()
    {
        AffectsRender<MapCanvasControl>(TileSourceProperty, CenterProperty, ZoomProperty, RotationProperty, WaterPointsProperty, SelectedWaterPointProperty, WaterPointNumbersProperty, RouteProperty, IsNightProperty);
        FocusableProperty.OverrideDefaultValue<MapCanvasControl>(true);
        ClipToBoundsProperty.OverrideDefaultValue<MapCanvasControl>(true);
    }

    public MapCanvasControl()
    {
        GestureRecognizers.Add(new PinchGestureRecognizer());
        AddHandler(PinchEvent, OnPinch);
        AddHandler(PinchEndedEvent, OnPinchEnded);
    }

    public IMapTileSource? TileSource
    {
        get => GetValue(TileSourceProperty);
        set => SetValue(TileSourceProperty, value);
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

    public IReadOnlyList<WaterPoint>? WaterPoints
    {
        get => GetValue(WaterPointsProperty);
        set => SetValue(WaterPointsProperty, value);
    }

    public WaterPoint? SelectedWaterPoint
    {
        get => GetValue(SelectedWaterPointProperty);
        set => SetValue(SelectedWaterPointProperty, value);
    }

    public IReadOnlyDictionary<WaterPoint, int>? WaterPointNumbers
    {
        get => GetValue(WaterPointNumbersProperty);
        set => SetValue(WaterPointNumbersProperty, value);
    }

    public IReadOnlyList<GeoPoint>? Route
    {
        get => GetValue(RouteProperty);
        set => SetValue(RouteProperty, value);
    }

    public IReadOnlyList<GeoPoint>? Overview
    {
        get => GetValue(OverviewProperty);
        set => SetValue(OverviewProperty, value);
    }

    /// <summary>The clock a tap waits for its second one by; a test moves it by hand.</summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    public bool IsNight
    {
        get => GetValue(IsNightProperty);
        set => SetValue(IsNightProperty, value);
    }

    public bool WheelZoomNeedsControl
    {
        get => GetValue(WheelZoomNeedsControlProperty);
        set => SetValue(WheelZoomNeedsControlProperty, value);
    }

    /// <summary>Invoked with a <see cref="MapViewChange"/> for every pan and zoom step.</summary>
    public ICommand? ViewChangedCommand
    {
        get => GetValue(ViewChangedCommandProperty);
        set => SetValue(ViewChangedCommandProperty, value);
    }

    /// <summary>
    /// Invoked with the <see cref="GeoPoint"/> under a tap or click that did not pan, once
    /// <see cref="DoubleTapWait"/> has passed without a second one.
    /// </summary>
    public ICommand? TappedCommand
    {
        get => GetValue(TappedCommandProperty);
        set => SetValue(TappedCommandProperty, value);
    }

    /// <summary>The position under <paramref name="screen"/>, or null before the map has a centre.</summary>
    public GeoPoint? ScreenToGeo(Point screen) =>
        Center is { } center ? MapDrawing.ToGeo(center, Zoom, Bounds.Size, screen, Rotation) : null;

    /// <summary>
    /// Each zoom level doubles the scale, so a pinch to twice the size is one level in, and one to
    /// half as much again a little over half a level: the map follows the fingers without steps.
    /// </summary>
    public static double PinchScaleToZoomDelta(double relativeScale) =>
        double.IsFinite(relativeScale) ? Math.Log2(Math.Max(relativeScale, 0.01)) : 0;

    /// <summary>
    /// How far two fingers have turned from <paramref name="startAngle"/> to <paramref name="angle"/>,
    /// both in degrees clockwise as a pinch reports them: the short way round, so a turn across
    /// 0°/360° is a small step and not nearly a whole turn back.
    /// </summary>
    public static double TwistBetween(double startAngle, double angle) => Math.IEEERemainder(angle - startAngle, 360);

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        base.Render(context);
        if (Center is not { } center)
        {
            return;
        }

        // Missing tiles are painted too, so the whole control stays hit-testable for a drag.
        _tiles.Use(TileSource);
        MapDrawing.Draw(context, _tiles, center, Zoom, Bounds.Size, Rotation, WaterPoints, SelectedWaterPoint, WaterPointNumbers, Route);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ForgetTap();
        _tiles.Clear();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);

        // Released at once rather than at the next render: a pack being replaced or removed must
        // not be held open by the tiles of the old one.
        if (change.Property == TileSourceProperty)
        {
            _tiles.Use(TileSource);
        }
        else if (change.Property == RouteProperty && IsLoaded)
        {
            // Once the card that opens with the route has taken its room from the map.
            Dispatcher.UIThread.Post(ShowRoute, DispatcherPriority.Loaded);
        }
        else if (change.Property == OverviewProperty && IsLoaded)
        {
            // Once the list that opens with it has taken its room from the map.
            Dispatcher.UIThread.Post(ShowOverview, DispatcherPriority.Loaded);
        }
        else if (change.Property == IsNightProperty)
        {
            _tiles.UseStyle(IsNight ? MapStyle.Night : MapStyle.Day);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        if (Center is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var position = e.GetPosition(this);
        _dragMoved = false;
        if (_pendingTap is { } first && Math.Abs(position.X - first.Screen.X) <= DoubleTapSlop && Math.Abs(position.Y - first.Screen.Y) <= DoubleTapSlop)
        {
            // The second of two taps: it zooms, and the first one was no tap of its own.
            ForgetTap();
            _zoomDragStart = position;
            _zoomDragStartZoom = Zoom;
        }
        else
        {
            // A press elsewhere, or another finger: what waited was a tap, and no finger zooms alone.
            SendTap();
            _zoomDragStart = null;
            _dragStart = position;
            _dragStartCenter = Center;
        }

        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        if (_zoomDragStart is { } anchor)
        {
            if (_pinchStartZoom is null)
            {
                ZoomWithOneFinger(anchor, e.GetPosition(this));
            }

            e.Handled = true;
            return;
        }

        if (_dragStart is not { } start || _dragStartCenter is not { } startCenter || _pinchStartZoom is not null)
        {
            return;
        }

        // The map moves with the hand, so the centre moves against it.
        var position = e.GetPosition(this);
        if (!_dragMoved && Math.Abs(position.X - start.X) < TapSlop && Math.Abs(position.Y - start.Y) < TapSlop)
        {
            return;
        }

        _dragMoved = true;
        var (x, y) = WebMercator.ToWorldPixel(startCenter, Zoom);
        var moved = MapDrawing.ToNorthUp(position - start, Rotation);
        Report(WebMercator.ToGeo(x - moved.X, y - moved.Y, Zoom), Zoom);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);
        if (_zoomDragStart is { } anchor)
        {
            // Two taps and no drag: one level closer, around the spot tapped.
            var doubleTapped = !_dragMoved && _pinchStartZoom is null;
            EndDrag(e.Pointer);
            if (doubleTapped)
            {
                ZoomAt(anchor, Math.Floor(Zoom) + 1, deadBand: 0);
            }

            e.Handled = true;
            return;
        }

        if (_dragStart is null)
        {
            return;
        }

        var position = e.GetPosition(this);
        var tapped = !_dragMoved && _pinchStartZoom is null ? ScreenToGeo(position) : null;
        EndDrag(e.Pointer);
        if (tapped is not null)
        {
            AwaitSecondTap(position, tapped);
        }

        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragStart = null;
        _dragStartCenter = null;
        _zoomDragStart = null;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerWheelChanged(e);

        // Shift turns: the wheel away from you turns the map clockwise, like a dial. By how far it
        // scrolled, not by event: a wheel notch is 1 and turns a step, while a touchpad sends many
        // small scrolls that turn the map smoothly. Some systems send Shift+scroll sideways.
        if ((e.KeyModifiers & KeyModifiers.Shift) != 0)
        {
            var scrolled = Math.Abs(e.Delta.Y) >= Math.Abs(e.Delta.X) ? e.Delta.Y : e.Delta.X;
            if (Math.Abs(scrolled) > 0)
            {
                TurnBy(scrolled * RotationStep);
                e.Handled = true;
            }

            return;
        }

        // A wheel notch is 1 and a whole level; a touchpad sends many small scrolls, each a small step.
        var step = Math.Clamp(e.Delta.Y, -1, 1);
        if (Math.Abs(step) <= 0)
        {
            return;
        }

        if (WheelZoomNeedsControl && (e.KeyModifiers & KeyModifiers.Control) == 0)
        {
            return;
        }

        ZoomAt(e.GetPosition(this), Zoom + step);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        var middle = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        switch (e.Key)
        {
            case Key.Left when shift:
                TurnBy(-RotationStep);
                break;
            case Key.Right when shift:
                TurnBy(RotationStep);
                break;
            case Key.Add or Key.OemPlus:
                ZoomAt(middle, Math.Floor(Zoom) + 1, deadBand: 0);
                break;
            case Key.Subtract or Key.OemMinus:
                ZoomAt(middle, Math.Ceiling(Zoom) - 1, deadBand: 0);
                break;
            case Key.Left:
                PanBy(-PanStep, 0);
                break;
            case Key.Right:
                PanBy(PanStep, 0);
                break;
            case Key.Up:
                PanBy(0, -PanStep);
                break;
            case Key.Down:
                PanBy(0, PanStep);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    // Moves the map to the closest zoom at which the whole route shows, with the pin at its start and
    // the chosen water point's marker and sign, clear of what lies over the map's edges.
    private void ShowRoute()
    {
        if (Route is { Count: > 1 } route)
        {
            ShowAll(route, RoutePointRoom, SelectedWaterPoint);
        }
    }

    // Moves the map to the closest zoom at which every place of the overview shows with its marker.
    private void ShowOverview()
    {
        if (Overview is { Count: > 1 } places)
        {
            ShowAll(places, OverviewPointRoom, target: null, stepless: true);
        }
    }

    // With stepless the zoom ends between two levels, as close as everything still fits.
    private void ShowAll(IReadOnlyList<GeoPoint> points, Thickness room, WaterPoint? target, bool stepless = false)
    {
        var size = Bounds.Size;
        var free = new Rect(size).Deflate(RouteInset);
        if (free.Width <= 0 || free.Height <= 0)
        {
            return;
        }

        // Where the middle of the map has to be for everything to show at this zoom; null when it does not fit.
        var from = points[0];
        GeoPoint? MiddleAt(double zoom)
        {
            List<Point> course = [.. points.Select(p => MapDrawing.ToScreen(from, zoom, size, p, Rotation))];
            var box = new Rect(
                new Point(course.Min(p => p.X), course.Min(p => p.Y)),
                new Point(course.Max(p => p.X), course.Max(p => p.Y))).Inflate(room);
            if (target is not null)
            {
                var at = MapDrawing.ToScreen(from, zoom, size, target.Position, Rotation);
                box = box.Union(WaterPointMarkers.Marker.For(target, WaterPointLayer.SelectedLevelAt(zoom), at, isSelected: true, bare: true).ClearOf(course).Bounds);
            }

            if (box.Width > free.Width || box.Height > free.Height)
            {
                return null;
            }

            var middle = new Point(size.Width / 2, size.Height / 2) + (box.Center - free.Center);
            return MapDrawing.ToGeo(from, zoom, size, middle, Rotation);
        }

        for (var zoom = RouteMaxZoom; zoom >= MapViewport.MinZoom; zoom--)
        {
            if (MiddleAt(zoom) is not { } middle)
            {
                continue;
            }

            // Halving the step between this level and the next: to an eighth of a level is close enough.
            double best = zoom;
            for (var step = 0.5; stepless && zoom < RouteMaxZoom && step >= 0.125; step /= 2)
            {
                if (MiddleAt(best + step) is { } closer)
                {
                    best += step;
                    middle = closer;
                }
            }

            Report(middle, best);
            return;
        }
    }

    // A tap waits for a second one; alone after DoubleTapWait, it is sent on.
    private void AwaitSecondTap(Point screen, GeoPoint geo)
    {
        ForgetTap();
        _pendingTap = (screen, geo);

        // The timer may fire off the UI thread. A tap sent or forgotten since then has moved the
        // count on, so a late call does nothing.
        var run = _tapRun;
        _tapWait = Clock.CreateTimer(
            _ => Dispatcher.UIThread.Post(() =>
            {
                if (run == _tapRun)
                {
                    SendTap();
                }
            }),
            null,
            DoubleTapWait,
            Timeout.InfiniteTimeSpan);
    }

    private void SendTap()
    {
        var tapped = _pendingTap?.Geo;
        ForgetTap();
        if (tapped is not null && TappedCommand?.CanExecute(tapped) == true)
        {
            TappedCommand.Execute(tapped);
        }
    }

    private void ForgetTap()
    {
        _tapRun++;
        _pendingTap = null;
        _tapWait?.Dispose();
        _tapWait = null;
    }

    // The second tap stays down and drags: down for closer, up for further, around where it went down.
    private void ZoomWithOneFinger(Point anchor, Point position)
    {
        var dragged = position.Y - anchor.Y;
        if (!_dragMoved && Math.Abs(dragged) < TapSlop)
        {
            return;
        }

        _dragMoved = true;
        ZoomAt(anchor, _zoomDragStartZoom + (dragged / DragPerZoomLevel));
    }

    private void PanBy(double dx, double dy)
    {
        if (Center is not { } center)
        {
            return;
        }

        // An arrow moves the map the way it points on screen, however the map is turned.
        var (x, y) = WebMercator.ToWorldPixel(center, Zoom);
        var moved = MapDrawing.ToNorthUp(new Vector(dx, dy), Rotation);
        Report(WebMercator.ToGeo(x + moved.X, y + moved.Y, Zoom), Zoom);
    }

    private void TurnBy(double degrees)
    {
        if (Center is { } center)
        {
            Report(center, Zoom, Rotation + degrees);
        }
    }

    private void OnPinch(object? sender, PinchEventArgs e)
    {
        if (_pinchStartZoom is null)
        {
            // Two fingers: neither is a tap, and the pinch zooms, not the one finger.
            ForgetTap();
            _zoomDragStart = null;
            _pinchStartZoom = Zoom;
            _pinchStartRotation = Rotation;
            _pinchStartAngle = e.Angle;
        }

        // Avalonia gives the origin in this control's pixels, halfway between the fingers.
        ZoomAt(e.ScaleOrigin, _pinchStartZoom.Value + PinchScaleToZoomDelta(e.Scale));

        // The map turns once the fingers have clearly twisted, and from there on follows them, without
        // a jump by the slop it took to get going.
        var twist = TwistBetween(_pinchStartAngle ?? e.Angle, e.Angle);
        if (!_twisting && Math.Abs(twist) >= TwistSlop)
        {
            _twisting = true;
            _pinchStartAngle = e.Angle;
            _pinchStartRotation = Rotation;
            twist = 0;
        }

        if (_twisting && Center is { } center)
        {
            Report(center, Zoom, _pinchStartRotation + twist);
        }

        e.Handled = true;
    }

    private void OnPinchEnded(object? sender, PinchEndedEventArgs e)
    {
        _pinchStartZoom = null;
        _pinchStartAngle = null;
        _twisting = false;
    }

    private void EndDrag(IPointer pointer)
    {
        _dragStart = null;
        _dragStartCenter = null;
        _zoomDragStart = null;
        pointer.Capture(null);
    }

    // Zooms while keeping the spot under the pointer where it is on screen. A change within the dead
    // band is a finger's tremble and dropped; a key or two taps ask for a level and get it from however close.
    private void ZoomAt(Point screen, double zoom, double deadBand = 0.001)
    {
        // Held to the limits here, so the spot under the fingers stays put at the closest and furthest zoom too.
        zoom = Math.Clamp(zoom, MapViewport.MinZoom, MapViewport.MaxZoom);
        if (Center is not { } center || Math.Abs(zoom - Zoom) <= deadBand)
        {
            return;
        }

        var (centerX, centerY) = WebMercator.ToWorldPixel(center, Zoom);
        var (dx, dy) = MapDrawing.ToNorthUp(new Vector(screen.X - (Bounds.Width / 2), screen.Y - (Bounds.Height / 2)), Rotation);
        var anchor = WebMercator.ToGeo(centerX + dx, centerY + dy, Zoom);
        var (anchorX, anchorY) = WebMercator.ToWorldPixel(anchor, zoom);
        Report(WebMercator.ToGeo(anchorX - dx, anchorY - dy, zoom), zoom);
    }

    // A pan or zoom leaves the turn as it is: the rotation is null unless the hand turned the map.
    private void Report(GeoPoint center, double zoom, double? rotation = null)
    {
        var change = new MapViewChange(center, zoom, rotation);
        if (ViewChangedCommand?.CanExecute(change) == true)
        {
            ViewChangedCommand.Execute(change);
        }
    }
}
