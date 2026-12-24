using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace FwAssist.Ui.Controls;

/// <summary>One <see cref="ScrollViewer"/>'s pull past its end; see <see cref="EdgeBounce"/>.</summary>
internal sealed class EdgeBounceTracker
{
    // What a finger may wander before a pull from rest counts, as Avalonia's own scroll gesture has it.
    private const double Slop = 10;

    // How far back the finger's way is kept for its speed, in ms, and the fastest swipe taken from it.
    private const double TrailMs = 100;
    private const double MaxSwipe = 8000;

    // A fling tells how far it would have gone this frame, not how fast it is.
    private const double FramesPerSecond = 60;

    private readonly ScrollViewer _scroller;
    private readonly TranslateTransform _shift = new();

    // Where the finger was in the last tenth of a second, for the speed it is let go at.
    private readonly Queue<(double Ms, double Y)> _trail = new();

    private IPointer? _touch;
    private Point _pressed;
    private double _lastY;

    // The finger is ours: the pull began at rest, or caught the content on its way back.
    private bool _dragging;

    // Avalonia's gesture is scrolling for this finger, so it tells what is left over.
    private bool _gestureScrolls;

    // How far the finger has pulled past the end, and how far the content shows that.
    private double _pull;
    private double _shown;
    private double _velocity;
    private bool _returning;

    // Running on after a swipe that was ours, in dp per second.
    private bool _coasting;
    private double _coast;
    private bool _frames;
    private TimeSpan? _lastFrame;
    private Control? _shifted;

    public EdgeBounceTracker(ScrollViewer scroller)
    {
        _scroller = scroller;
        scroller.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        scroller.AddHandler(InputElement.PointerMovedEvent, OnMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        scroller.AddHandler(InputElement.PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        scroller.AddHandler(InputElement.PointerCaptureLostEvent, OnCaptureLost, RoutingStrategies.Direct | RoutingStrategies.Bubble, handledEventsToo: true);
        scroller.AddHandler(InputElement.ScrollGestureEvent, OnScrollGesture, RoutingStrategies.Bubble, handledEventsToo: true);
        scroller.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, OnInertiaStarting, RoutingStrategies.Bubble, handledEventsToo: true);
        scroller.AddHandler(InputElement.ScrollGestureEndedEvent, OnScrollGestureEnded, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    public double Shown => _shown;

    private double MaxOffset => Math.Max(0, _scroller.Extent.Height - _scroller.Viewport.Height);

    private bool IsPulled => Math.Sign(_pull) != 0;

    private bool IsShown => Math.Sign(_shown) != 0;

    private bool Scrolls => _scroller.Extent.Height > _scroller.Viewport.Height + 0.5;

    public void Detach()
    {
        _scroller.RemoveHandler(InputElement.PointerPressedEvent, OnPressed);
        _scroller.RemoveHandler(InputElement.PointerMovedEvent, OnMoved);
        _scroller.RemoveHandler(InputElement.PointerReleasedEvent, OnReleased);
        _scroller.RemoveHandler(InputElement.PointerCaptureLostEvent, OnCaptureLost);
        _scroller.RemoveHandler(InputElement.ScrollGestureEvent, OnScrollGesture);
        _scroller.RemoveHandler(InputElement.ScrollGestureInertiaStartingEvent, OnInertiaStarting);
        _scroller.RemoveHandler(InputElement.ScrollGestureEndedEvent, OnScrollGestureEnded);
        _touch = null;
        _dragging = false;
        _returning = false;
        _coasting = false;
        _trail.Clear();
        _pull = 0;
        Show(0);
    }

    public void Advance(TimeSpan elapsed)
    {
        if (_coasting)
        {
            RunOn(elapsed);
            return;
        }

        if (!_returning)
        {
            return;
        }

        (var shown, _velocity) = RubberBand.Settle(_shown, _velocity, elapsed);
        if (RubberBand.IsAtRest(shown, _velocity))
        {
            _returning = false;
            _velocity = 0;
            shown = 0;
        }

        Show(shown);
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Pointer.Type is not (PointerType.Touch or PointerType.Pen) || _dragging)
        {
            return;
        }

        _touch = e.Pointer;
        _pressed = e.GetPosition(_scroller);
        _lastY = _pressed.Y;
        _gestureScrolls = false;
        _dragging = false;

        _trail.Clear();
        Remember(e, _pressed.Y);

        // A finger that lands while the content is on its way back holds it where it is.
        _coasting = false;
        _returning = false;
        _velocity = 0;
        _pull = RubberBand.Pull(_shown, _scroller.Viewport.Height);
        if (IsShown)
        {
            Take(e.Pointer);
        }
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _touch))
        {
            return;
        }

        var position = e.GetPosition(_scroller);
        var moved = _lastY - position.Y;
        _lastY = position.Y;
        Remember(e, position.Y);

        if (_dragging)
        {
            Drag(moved);
            e.Handled = true;
            return;
        }

        // The scroll gesture, a text field or a list within has the finger already.
        if (_gestureScrolls || e.Handled || !Scrolls)
        {
            return;
        }

        var travelled = _pressed - position;
        if (Math.Abs(travelled.Y) <= Slop || Math.Abs(travelled.X) > Math.Abs(travelled.Y))
        {
            return;
        }

        var away = travelled.Y < 0 ? _scroller.Offset.Y <= 0 : _scroller.Offset.Y >= MaxOffset;
        if (!away)
        {
            return;
        }

        // Taking the finger ends the press of a button under it, as a scroll does.
        Take(e.Pointer);
        Drag(travelled.Y - (Math.Sign(travelled.Y) * Slop));
        e.Handled = true;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (ReferenceEquals(e.Pointer, _touch))
        {
            // Avalonia's gesture lets a list run on by itself. A swipe that was ours has to be finished here.
            LetGo(_dragging ? Speed(e) : 0);
        }
    }

