using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using FwAssist.Composition;
using FwAssist.Testing;
using FwAssist.Ui.Controls;
using FwAssist.Ui.Views;

namespace FwAssist.Acceptance.Tests;

// On an iPhone a list gives when it is pulled past its end and comes back when let go. The web
// app is for the iPhone, so its lists do the same; Android's keep ending the way they did.
public class EdgeBounceTests
{
    private const double Height = 600;

    private sealed class Page
    {
        public Page()
        {
            Button = new Button { Content = "START", Height = 300, HorizontalAlignment = HorizontalAlignment.Stretch };
            Button.Click += (_, _) => Clicks++;
            Content = new StackPanel { Children = { Button, new Border { Height = 2000 } } };
            Scroller = new ScrollViewer { Content = Content };
            EdgeBounce.SetIsEnabled(Scroller, true);
            Window = new Window { Content = Scroller, Width = 400, Height = Height };
            Window.Show();
            PhoneRender.Settle();
        }

        public Window Window { get; }

        public ScrollViewer Scroller { get; }

        public StackPanel Content { get; }

        public Button Button { get; }

        public int Clicks { get; private set; }

        public double Shown => EdgeBounce.GetShown(Scroller);

        public double Bottom => Scroller.Extent.Height - Scroller.Viewport.Height;

        // A finger put down at fromY and drawn to toY, a few dp at a time. It stays on the glass.
        public IHeadlessTouchPointer Drag(double fromY, double toY)
        {
            var finger = Window.TouchBegin(new Point(200, fromY));
            Move(finger, fromY, toY);
            return finger;
        }

        public void Move(IHeadlessTouchPointer finger, double fromY, double toY)
        {
            var steps = (int)Math.Ceiling(Math.Abs(toY - fromY) / 5);
            for (var step = 1; step <= steps; step++)
            {
                Window.TouchMove(finger, new Point(200, fromY + ((toY - fromY) * step / steps)));
            }

            PhoneRender.Settle();
        }

        public void Lift(IHeadlessTouchPointer finger, double y)
        {
            Window.TouchEnd(finger, new Point(200, y));
            PhoneRender.Settle();
        }
    }

    [Fact]
    public void The_list_follows_a_pull_less_the_further_it_goes_and_never_by_a_whole_page()
    {
        var first = RubberBand.Stretch(100, Height);
        var second = RubberBand.Stretch(200, Height) - first;

        Assert.InRange(first, 1, 99);
        Assert.InRange(second, 1, first - 1);
        Assert.InRange(RubberBand.Stretch(1_000_000, Height), Height / 2, Height);
        Assert.Equal(-first, RubberBand.Stretch(-100, Height), precision: 6);
    }

    [Fact]
    public void A_list_caught_on_its_way_back_is_held_where_it_stands()
    {
        var shown = RubberBand.Stretch(-180, Height);

        Assert.Equal(-180, RubberBand.Pull(shown, Height), precision: 6);
    }

    [Fact]
    public void A_list_let_go_is_back_within_a_second_however_late_the_frames_come()
    {
        var (inOne, _) = RubberBand.Settle(80, 0, TimeSpan.FromSeconds(1));

        var shown = 80.0;
        var velocity = 0.0;
        for (var frame = 0; frame < 60; frame++)
        {
            (shown, velocity) = RubberBand.Settle(shown, velocity, TimeSpan.FromSeconds(1.0 / 60));
        }

        Assert.InRange(inOne, 0, 0.5);
        Assert.Equal(inOne, shown, precision: 6);
    }

    [Fact]
    public void A_fling_carries_the_list_past_its_end_before_it_comes_back()
    {
        var (shown, velocity) = RubberBand.Settle(0, 1200, TimeSpan.FromMilliseconds(50));

        Assert.InRange(shown, 10, 60);
        Assert.False(RubberBand.IsAtRest(shown, velocity));
    }

    [AvaloniaFact]
    public void A_list_at_its_top_is_pulled_down_and_comes_back_when_let_go()
    {
        var page = new Page();

        var finger = page.Drag(300, 500);

        Assert.InRange(page.Shown, -190, -20);
        Assert.Equal(0, page.Scroller.Offset.Y, precision: 3);
        var shift = Assert.IsType<TranslateTransform>(page.Content.RenderTransform);
        Assert.Equal(-page.Shown, shift.Y, precision: 3);

        page.Lift(finger, 500);
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromMilliseconds(100));
        Assert.InRange(page.Shown, -100, -1);

