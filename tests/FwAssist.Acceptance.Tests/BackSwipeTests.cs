using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FwAssist.Helpers.Hydranten;
using FwAssist.Helpers.Stoppuhr;
using FwAssist.Ui.Views;

namespace FwAssist.Acceptance.Tests;

// The browser head's Back: a swipe from the left edge, as an iPhone has it in every app. The page
// follows the finger and shows where Back leads. The Android head never turns it on.
public class BackSwipeTests
{
    private const double Y = 500;

    [AvaloniaFact]
    public void A_swipe_from_the_left_edge_past_the_middle_goes_back_to_the_overview()
    {
        var phone = PhoneWithBackSwipe(StoppuhrModule.HelperId);

        Swipe(phone, new Point(8, Y), new Point(300, Y));

        Assert.True(phone.Shell.IsHome);
        AssertAtRest(phone);
    }

    [AvaloniaFact]
    public void A_swipe_let_go_before_the_middle_stays_on_the_page()
    {
        var phone = PhoneWithBackSwipe(StoppuhrModule.HelperId);

        // 112 dp in 800 ms: slow, and short of the middle.
        SwipeInTime(phone, [new Point(8, Y), new Point(40, Y), new Point(80, Y), new Point(120, Y)], stepMs: 200);

        Assert.False(phone.Shell.IsHome);
        AssertAtRest(phone);
    }

    [AvaloniaFact]
    public void A_flick_to_the_right_goes_back_though_it_ends_before_the_middle()
    {
        var phone = PhoneWithBackSwipe(StoppuhrModule.HelperId);

        // The same way in 48 ms.
        SwipeInTime(phone, [new Point(8, Y), new Point(40, Y), new Point(80, Y), new Point(120, Y)], stepMs: 12);

        Assert.True(phone.Shell.IsHome);
        AssertAtRest(phone);
    }

    [AvaloniaFact]
    public void A_fast_pull_that_comes_to_rest_before_the_middle_is_no_flick()
    {
        var phone = PhoneWithBackSwipe(StoppuhrModule.HelperId);

        SwipeInTime(phone, [new Point(8, Y), new Point(40, Y), new Point(80, Y), new Point(120, Y)], stepMs: 12, liftAfterMs: 600);

        Assert.False(phone.Shell.IsHome);
        AssertAtRest(phone);
    }

    [AvaloniaFact]
    public void A_page_pushed_back_to_the_left_stays_though_it_is_let_go_past_the_middle()
    {
        var phone = PhoneWithBackSwipe(StoppuhrModule.HelperId);

        SwipeInTime(phone, [new Point(8, Y), new Point(200, Y), new Point(380, Y), new Point(330, Y), new Point(280, Y)], stepMs: 30);

        Assert.False(phone.Shell.IsHome);
        AssertAtRest(phone);
    }

    [AvaloniaFact]
    public void The_page_follows_the_finger_and_the_overview_shows_below_it()
    {
        var phone = PhoneWithBackSwipe(StoppuhrModule.HelperId);
        phone.Capture("back-swipe-before.png");

        var finger = phone.Window.TouchBegin(new Point(8, Y));
        phone.Window.TouchMove(finger, new Point(60, Y));
        phone.Window.TouchMove(finger, new Point(208, Y));
        PhoneRender.Settle();
        phone.Capture("back-swipe-after.png");

        // Ten of the 200 dp went into telling a swipe from a tap.
        var surface = Named<Border>(phone, "PageSurface");
        Assert.Equal(190, Assert.IsType<TranslateTransform>(surface.RenderTransform).X, precision: 0);
        var below = Named<ContentControl>(phone, "PageBelow");
        Assert.True(below.IsVisible);
        Assert.Same(phone.Shell.Home, below.Content);
        Assert.IsType<HomeView>(below.GetVisualDescendants().OfType<UserControl>().First());
        Assert.False(phone.Shell.IsHome);

        phone.Window.TouchEnd(finger, new Point(208, Y));
        PhoneRender.Settle();
        AssertAtRest(phone);
    }

