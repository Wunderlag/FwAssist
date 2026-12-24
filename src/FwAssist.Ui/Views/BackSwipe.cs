using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using FwAssist.AppLogic.ViewModels;

namespace FwAssist.Ui.Views;

/// <summary>
/// Back by a swipe from the left edge, as an iPhone has it in every app: the page follows the
/// finger and shows the page Back leads to below it. Let go past the middle, or with a flick to
/// the right, it goes back; otherwise the page slides home again. Where Back closes something on
/// the page instead (<see cref="ShellViewModel.BackStaysOnPage"/>), nothing slides and the swipe
/// closes it when the finger lifts.
/// <para>
/// Only a touch that lands within <see cref="EdgeWidth"/> of the edge can become one, and only once
/// it has moved sideways more than up or down. Until then it belongs to whatever is under it, so a
/// tap stays a tap and a scroll a scroll. Then the pointer is taken from there: a map under the
/// finger stops moving, a button is not pressed.
/// </para>
/// </summary>
internal sealed class BackSwipe
{
    /// <summary>How far from the left edge the finger may land, in dp.</summary>
    public const double EdgeWidth = 24;

    // How far the finger moves before the swipe begins; the map's own tap slop is smaller.
    private const double StartDistance = 10;

    // A swipe that closes something on the page has to travel this far, as nothing shows it coming.
    private const double CloseDistance = 64;

    // Faster than this to the right, in dp per second, goes back wherever the finger lifts.
    private const double FlickSpeed = 300;

    // A finger that has not moved for this long, in milliseconds, has come to rest.
    private const ulong RestMs = 100;

    // How far the page below is set off to the left at the start, as a share of the width.
    private const double Parallax = 0.3;

    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(220);

    private readonly ShellView _view;
    private readonly Border _surface;
    private readonly ContentControl _below;
    private readonly TranslateTransform _slide = new();
    private readonly TranslateTransform _belowSlide = new();

    private IPointer? _pointer;
    private Point _start;
    private bool _swiping;
    private bool _slides;
    private double _offset;
    private double _lastX;
    private ulong _lastTime;
    private double _speed;

    private bool _settling;
    private bool _settlesBack;
    private double _settleFrom;
    private TimeSpan? _settleBegan;