        EdgeBounce.Advance(page.Scroller, TimeSpan.FromSeconds(1));
        Assert.Equal(0, page.Shown, precision: 3);
        Assert.Null(page.Content.RenderTransform);
    }

    [AvaloniaFact]
    public void A_list_scrolled_to_its_bottom_gives_to_the_same_finger()
    {
        var page = new Page();
        page.Scroller.Offset = new Vector(0, page.Bottom - 50);
        PhoneRender.Settle();

        var finger = page.Drag(500, 200);

        Assert.Equal(page.Bottom, page.Scroller.Offset.Y, precision: 3);
        Assert.InRange(page.Shown, 20, 250);

        page.Lift(finger, 200);
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromSeconds(1));
        Assert.Equal(0, page.Shown, precision: 3);
    }

    [AvaloniaFact]
    public void A_pull_taken_back_scrolls_the_list_again()
    {
        var page = new Page();

        var finger = page.Drag(300, 400);
        page.Move(finger, 400, 200);

        Assert.Equal(0, page.Shown, precision: 3);
        Assert.InRange(page.Scroller.Offset.Y, 50, 150);
        page.Lift(finger, 200);
    }

    [AvaloniaFact]
    public void A_finger_that_lands_on_a_list_coming_back_holds_it()
    {
        var page = new Page();
        page.Lift(page.Drag(300, 500), 500);
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromMilliseconds(50));

        // Read after the finger is down: a frame of the real clock may have come before it.
        var finger = page.Window.TouchBegin(new Point(200, 300));
        var caught = page.Shown;
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromSeconds(1));

        Assert.InRange(caught, -150, -5);
        Assert.Equal(caught, page.Shown, precision: 3);
        page.Lift(finger, 300);
    }

    [AvaloniaFact]
    public void A_pull_that_begins_on_a_button_does_not_press_it()
    {
        var page = new Page();

        page.Lift(page.Drag(24, 200), 200);

        Assert.Equal(0, page.Clicks);
    }

    [AvaloniaFact]
    public void A_tap_on_a_button_still_presses_it()
    {
        var page = new Page();

        page.Lift(page.Window.TouchBegin(new Point(200, 24)), 24);

        Assert.Equal(1, page.Clicks);
    }

    [AvaloniaFact]
    public void A_fling_that_reaches_the_end_runs_out_past_it()
    {
        var page = new Page();
        page.Scroller.Offset = new Vector(0, page.Bottom);
        PhoneRender.Settle();

        // What Avalonia's scroll gesture sends each frame after the finger has left.
        var fling = new ScrollGestureEventArgs(ScrollGestureEventArgs.GetNextFreeId(), new Vector(0, 20));
        page.Content.RaiseEvent(fling);
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromMilliseconds(50));

        Assert.True(fling.ShouldEndScrollGesture);
        Assert.InRange(page.Shown, 10, 60);

        EdgeBounce.Advance(page.Scroller, TimeSpan.FromSeconds(2));
        Assert.Equal(0, page.Shown, precision: 3);
    }

    // A finger drawn from fromY to toY in a tenth of a second and lifted: a swipe.
    private static void Swipe(Page page, FakeTimeProvider time, double fromY, double toY)
    {
        var finger = page.Window.TouchBegin(new Point(200, fromY));
        for (var step = 1; step <= 10; step++)
        {
            time.Advance(TimeSpan.FromMilliseconds(10));
            page.Window.TouchMove(finger, new Point(200, fromY + ((toY - fromY) * step / 10)));
        }

        page.Lift(finger, toY);
    }

    // Found on an iPhone: a fast scroll to the end, and the swipe back that lands while the list
    // is still coming back from past it, moved the list only as far as the finger went.
    [AvaloniaFact]
    public void A_swipe_back_that_lands_while_the_list_comes_back_runs_on_after_the_finger_lifts()
    {
        var page = new Page();
        var time = new FakeTimeProvider();
        EdgeBounce.SetTime(page.Scroller, time);
        page.Scroller.Offset = new Vector(0, page.Bottom);
        PhoneRender.Settle();
        page.Content.RaiseEvent(new ScrollGestureEventArgs(ScrollGestureEventArgs.GetNextFreeId(), new Vector(0, 20)));
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromMilliseconds(50));
        Assert.InRange(page.Shown, 10, 60);

        Swipe(page, time, 200, 400);

        var lifted = page.Scroller.Offset.Y;
        Assert.Equal(0, page.Shown, precision: 3);
        Assert.InRange(lifted, page.Bottom - 200, page.Bottom - 100);

        EdgeBounce.Advance(page.Scroller, TimeSpan.FromMilliseconds(100));
        var soon = page.Scroller.Offset.Y;
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromSeconds(3));

        Assert.InRange(soon, lifted - 400, lifted - 50);
        Assert.InRange(page.Scroller.Offset.Y, lifted - 1200, soon - 100);
    }

    [AvaloniaFact]
    public void A_swipe_that_began_past_the_end_and_reaches_the_other_end_runs_out_past_it()
    {
        var page = new Page();
        var time = new FakeTimeProvider();
        EdgeBounce.SetTime(page.Scroller, time);
        page.Scroller.Offset = new Vector(0, 150);
        PhoneRender.Settle();
        page.Content.RaiseEvent(new ScrollGestureEventArgs(ScrollGestureEventArgs.GetNextFreeId(), new Vector(0, -200)));
        PhoneRender.Settle();
        page.Content.RaiseEvent(new ScrollGestureEventArgs(ScrollGestureEventArgs.GetNextFreeId(), new Vector(0, -20)));
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromMilliseconds(50));
        Assert.InRange(page.Shown, -60, -10);

        // Down the list a little, then the swipe back up to the top, both with the list caught.
        Swipe(page, time, 400, 250);
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromMilliseconds(20));
        Swipe(page, time, 200, 400);
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromMilliseconds(300));

        Assert.Equal(0, page.Scroller.Offset.Y, precision: 3);
        Assert.InRange(page.Shown, -80, -1);

        EdgeBounce.Advance(page.Scroller, TimeSpan.FromSeconds(2));
        Assert.Equal(0, page.Shown, precision: 3);
    }

    [AvaloniaFact]
    public void A_finger_that_rests_before_it_lifts_leaves_the_list_where_it_is()
    {
        var page = new Page();
        var time = new FakeTimeProvider();
        EdgeBounce.SetTime(page.Scroller, time);
        page.Lift(page.Drag(300, 500), 500);
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromMilliseconds(50));

        var finger = page.Window.TouchBegin(new Point(200, 500));
        for (var step = 1; step <= 10; step++)
        {
            time.Advance(TimeSpan.FromMilliseconds(10));
            page.Window.TouchMove(finger, new Point(200, 500 - (step * 30.0)));
        }

        time.Advance(TimeSpan.FromMilliseconds(400));
        page.Lift(finger, 200);
        var lifted = page.Scroller.Offset.Y;
        EdgeBounce.Advance(page.Scroller, TimeSpan.FromSeconds(1));

        Assert.InRange(lifted, 50, 300);
        Assert.Equal(lifted, page.Scroller.Offset.Y, precision: 3);
    }

    [Fact]
    public void A_list_let_go_runs_on_about_half_as_far_as_it_moved_in_a_second()
    {
        var (distance, velocity) = RubberBand.Coast(1000, TimeSpan.FromSeconds(5));
        var (first, _) = RubberBand.Coast(1000, TimeSpan.FromMilliseconds(100));

        Assert.InRange(distance, 450, 550);
        Assert.InRange(first, 80, 100);
        Assert.True(RubberBand.HasRunOut(velocity));
    }

    [AvaloniaFact]
    public void A_page_that_fits_does_not_move()
    {
        var scroller = new ScrollViewer { Content = new Border { Height = 100 } };
        EdgeBounce.SetIsEnabled(scroller, true);
        var window = new Window { Content = scroller, Width = 400, Height = Height };
        window.Show();
        PhoneRender.Settle();

        var finger = window.TouchBegin(new Point(200, 300));
        window.TouchMove(finger, new Point(200, 400));
        window.TouchMove(finger, new Point(200, 500));

        Assert.Equal(0, EdgeBounce.GetShown(scroller), precision: 3);
        window.TouchEnd(finger, new Point(200, 500));
    }

    private static List<bool> ListsOnEveryPage(PhoneRender phone)
    {
        var lists = new List<bool>();
        void Collect() => lists.AddRange(
            phone.Window.GetVisualDescendants().OfType<ScrollViewer>()
                .Where(s => s.TemplatedParent is null)
                .Select(EdgeBounce.GetIsEnabled));

        Collect();
        foreach (var module in CompositionRoot.Modules)
        {
            phone.Shell.Open(module.Id);
            PhoneRender.Settle();
            Collect();
        }

        return lists;
    }

    private static void GiveAtTheEnds(PhoneRender phone)
    {
        // What App does for a head that sets BounceAtListEnds.
        phone.Window.GetVisualDescendants().OfType<ShellView>().Single().Classes.Set("edge-bounce", true);
        PhoneRender.Settle();
    }

    [AvaloniaFact]
    public void On_the_web_app_every_list_gives_at_its_ends()
    {
        var phone = new PhoneRender();
        GiveAtTheEnds(phone);

        var lists = ListsOnEveryPage(phone);

        Assert.True(lists.Count > CompositionRoot.Modules.Count / 2, $"Only {lists.Count} lists found.");
        Assert.DoesNotContain(false, lists);
    }

    [AvaloniaFact]
    public void On_Android_no_list_does()
    {
        var phone = new PhoneRender();

        Assert.DoesNotContain(true, ListsOnEveryPage(phone));
    }

    [AvaloniaFact]
    public void With_animations_removed_no_list_does()
    {
        var phone = new PhoneRender();
        GiveAtTheEnds(phone);
        phone.Shell.ReduceMotion = true;
        PhoneRender.Settle();

        Assert.DoesNotContain(true, ListsOnEveryPage(phone));
    }
}