    [AvaloniaFact]
    public void A_page_let_go_slides_the_rest_of_the_way_before_it_goes_back()
    {
        var phone = PhoneWithBackSwipe(StoppuhrModule.HelperId, reduceMotion: false);

        Swipe(phone, new Point(8, Y), new Point(300, Y));

        // Still on its way: nothing has changed yet but the page's place.
        Assert.False(phone.Shell.IsHome);
        var surface = Named<Border>(phone, "PageSurface");
        Assert.Equal(282, Assert.IsType<TranslateTransform>(surface.RenderTransform).X, precision: 0);

        // The frames of the slide come from the dispatcher's own loop, so it runs until the shell
        // has gone back, or gives up.
        var loop = new DispatcherFrame();
        phone.Shell.PropertyChanged += (_, _) => loop.Continue = false;
        using (DispatcherTimer.RunOnce(() => loop.Continue = false, TimeSpan.FromSeconds(5)))
        {
            Dispatcher.UIThread.PushFrame(loop);
        }

        Assert.True(phone.Shell.IsHome);
        AssertAtRest(phone);
    }

    [AvaloniaFact]
    public void A_touch_that_lands_away_from_the_edge_is_no_swipe()
    {
        var phone = PhoneWithBackSwipe(StoppuhrModule.HelperId);

        Swipe(phone, new Point(40, Y), new Point(380, Y));

        Assert.False(phone.Shell.IsHome);
        AssertAtRest(phone);
    }

    [AvaloniaFact]
    public void A_finger_moving_up_from_the_edge_scrolls_and_does_not_swipe()
    {
        var phone = PhoneWithBackSwipe(StoppuhrModule.HelperId);

        var finger = phone.Window.TouchBegin(new Point(8, Y));
        phone.Window.TouchMove(finger, new Point(12, Y - 60));
        phone.Window.TouchMove(finger, new Point(300, Y - 80));
        PhoneRender.Settle();

        Assert.Null(Named<Border>(phone, "PageSurface").RenderTransform);
        phone.Window.TouchEnd(finger, new Point(300, Y - 80));
        PhoneRender.Settle();
        Assert.False(phone.Shell.IsHome);
    }

    [AvaloniaFact]
    public void A_mouse_does_not_swipe()
    {
        var phone = PhoneWithBackSwipe(StoppuhrModule.HelperId);

        phone.Window.MouseDown(new Point(8, Y), MouseButton.Left);
        phone.Window.MouseMove(new Point(300, Y));
        phone.Window.MouseUp(new Point(300, Y), MouseButton.Left);
        PhoneRender.Settle();

        Assert.False(phone.Shell.IsHome);
    }

    [AvaloniaFact]
    public void On_the_overview_there_is_nothing_to_swipe_back_to()
    {
        var phone = PhoneWithBackSwipe(helperId: null);

        var finger = phone.Window.TouchBegin(new Point(8, Y));
        phone.Window.TouchMove(finger, new Point(200, Y));
        PhoneRender.Settle();

        Assert.Null(Named<Border>(phone, "PageSurface").RenderTransform);
        phone.Window.TouchEnd(finger, new Point(200, Y));
        PhoneRender.Settle();
        Assert.True(phone.Shell.IsHome);
    }

    [AvaloniaFact]
    public void A_head_that_does_not_ask_for_it_has_no_swipe()
    {
        var phone = new PhoneRender();
        phone.Shell.ReduceMotion = true;
        phone.Shell.Open(StoppuhrModule.HelperId);
        PhoneRender.Settle();

        Swipe(phone, new Point(8, Y), new Point(300, Y));

        Assert.False(phone.Shell.IsHome);
    }

    [AvaloniaFact]
    public void On_the_map_the_swipe_goes_back_and_the_map_stays_where_it_was()
    {
        var phone = PhoneWithBackSwipe(HydrantenModule.HelperId);
        var karte = Assert.IsType<HydrantenkarteViewModel>(phone.Shell.Current);
        PhoneRender.SettleUntil(() => karte.Map.Center is not null);

        var finger = phone.Window.TouchBegin(new Point(8, Y));
        phone.Window.TouchMove(finger, new Point(30, Y));
        PhoneRender.Settle();
        var taken = karte.Map.Center;
        phone.Window.TouchMove(finger, new Point(300, Y));
        PhoneRender.Settle();

        // Once it is a swipe, the map no longer moves with the finger.
        Assert.NotNull(taken);
        Assert.Equal(taken, karte.Map.Center);

        phone.Window.TouchEnd(finger, new Point(300, Y));
        PhoneRender.Settle();
        Assert.True(phone.Shell.IsHome);
    }