    public BackSwipe(ShellView view, Border surface, ContentControl below)
    {
        _view = view;
        _surface = surface;
        _below = below;
        view.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        view.AddHandler(InputElement.PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        view.AddHandler(InputElement.PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        view.AddHandler(InputElement.PointerCaptureLostEvent, OnCaptureLost, RoutingStrategies.Direct, handledEventsToo: true);
    }

    private ShellViewModel? Shell => _view.DataContext as ShellViewModel;

    private double Width => _surface.Bounds.Width;

    /// <summary>Puts the page back at once, for a view that leaves the screen mid-swipe.</summary>
    public void Reset() => End(goBack: false);

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_swiping || _settling)
        {
            return;
        }

        // A second finger makes it a pinch. The first finger of a new touch starts afresh, also
        // when the last one was never seen to lift because a scroll had taken it.
        _pointer = null;
        if (e.Pointer.Type != PointerType.Touch || !e.Pointer.IsPrimary || Shell is not { } shell)
        {
            return;
        }

        var at = e.GetPosition(_view);
        if (at.X <= EdgeWidth && (shell.BackStaysOnPage || shell.BackPage is not null))
        {
            _pointer = e.Pointer;
            _start = at;
            _lastX = at.X;
            _lastTime = e.Timestamp;
            _speed = 0;
        }
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _pointer) || _settling)
        {
            return;
        }

        var at = e.GetPosition(_view);
        var across = at.X - _start.X;
        var along = Math.Abs(at.Y - _start.Y);
        Follow(at.X, e.Timestamp);
        if (!_swiping)
        {
            if (along > StartDistance && along > Math.Abs(across))
            {
                // Up or down: a scroll, and it stays one.
                _pointer = null;
                return;
            }

            if (across < StartDistance || across < along || !Begin(e.Pointer))
            {
                return;
            }
        }

        if (_slides)
        {
            Show(Math.Clamp(across - StartDistance, 0, Width));
        }

        e.Handled = true;
    }

    private bool Begin(IPointer pointer)
    {
        if (Shell is not { } shell)
        {
            _pointer = null;
            return false;
        }

        // Asked again: what was open on the page when the finger landed may have closed since.
        var target = shell.BackPage;
        if (target is null && !shell.BackStaysOnPage)
        {
            _pointer = null;
            return false;
        }

        _swiping = true;
        _slides = target is not null;
        pointer.Capture(_view);
        if (_slides)
        {
            _below.Content = target;
            _below.RenderTransform = _belowSlide;
            _below.IsVisible = true;
            _surface.RenderTransform = _slide;
            _surface.Classes.Add("sliding");
            Show(0);
        }

        return true;
    }

    // The speed across, smoothed over the last few moves: the last move alone is often the finger
    // slowing as it lifts. A finger that rested has no speed left from before.
    private void Follow(double x, ulong time)
    {
        if (time > _lastTime)
        {
            var elapsed = time - _lastTime;
            var now = (x - _lastX) * 1000 / elapsed;
            _speed = elapsed > RestMs ? now : (_speed * 0.4) + (now * 0.6);
            _lastX = x;
            _lastTime = time;
        }
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _pointer))
        {
            return;
        }

        if (!_swiping)
        {
            _pointer = null;
            return;
        }

        var at = e.GetPosition(_view);
        var across = at.X - _start.X;
        if (Math.Abs(at.X - _lastX) > 0.5)
        {
            // Lifted somewhere else than last seen: few moves arrive when the page is busy.
            Follow(at.X, e.Timestamp);
        }
        else if (e.Timestamp > _lastTime && e.Timestamp - _lastTime > RestMs)
        {
            _speed = 0;
        }

        e.Handled = true;
        if (_slides)
        {
            Settle(goBack: _speed > FlickSpeed || (_offset > Width / 2 && _speed > -FlickSpeed));
        }
        else
        {
            End(goBack: across >= CloseDistance || _speed > FlickSpeed);
        }
    }

    // The pointer was taken away mid-swipe, by the system or by another control: not a Back.
    private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (ReferenceEquals(e.Pointer, _pointer) && _swiping && !_settling)
        {
            if (_slides)
            {
                Settle(goBack: false);
            }
            else
            {
                End(goBack: false);
            }
        }
    }

    private void Show(double offset)
    {
        _offset = offset;
        _slide.X = offset;
        _belowSlide.X = (offset - Width) * Parallax;
    }

    // The rest of the way without the finger. With animations removed it is there at once.
    private void Settle(bool goBack)
    {
        var top = TopLevel.GetTopLevel(_view);
        var rest = Math.Abs((goBack ? Width : 0) - _offset);
        if (top is null || rest < 0.5 || Shell is not { ReduceMotion: false })
        {
            End(goBack);
            return;
        }

        _settling = true;
        _settlesBack = goBack;
        _settleFrom = _offset;
        _settleBegan = null;
        top.RequestAnimationFrame(OnFrame);
    }

    private void OnFrame(TimeSpan now)
    {
        if (!_settling)
        {
            return;
        }

        _settleBegan ??= now;
        var share = (now - _settleBegan.Value) / SettleTime;
        if (share >= 1 || TopLevel.GetTopLevel(_view) is not { } top)
        {
            End(_settlesBack);
            return;
        }

        // Fast at first and slowing into place, like a page that was let go.
        var eased = 1 - Math.Pow(1 - share, 3);
        Show(_settleFrom + (((_settlesBack ? Width : 0) - _settleFrom) * eased));
        top.RequestAnimationFrame(OnFrame);
    }

    private void End(bool goBack)
    {
        var pointer = _swiping && !_settling ? _pointer : null;
        _pointer = null;
        _swiping = false;
        _settling = false;
        _offset = 0;
        if (_slides)
        {
            _slides = false;
            _slide.X = 0;
            _surface.RenderTransform = null;
            _surface.Classes.Remove("sliding");
            _below.IsVisible = false;
            _below.Content = null;
            _below.RenderTransform = null;
        }

        if (pointer is not null && ReferenceEquals(pointer.Captured, _view))
        {
            pointer.Capture(null);
        }

        if (goBack)
        {
            _ = Shell?.HandleSystemBack();
        }
    }
}
