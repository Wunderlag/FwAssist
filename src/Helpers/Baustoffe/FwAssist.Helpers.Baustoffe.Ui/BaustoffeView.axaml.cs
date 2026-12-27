using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace FwAssist.Helpers.Baustoffe.Ui;

public partial class BaustoffeView : UserControl
{
    public BaustoffeView() => InitializeComponent();

    // Each tab is its own page, so it starts at its first line.
    private void OnSeiteChanged(object? sender, RoutedEventArgs e)
    {
        Scroller.Offset = Vector.Zero;
        Ergebnis.Offset = Vector.Zero;
    }
}
