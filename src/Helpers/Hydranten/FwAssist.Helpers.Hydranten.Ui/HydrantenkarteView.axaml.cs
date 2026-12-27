using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using FwAssist.AppLogic.Services.Map;
using FwAssist.Ui.Map;

namespace FwAssist.Helpers.Hydranten.Ui;

public partial class HydrantenkarteView : UserControl
{
    /// <summary>
    /// What the map keeps of the page's height, in dp, as long as the actions leave it: room for
    /// its four buttons, 48 dp each, with their spacing and margin.
    /// </summary>
    public const double MapShare = 264;

    /// <summary>The least the hydrant's card or the list gets: two rows, so it can still be scrolled.</summary>
    public const double LeastPanel = 112;

    /// <summary>The most the list keeps with a card open under it, in dp: its heading and its five rows.</summary>
    public const double ListShare = 344;

    /// <summary>The most of the page's height the list and the card take side by side under the map.</summary>
    public const double SpaltenShare = 0.4;

    // The panel's margin above and below, and the spacing above the actions.
    private const double Around = 12 + 12 + 8;

    /// <summary>
    /// From the page's height, the height of the actions and the layout: the most the list of the
    /// nearest may take. Past that it scrolls.
    /// </summary>
    public static readonly IMultiValueConverter ListRoom = new FuncMultiValueConverter<object?, double>(values =>
        values.ToArray() is [double page, double actions, Kartenanordnung anordnung]
            ? anordnung switch
            {
                Kartenanordnung.Seite or Kartenanordnung.SeiteMitKarte => double.PositiveInfinity,
                Kartenanordnung.Spalten => page * SpaltenShare,
                _ => Math.Max(LeastPanel, page - actions - Around - MapShare),
            }
            : LeastPanel);

    /// <summary>The same for the hydrant's card, which leaves a list beside or above it its place.</summary>
    public static readonly IMultiValueConverter CardRoom = new FuncMultiValueConverter<object?, double>(values =>
        values.ToArray() is [double page, double actions, Kartenanordnung anordnung, bool hasList, double list]
            ? Math.Max(LeastPanel, anordnung switch
            {
                Kartenanordnung.SeiteMitKarte when hasList => page - actions - Around - 8 - Math.Min(list, ListShare),
                Kartenanordnung.Seite or Kartenanordnung.SeiteMitKarte => page - actions - Around - 8,
                Kartenanordnung.Spalten when hasList => (page * SpaltenShare) - actions - 8,
                _ => page - actions - Around - MapShare,
            })
            : LeastPanel);

    /// <summary>Whether a row of the list is the hydrant whose card is open beside it.</summary>
    public static readonly IMultiValueConverter IsOpen = new FuncMultiValueConverter<WaterPoint?, bool>(points =>
        points.ToArray() is [{ } row, { } open] && ReferenceEquals(row, open));

    /// <summary>A hydrant's colour on the map, for the frame of its number in the list (#213).</summary>
    public static readonly IValueConverter SourceColour = new FuncValueConverter<WaterPoint?, IBrush?>(point => point is null ? null : WaterPointMarkers.SourceBrush(point));

    public HydrantenkarteView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Passe();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Passe();
    }

    // The view model decides the layout from the page's size; before the first layout there is none.
    private void Passe()
    {
        if (Bounds is { Width: > 0, Height: > 0 } page && DataContext is HydrantenkarteViewModel karte)
        {
            karte.Passe(page.Width, page.Height);
        }
    }
}
