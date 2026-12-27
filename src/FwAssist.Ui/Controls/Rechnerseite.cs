using Avalonia;
using Avalonia.Controls;

namespace FwAssist.Ui.Controls;

/// <summary>
/// A Rechner's two halves, written in this order: what is typed, and what comes of it. On a phone
/// the result follows the input in one scrolling column. With <see cref="Nebeneinander"/>, on a
/// tablet, the input stands on the right, under the thumb that holds it, and the result on the
/// left, each as high as the page. A half that is alone, as on a reference tab without input,
/// keeps to one column in the middle.
/// </summary>
public sealed class Rechnerseite : Panel
{
    public static readonly StyledProperty<bool> NebeneinanderProperty =
        AvaloniaProperty.Register<Rechnerseite, bool>(nameof(Nebeneinander));

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<Rechnerseite, double>(nameof(Spacing), 12);

    public static readonly StyledProperty<double> UntenProperty =
        AvaloniaProperty.Register<Rechnerseite, double>(nameof(Unten));

    public static readonly StyledProperty<double> AlleinBreiteProperty =
        AvaloniaProperty.Register<Rechnerseite, double>(nameof(AlleinBreite), 640);

    static Rechnerseite()
    {
        AffectsMeasure<Rechnerseite>(NebeneinanderProperty, SpacingProperty, UntenProperty, AlleinBreiteProperty);
    }

    /// <summary>Whether the halves stand beside each other.</summary>
    public bool Nebeneinander
    {
        get => GetValue(NebeneinanderProperty);
        set => SetValue(NebeneinanderProperty, value);
    }

    /// <summary>The gap between the halves; twice as wide between columns.</summary>
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>The height of the buttons and the Ziffernfeld under the input, which its column leaves free.</summary>
    public double Unten
    {
        get => GetValue(UntenProperty);
        set => SetValue(UntenProperty, value);
    }

    /// <summary>The most a half that is alone takes of a wide page.</summary>
    public double AlleinBreite
    {
        get => GetValue(AlleinBreiteProperty);
        set => SetValue(AlleinBreiteProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = 0.0;
        var height = 0.0;
        foreach (var (child, place) in Places(availableSize, measure: true))
        {
            width = Math.Max(width, child.DesiredSize.Width);
            height = Math.Max(height, place.Y + child.DesiredSize.Height);
        }

        return Nebeneinander && double.IsFinite(availableSize.Width)
            ? new Size(availableSize.Width, double.IsFinite(availableSize.Height) ? availableSize.Height : height)
            : new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var (child, place) in Places(finalSize, measure: false))
        {
            child.Arrange(place);
        }

        return finalSize;
    }

    // Where each half goes. The stacked ones are measured on the way, as the second starts where
    // the first ends.
    private IEnumerable<(Control Child, Rect Place)> Places(Size size, bool measure)
    {
        var halves = Children.Where(c => c.IsVisible).ToList();
        var top = 0.0;
        foreach (var child in halves)
        {
            var place = PlaceOf(child, halves.Count, size, top);
            if (measure)
            {
                child.Measure(place.Size);
            }

            yield return (child, Nebeneinander ? place : place.WithHeight(child.DesiredSize.Height));
            top += Nebeneinander ? 0 : child.DesiredSize.Height + Spacing;
        }
    }

    private Rect PlaceOf(Control child, int count, Size size, double top)
    {
        if (!Nebeneinander)
        {
            return new Rect(0, top, size.Width, double.PositiveInfinity);
        }

        if (count == 1)
        {
            var alone = Math.Min(size.Width, AlleinBreite);
            return new Rect((size.Width - alone) / 2, 0, alone, size.Height);
        }

        var column = Math.Max(0, (size.Width - (2 * Spacing)) / 2);
        return ReferenceEquals(child, Children[0])
            ? new Rect(size.Width - column, 0, column, Math.Max(0, size.Height - Unten - Spacing))
            : new Rect(0, 0, column, size.Height);
    }
}