    [AvaloniaFact]
    public void Where_back_closes_something_on_the_page_the_swipe_closes_it_and_nothing_slides()
    {
        var phone = PhoneWithBackSwipe(HydrantenModule.HelperId);
        var karte = Assert.IsType<HydrantenkarteViewModel>(phone.Shell.Current);
        karte.QuellenZeigenCommand.Execute(null);
        PhoneRender.Settle();
        Assert.True(karte.ZeigtQuellen);

        var finger = phone.Window.TouchBegin(new Point(8, Y));
        phone.Window.TouchMove(finger, new Point(60, Y));
        phone.Window.TouchMove(finger, new Point(200, Y));
        PhoneRender.Settle();

        Assert.Null(Named<Border>(phone, "PageSurface").RenderTransform);
        Assert.True(karte.ZeigtQuellen);

        phone.Window.TouchEnd(finger, new Point(200, Y));
        PhoneRender.Settle();
        Assert.False(karte.ZeigtQuellen);
        Assert.Same(karte, phone.Shell.Current);
    }

    [AvaloniaFact]
    public void With_two_fingers_on_the_map_the_one_at_the_edge_does_not_swipe()
    {
        var phone = PhoneWithBackSwipe(HydrantenModule.HelperId);

        var first = phone.Window.TouchBegin(new Point(200, Y));
        var second = phone.Window.TouchBegin(new Point(8, Y));
        phone.Window.TouchMove(second, new Point(150, Y));
        PhoneRender.Settle();

        Assert.Null(Named<Border>(phone, "PageSurface").RenderTransform);
        phone.Window.TouchEnd(second, new Point(150, Y));
        phone.Window.TouchEnd(first, new Point(200, Y));
        PhoneRender.Settle();
        Assert.False(phone.Shell.IsHome);
    }

    private static PhoneRender PhoneWithBackSwipe(string? helperId, bool reduceMotion = true)
    {
        var phone = new PhoneRender();
        phone.Shell.ReduceMotion = reduceMotion;
        Assert.IsType<ShellView>(phone.Window.Content).EnableBackSwipe();
        if (helperId is not null)
        {
            phone.Shell.Open(helperId);
        }

        PhoneRender.Settle();
        return phone;
    }

    private static void Swipe(PhoneRender phone, Point from, Point to)
    {
        var finger = phone.Window.TouchBegin(from);
        for (var step = 1; step <= 4; step++)
        {
            phone.Window.TouchMove(finger, from + ((to - from) * step / 4));
        }

        phone.Window.TouchEnd(finger, to);
        PhoneRender.Settle();
    }

    // A finger whose every move has its own time, which the headless window's touches do not: how
    // fast it went decides where a page that is let go ends up.
    private static void SwipeInTime(PhoneRender phone, Point[] path, ulong stepMs, ulong? liftAfterMs = null)
    {
        var view = Assert.IsType<ShellView>(phone.Window.Content);
        var under = Assert.IsAssignableFrom<Interactive>(phone.Window.InputHitTest(path[0]));
        using var finger = new Pointer(Pointer.GetNextFreeId(), PointerType.Touch, isPrimary: true);
        var down = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        ulong time = 1000;
        under.RaiseEvent(new PointerPressedEventArgs(under, finger, phone.Window, path[0], time, down, KeyModifiers.None));
        foreach (var at in path.Skip(1))
        {
            time += stepMs;
            var source = finger.Captured as Interactive ?? under;
            source.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, source, finger, phone.Window, at, time, down, KeyModifiers.None));
        }

        Assert.Same(view, finger.Captured);
        var up = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
        view.RaiseEvent(new PointerReleasedEventArgs(view, finger, phone.Window, path[^1], time + (liftAfterMs ?? stepMs), up, KeyModifiers.None, MouseButton.Left));
        finger.Capture(null);
        PhoneRender.Settle();
    }

    private static void AssertAtRest(PhoneRender phone)
    {
        Assert.Null(Named<Border>(phone, "PageSurface").RenderTransform);
        var below = Named<ContentControl>(phone, "PageBelow");
        Assert.False(below.IsVisible);
        Assert.Null(below.Content);
    }

    private static T Named<T>(PhoneRender phone, string name)
        where T : Control =>
        phone.Window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
}
