using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FwAssist.AppLogic.Helpers;

namespace FwAssist.AppLogic.ViewModels;

/// <summary>One helper's tile on the home screen.</summary>
public sealed partial class HelperTileViewModel : ObservableObject
{
    private readonly Action<string> _open;

    public HelperTileViewModel(IHelperModule module, Action<string> open)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(open);
        Id = module.Id;
        Title = module.Title;
        Summary = module.Summary;
        IconPathData = module.IconPathData;
        _open = open;
    }

    public string Id { get; }

    public string Title { get; }

    public string Summary { get; }

    /// <summary>What a screen reader says for the tile: the title, then what the helper is for.</summary>
    public string AccessibleName => $"{Title}. {Summary}";

    public string IconPathData { get; }

    /// <summary>Whether this helper is the page on screen, for the list beside it on a tablet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ListName))]
    private bool _isOpen;

    /// <summary>What a screen reader says for the helper in that list.</summary>
    public string ListName => IsOpen ? $"{Title}, geöffnet" : Title;

    [RelayCommand]
    private void Open() => _open(Id);
}
