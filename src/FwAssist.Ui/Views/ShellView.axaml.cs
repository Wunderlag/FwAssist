using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FwAssist.AppLogic.ViewModels;
using FwAssist.Ui.Theme;

namespace FwAssist.Ui.Views;

public partial class ShellView : UserControl
{
    private TopLevel? _topLevel;
    private IInputPane? _keyboard;
    private IInsetsManager? _insets;
    private TextSizeSection? _textSize;
    private ThemeSection? _theme;
    private BackSwipe? _backSwipe;

    public ShellView() => InitializeComponent();

    /// <summary>
    /// Lets a swipe from the left edge go back, the page following the finger (<see cref="BackSwipe"/>).
    /// Off unless the head asks for it: Android has its own Back gesture at that edge, and it
    /// reaches the shell as <see cref="TopLevel.BackRequested"/>.
    /// </summary>
    public void EnableBackSwipe() => _backSwipe ??= new BackSwipe(this, PageSurface, PageBelow);

    // The system Back gesture reaches the TopLevel, not the view. Forward it to the shell; when
    // the shell does not take it, the platform's own Back runs and Android backgrounds the app.
    // The soft keyboard is followed the same way: see MakeRoomForKeyboard.
    // SCHRIFTGRÖSSE is heard only while the view is attached: the shell outlives the Activity,
    // and with it this view, so a recreated Activity must not leave the old view subscribed.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is not null)
        {
            _topLevel.BackRequested += OnBackRequested;
            _keyboard = _topLevel.InputPane;
            if (_keyboard is not null)
            {
                _keyboard.StateChanged += OnKeyboardChanged;
                MakeRoomForKeyboard(_keyboard.State == InputPaneState.Open ? _keyboard.OccludedRect.Height : 0);
                _insets = _topLevel.InsetsManager;
                if (_insets is not null)
                {
                    _insets.SafeAreaChanged += OnInsetsApplied;
                }
            }
        }

        FollowTextSize();
        FollowTheme();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_topLevel is not null)
        {
            _topLevel.BackRequested -= OnBackRequested;
            _topLevel = null;
        }

        if (_keyboard is not null)
        {
            _keyboard.StateChanged -= OnKeyboardChanged;
            _keyboard = null;
        }

        if (_insets is not null)
        {
            _insets.SafeAreaChanged -= OnInsetsApplied;
            _insets = null;
        }

        _backSwipe?.Reset();
        StopFollowingTextSize();
        StopFollowingTheme();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_topLevel is not null)
        {
            FollowTextSize();
            FollowTheme();
        }
    }

    /// <summary>
    /// Ends the page <paramref name="height"/> above the bottom, where the soft keyboard begins, and
    /// scrolls the field being typed into back into view. From targetSdk 35 Android draws the app
    /// edge to edge and <c>adjustResize</c> no longer shrinks the window, so without this the
    /// keyboard lies over the lower third of the page (#129).
    /// </summary>
    public void MakeRoomForKeyboard(double height)
    {
        if (Math.Abs(Root.Margin.Bottom - Math.Max(0, height)) < 0.5)
        {
            return;
        }

        Root.Margin = new Thickness(0, 0, 0, Math.Max(0, height));
        if (height > 0 && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control focused)
        {
            // After the layout the new margin causes: before it the field still has its old place.
            Dispatcher.UIThread.Post(focused.BringIntoView, DispatcherPriority.Loaded);
        }
    }

    private void OnKeyboardChanged(object? sender, InputPaneStateEventArgs e) =>
        MakeRoomForKeyboard(e.NewState == InputPaneState.Open ? e.EndRect.Height : 0);

    // From Android 11 on StateChanged comes only from the keyboard sliding in or out in front of
    // the app. Hidden while the app is in the background (Home with the keyboard open), it reports
    // nothing, and the page kept the room (#175). Android applies the window insets again when the
    // app returns, and Avalonia says so here. It says so before it brings State up to date, so the
    // height is asked for, which is read fresh; it is zero without a keyboard.
    private void OnInsetsApplied(object? sender, SafeAreaChangedArgs e) =>
        MakeRoomForKeyboard(_keyboard?.OccludedRect.Height ?? 0);

    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell)
        {
            e.Handled = shell.HandleSystemBack();
        }
    }

    private void FollowTextSize()
    {
        StopFollowingTextSize();
        _textSize = (DataContext as ShellViewModel)?.TextSize;
        if (_textSize is not null)
        {
            _textSize.PropertyChanged += OnTextSizeChanged;
        }

        ApplyTextSize();
    }

    private void StopFollowingTextSize()
    {
        if (_textSize is not null)
        {
            _textSize.PropertyChanged -= OnTextSizeChanged;
            _textSize = null;
        }
    }

    private void OnTextSizeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(TextSizeSection.Scale), StringComparison.Ordinal))
        {
            ApplyTextSize();
        }
    }

    // DARSTELLUNG is asked of the TopLevel, not of this view: Android's status and navigation bar
    // take their light or dark icons from it too.
    private void FollowTheme()
    {
        StopFollowingTheme();
        _theme = (DataContext as ShellViewModel)?.Theme;
        if (_theme is not null)
        {
            _theme.PropertyChanged += OnThemeChanged;
        }

        ApplyTheme();
    }

    private void StopFollowingTheme()
    {
        if (_theme is not null)
        {
            _theme.PropertyChanged -= OnThemeChanged;
            _theme = null;
        }
    }

    private void OnThemeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(ThemeSection.Selected), StringComparison.Ordinal))
        {
            ApplyTheme();
        }
    }

    private void ApplyTheme()
    {
        if (_topLevel is not null && _theme is not null)
        {
            _topLevel.RequestedThemeVariant = ThemeChoice.VariantOf(_theme.Selected);
        }
    }

    private void ApplyTextSize()
    {
        if (Application.Current is { } app)
        {
            TypeScale.Apply(Resources, app, ActualThemeVariant, _textSize?.Scale ?? 1.0);
        }
    }
}
