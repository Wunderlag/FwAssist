using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace FwAssist.Ui.Views;

/// <summary>
/// The app's own number pad for a Rechner on a tablet, whose keyboard is a full one and covers half
/// the page. It types into the <see cref="NumberBox"/> of its page that was touched last, or the
/// first empty one, and WEITER goes to the next. While a box has the focus it is <c>:aktiv</c>, by
/// which a page short of room shows it only then.
/// </summary>
[PseudoClasses(":aktiv")]
public partial class Ziffernfeld : UserControl
{
    public static readonly StyledProperty<double> TastenhoeheProperty =
        AvaloniaProperty.Register<Ziffernfeld, double>(nameof(Tastenhoehe), 48);

    private UserControl? _page;
    private TextBox? _last;

    public Ziffernfeld() => InitializeComponent();

    /// <summary>The least height of a key, never below the glove-sized 48 dp.</summary>
    public double Tastenhoehe
    {
        get => GetValue(TastenhoeheProperty);
        set => SetValue(TastenhoeheProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _page = this.FindAncestorOfType<UserControl>();
        _page?.AddHandler(GotFocusEvent, OnPageGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);
        _page?.AddHandler(LostFocusEvent, OnPageLostFocus, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _page?.RemoveHandler(GotFocusEvent, OnPageGotFocus);
        _page?.RemoveHandler(LostFocusEvent, OnPageLostFocus);
        _page = null;
        _last = null;
        PseudoClasses.Set(":aktiv", false);
        base.OnDetachedFromVisualTree(e);
    }

    private static bool IsNumberBox(object? source) =>
        source is TextBox box && box.FindAncestorOfType<NumberBox>() is not null;

    private void OnPageGotFocus(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not TextBox box || !IsNumberBox(box))
        {
            return;
        }

        _last = box;
        PseudoClasses.Set(":aktiv", true);

        // The pad that has just come up takes height from the form: keep the box in sight.
        Dispatcher.UIThread.Post(box.BringIntoView, DispatcherPriority.Loaded);
    }

    private void OnPageLostFocus(object? sender, RoutedEventArgs e)
    {
        if (IsNumberBox(e.Source))
        {
            PseudoClasses.Set(":aktiv", false);
        }
    }

    private void OnZiffer(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string key } && Target() is { } box)
        {
            box.RaiseEvent(new TextInputEventArgs { RoutedEvent = TextInputEvent, Source = box, Text = key });
        }
    }

    private void OnLoeschen(object? sender, RoutedEventArgs e)
    {
        if (Target() is { } box)
        {
            box.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Source = box, Key = Key.Back });
        }
    }

    // From the last box the focus goes, and with it a pad that shows only while typing.
    private void OnWeiter(object? sender, RoutedEventArgs e)
    {
        var boxes = Boxes();
        var next = _last is null ? 0 : boxes.IndexOf(_last) + 1;
        if (next < boxes.Count)
        {
            boxes[next].Focus();
            boxes[next].SelectAll();
        }
        else
        {
            TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
        }
    }

    // The box the keys type into, focused if a tap elsewhere took the focus from it.
    private TextBox? Target()
    {
        var boxes = Boxes();
        var box = _last is not null && boxes.Contains(_last)
            ? _last
            : boxes.Find(b => string.IsNullOrEmpty(b.Text)) ?? boxes.FirstOrDefault();
        if (box is { IsFocused: false })
        {
            box.Focus();
            box.CaretIndex = box.Text?.Length ?? 0;
        }

        return box;
    }

    private List<TextBox> Boxes() =>
        _page is null ? [] : [.. _page.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyVisible && IsNumberBox(b))];
}
