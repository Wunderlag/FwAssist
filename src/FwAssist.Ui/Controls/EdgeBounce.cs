using Avalonia;
using Avalonia.Controls;

namespace FwAssist.Ui.Controls;

/// <summary>
/// Lets a list that scrolls up and down be pulled past its top or bottom with a finger, following
/// less the further it is pulled, and brings it back when let go: the way a list ends on an
/// iPhone. A fling that reaches the end runs out the same way, and a swipe that began past the
/// end runs on like any other. The theme switches it on for every
/// <see cref="ScrollViewer"/> of a shell with the class <c>edge-bounce</c>, and off again where
/// animations are removed.
/// <para>
/// Avalonia's scroll gesture stops dead at the end and does not start at all for a pull away
/// from it, so this follows the finger itself in that case and takes what the gesture has left
/// over in the other.
/// </para>
/// </summary>
public static class EdgeBounce
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<ScrollViewer, bool>("IsEnabled", typeof(EdgeBounce));

    /// <summary>
    /// The clock a swipe's speed is taken from. Without one it is the time each move of the finger
    /// carries, which is the better one, and the list moves with the frames of the screen. A test
    /// sets its own, and then nothing moves until it calls <see cref="Advance"/>: the frames of a
    /// test run come when the machine has time for them.
    /// </summary>
    public static readonly AttachedProperty<TimeProvider?> TimeProperty =
        AvaloniaProperty.RegisterAttached<ScrollViewer, TimeProvider?>("Time", typeof(EdgeBounce));

    private static readonly AttachedProperty<EdgeBounceTracker?> TrackerProperty =
        AvaloniaProperty.RegisterAttached<ScrollViewer, EdgeBounceTracker?>("Tracker", typeof(EdgeBounce));

    static EdgeBounce()
    {
        IsEnabledProperty.Changed.AddClassHandler<ScrollViewer>(OnIsEnabledChanged);
    }

    public static bool GetIsEnabled(ScrollViewer scroller)
    {
        ArgumentNullException.ThrowIfNull(scroller);
        return scroller.GetValue(IsEnabledProperty);
    }

    public static void SetIsEnabled(ScrollViewer scroller, bool value)
    {
        ArgumentNullException.ThrowIfNull(scroller);
        scroller.SetValue(IsEnabledProperty, value);
    }

    public static TimeProvider? GetTime(ScrollViewer scroller)
    {
        ArgumentNullException.ThrowIfNull(scroller);
        return scroller.GetValue(TimeProperty);
    }

    public static void SetTime(ScrollViewer scroller, TimeProvider? value)
    {
        ArgumentNullException.ThrowIfNull(scroller);
        scroller.SetValue(TimeProperty, value);
    }

    /// <summary>
    /// How far the content of <paramref name="scroller"/> stands past its end right now, in dp:
    /// below zero past the top, above zero past the bottom.
    /// </summary>
    public static double GetShown(ScrollViewer scroller)
    {
        ArgumentNullException.ThrowIfNull(scroller);
        return scroller.GetValue(TrackerProperty)?.Shown ?? 0;
    }

    /// <summary>
    /// Moves the content of <paramref name="scroller"/> on by <paramref name="elapsed"/>, on its
    /// way back or running on after a swipe. The frame clock does this; a test does it by hand.
    /// </summary>
    public static void Advance(ScrollViewer scroller, TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(scroller);
        scroller.GetValue(TrackerProperty)?.Advance(elapsed);
    }

    private static void OnIsEnabledChanged(ScrollViewer scroller, AvaloniaPropertyChangedEventArgs e)
    {
        scroller.GetValue(TrackerProperty)?.Detach();
        scroller.SetValue(TrackerProperty, e.NewValue is true ? new EdgeBounceTracker(scroller) : null);
    }
}