    private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        // Only once the finger was ours: Avalonia's gesture takes it from a button by the same event.
        if (ReferenceEquals(e.Pointer, _touch) && _dragging)
        {
            LetGo();
        }
    }

    private void OnScrollGesture(object? sender, ScrollGestureEventArgs e)
    {
        if (_dragging || !Scrolls)
        {
            return;
        }

        if (_touch is null)
        {
            Fling(e);
            return;
        }

        _gestureScrolls = true;
        if (IsPulled)
        {
            // The gesture has scrolled the list by what was meant to ease the pull.
            var edge = _pull < 0 ? 0 : MaxOffset;
            var pull = _pull + e.Delta.Y;
            if (Math.Sign(pull) == Math.Sign(_pull))
            {
                ScrollTo(edge);
                Pulled(pull);
            }
            else
            {
                ScrollTo(edge + pull);
                Pulled(0);
            }

            e.Handled = true;
        }
        else if (!e.Handled && IsAway(e.Delta.Y))
        {
            // Handled, so the gesture keeps the finger and no list around this one scrolls on.
            Pulled(e.Delta.Y);
            e.Handled = true;
        }
    }

    private void Fling(ScrollGestureEventArgs e)
    {
        if (_returning || IsShown)
        {
            // Let go past the end: the way back is the spring's, not the fling's.
            e.Handled = true;
            e.ShouldEndScrollGesture = true;
        }
        else if (!e.Handled && IsAway(e.Delta.Y))
        {
            e.Handled = true;
            e.ShouldEndScrollGesture = true;
            Return(Math.Clamp(e.Delta.Y * FramesPerSecond, -RubberBand.MaxFling, RubberBand.MaxFling));
        }
    }

    // The finger has left the glass while the gesture had it: no release reaches this control then.
    private void OnInertiaStarting(object? sender, ScrollGestureInertiaStartingEventArgs e)
    {
        if (!_dragging)
        {
            LetGo();
        }
    }

    private void OnScrollGestureEnded(object? sender, ScrollGestureEndedEventArgs e)
    {
        // The gesture ends without a release when something else takes the finger.
        if (_touch is not null && _gestureScrolls && !_dragging)
        {
            LetGo();
        }
    }

    private bool IsAway(double delta) =>
        delta < 0 ? _scroller.Offset.Y <= 0 : delta > 0 && _scroller.Offset.Y >= MaxOffset;

    private void Take(IPointer pointer)
    {
        _dragging = true;
        pointer.Capture(_scroller);
    }

    private void Drag(double moved)
    {
        if (IsPulled)
        {
            var pull = _pull + moved;
            if (Math.Sign(pull) == Math.Sign(_pull))
            {
                Pulled(pull);
                return;
            }

            // Back over the end: the rest of the way scrolls the list.
            Pulled(0);
            moved = pull;
        }

        var wanted = _scroller.Offset.Y + moved;
        var offset = Math.Clamp(wanted, 0, MaxOffset);
        ScrollTo(offset);
        Pulled(wanted - offset);
    }

    private void Pulled(double pull)
    {
        _pull = pull;
        Show(RubberBand.Stretch(pull, _scroller.Viewport.Height));
    }

    private void ScrollTo(double y) =>
        _scroller.SetCurrentValue(ScrollViewer.OffsetProperty, _scroller.Offset.WithY(Math.Clamp(y, 0, MaxOffset)));

    private void LetGo(double velocity = 0)
    {
        _touch = null;
        _dragging = false;
        _gestureScrolls = false;
        _pull = 0;
        _trail.Clear();
        if (IsShown)
        {
            Return(0);
        }
        else if (Scrolls && !RubberBand.HasRunOut(velocity))
        {
            _coasting = true;
            _coast = Math.Clamp(velocity, -MaxSwipe, MaxSwipe);
            Animate();
        }
    }

    private double Now(PointerEventArgs e) =>
        EdgeBounce.GetTime(_scroller) is { } time
            ? time.GetTimestamp() * 1000.0 / time.TimestampFrequency
            : e.Timestamp;

    private void Remember(PointerEventArgs e, double y)
    {
        var now = Now(e);
        _trail.Enqueue((now, y));
        while (_trail.Count > 1 && now - _trail.Peek().Ms > TrailMs)
        {
            _trail.Dequeue();
        }
    }

    // The speed of the list under the finger as it leaves, in dp per second. A finger that rested
    // before it left gives none.
    private double Speed(PointerEventArgs e)
    {
        if (_trail.Count < 2)
        {
            return 0;
        }

        var (lastMs, lastY) = _trail.Last();
        var (firstMs, firstY) = _trail.Peek();
        var span = lastMs - firstMs;
        return Now(e) - lastMs > TrailMs || span < 1 ? 0 : (firstY - lastY) * 1000 / span;
    }

    private void RunOn(TimeSpan elapsed)
    {
        (var distance, _coast) = RubberBand.Coast(_coast, elapsed);
        var wanted = _scroller.Offset.Y + distance;
        var offset = Math.Clamp(wanted, 0, MaxOffset);
        ScrollTo(offset);
        if (Math.Abs(wanted - offset) > 0.01)
        {
            // It has reached the end with speed left: that runs out past it.
            _coasting = false;
            Return(Math.Clamp(_coast, -RubberBand.MaxFling, RubberBand.MaxFling));
        }
        else if (RubberBand.HasRunOut(_coast))
        {
            _coasting = false;
        }
    }

    private void Return(double velocity)
    {
        _velocity = velocity;
        _returning = true;
        Animate();
    }

    private void Animate()
    {
        _lastFrame = null;
        if (!_frames)
        {
            _frames = true;
            RequestFrame();
        }
    }

    private void RequestFrame()
    {
        if (EdgeBounce.GetTime(_scroller) is not null)
        {
            // Whoever set the clock moves the list on, with EdgeBounce.Advance.
            _frames = false;
        }
        else if (TopLevel.GetTopLevel(_scroller) is { } top)
        {
            top.RequestAnimationFrame(OnFrame);
        }
        else
        {
            // Off the screen there is no frame to come back in.
            _frames = false;
            _returning = false;
            _coasting = false;
            _velocity = 0;
            Show(0);
        }
    }

    private void OnFrame(TimeSpan now)
    {
        if (!_returning && !_coasting)
        {
            _frames = false;
            return;
        }

        // Time comes from the frame's clock: a frame that is late moves the content further.
        Advance(_lastFrame is { } last ? now - last : TimeSpan.Zero);
        _lastFrame = now;
        RequestFrame();
    }

    private void Show(double shown)
    {
        _shown = shown;
        if (!IsShown)
        {
            if (_shifted is not null && ReferenceEquals(_shifted.RenderTransform, _shift))
            {
                _shifted.ClearValue(Visual.RenderTransformProperty);
            }

            _shifted = null;
            return;
        }

        // Content that has a transform of its own keeps it and does not move.
        if (_shifted is null && _scroller.Content is Control { RenderTransform: null } content)
        {
            _shifted = content;
            content.RenderTransform = _shift;
        }

        _shift.Y = -shown;
    }
}
