using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;

namespace FwAssist.Ui.Controls;

/// <summary>
/// The grid of a helper's tabs (#100). It lays its children out as a <c>UniformGrid</c>
/// does, at most <see cref="Columns"/> to a row, but takes fewer columns once the longest word of
/// some label no longer fits its cell: with large text on a narrow phone, "FLUGUNFALL" moves to a
/// row of its own instead of breaking into "FLUGUN" and "FALL" (#200). A child measured at no
/// width reports none, so the longest word is measured from each label's own font. Unlike a
/// <c>UniformGrid</c>, each row is only as tall as its own tallest tab. A row of choices that is
/// not a tab strip, such as the Stoppuhr's Zeitvorgaben, uses it for the same reason (#250).
/// </summary>
public sealed class TabGrid : Panel
{
    public static readonly StyledProperty<int> ColumnsProperty =
        AvaloniaProperty.Register<TabGrid, int>(nameof(Columns), 3);

    public static readonly StyledProperty<double> ColumnSpacingProperty =
        AvaloniaProperty.Register<TabGrid, double>(nameof(ColumnSpacing));

    public static readonly StyledProperty<double> RowSpacingProperty =
        AvaloniaProperty.Register<TabGrid, double>(nameof(RowSpacing));

    private int _columns = 1;
    private double[] _rowHeights = [];

    static TabGrid()
    {
        AffectsMeasure<TabGrid>(ColumnsProperty, ColumnSpacingProperty, RowSpacingProperty);
    }

    /// <summary>The most tabs to a row; fewer when a label's longest word does not fit.</summary>
    public int Columns
    {
        get => GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    /// <summary>The gap between two cells of a row; none between tabs, a button's worth between buttons.</summary>
    public double ColumnSpacing
    {
        get => GetValue(ColumnSpacingProperty);
        set => SetValue(ColumnSpacingProperty, value);
    }

    /// <summary>The gap between two rows.</summary>
    public double RowSpacing
    {
        get => GetValue(RowSpacingProperty);
        set => SetValue(RowSpacingProperty, value);
    }

    /// <summary>
    /// How many columns <paramref name="count"/> tabs get in <paramref name="width"/>, when none may
    /// be narrower than <paramref name="widestWord"/>, at most <paramref name="columns"/> fit a
    /// row and <paramref name="spacing"/> lies between two of them. Never fewer than one.
    /// </summary>
    public static int ColumnsFor(int count, int columns, double width, double widestWord, double spacing = 0)
    {
        var most = Math.Max(1, Math.Min(columns, count));
        while (most > 1 && (most * widestWord) + ((most - 1) * spacing) > width)
        {
            most--;
        }

        return most;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = Children.Where(c => c.IsVisible).ToList();
        if (children.Count == 0)
        {
            return default;
        }

        // One column is one column, however long the words are.
        var widestWord = Columns > 1 ? children.Max(NarrowestWidth) : 0;

        _columns = ColumnsFor(children.Count, Columns, availableSize.Width, widestWord, ColumnSpacing);
        _rowHeights = new double[(children.Count + _columns - 1) / _columns];

        // Each row is as tall as its own tallest tab: one label on two lines does not make every
        // other tab two lines high.
        var cell = new Size(CellWidth(availableSize.Width), double.PositiveInfinity);
        var width = 0.0;
        for (var i = 0; i < children.Count; i++)
        {
            children[i].Measure(cell);
            _rowHeights[i / _columns] = Math.Max(_rowHeights[i / _columns], children[i].DesiredSize.Height);
            width = Math.Max(width, children[i].DesiredSize.Width);
        }

        var total = double.IsInfinity(availableSize.Width) ? (width * _columns) + ((_columns - 1) * ColumnSpacing) : availableSize.Width;
        return new Size(total, _rowHeights.Sum() + ((_rowHeights.Length - 1) * RowSpacing));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var cellWidth = CellWidth(finalSize.Width);
        var index = 0;
        var top = 0.0;
        foreach (var child in Children.Where(c => c.IsVisible))
        {
            var row = index / _columns;
            if (index > 0 && index % _columns == 0)
            {
                top += _rowHeights[row - 1] + RowSpacing;
            }

            var height = row < _rowHeights.Length ? _rowHeights[row] : 0;
            child.Arrange(new Rect((index % _columns) * (cellWidth + ColumnSpacing), top, cellWidth, height));
            index++;
        }

        return finalSize;
    }

    /// <summary>
    /// The words of <paramref name="text"/>, split where a line may break: after a space and after
    /// a hyphen, which stays with the word before it ("UN-", "NUMMER").
    /// </summary>
    public static IEnumerable<string> Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is ' ' or '-')
            {
                var end = text[i] == '-' ? i + 1 : i;
                if (end > start)
                {
                    yield return text[start..end];
                }

                start = i + 1;
            }
        }

        if (start < text.Length)
        {
            yield return text[start..];
        }
    }

    /// <summary>
    /// How narrow <paramref name="child"/> can be without breaking a word: its widest word, plus
    /// what the child puts around its text, such as padding. <see cref="FitBeside"/> asks the same.
    /// </summary>
    internal static double NarrowestWidth(Control child)
    {
        child.Measure(Size.Infinity);
        var texts = child.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsVisible && !string.IsNullOrEmpty(t.Text)).ToList();
        if (texts.Count == 0)
        {
            return child.DesiredSize.Width;
        }

        var around = child.DesiredSize.Width - texts.Max(t => t.DesiredSize.Width);
        var widest = 0.0;
        foreach (var text in texts)
        {
            var typeface = new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch);
            foreach (var word in Words(text.Text ?? string.Empty))
            {
                using var layout = new TextLayout(word, typeface, text.FontSize, null);
                widest = Math.Max(widest, layout.WidthIncludingTrailingWhitespace);
            }
        }

        return Math.Max(0, around) + widest;
    }

    private double CellWidth(double width) => Math.Max(0, (width - ((_columns - 1) * ColumnSpacing)) / _columns);
}
