using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using FwAssist.AppLogic.ViewModels;
using FwAssist.Ui.Views;

namespace FwAssist.Ui;

public partial class App : Application
{
    /// <summary>
    /// Set by the Android head in <c>MainActivity.OnCreate</c>, before the first view is built:
    /// only the head knows the platform services. Read lazily through
    /// <see cref="IActivityApplicationLifetime.MainViewFactory"/>, because on Android framework
    /// init runs in <c>MainApplication</c>, before any Activity exists.
    /// </summary>
    public static Func<ShellViewModel>? CreateShell { get; set; }

    /// <summary>
    /// Whether a list can be pulled past its end and comes back, as lists do on an iPhone
    /// (<see cref="Controls.EdgeBounce"/>). The browser head sets it; Android ends a list its own way.
    /// </summary>
    public static bool BounceAtListEnds { get; set; }

    /// <summary>
    /// Whether a swipe from the left edge goes back, the page following the finger, as on an
    /// iPhone (<see cref="ShellView.EnableBackSwipe"/>). The browser head sets it; Android has its
    /// own Back gesture at that edge.
    /// </summary>
    public static bool SwipeBackFromTheEdge { get; set; }

    /// <summary>Which view shows which view model; the composition root registers every helper's.</summary>
    public static ViewRegistry Views { get; } = new();

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // The headless acceptance-test harness sets no lifetime and never assigns CreateShell, so
        // it must fall straight through to base.
        if (ApplicationLifetime is IActivityApplicationLifetime activity)
        {
            activity.MainViewFactory = () =>
            {
                var create = CreateShell
                    ?? throw new InvalidOperationException("MainActivity must set App.CreateShell before the first view is built.");
                return Shell(create());
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single && CreateShell is { } make)
        {
            single.MainView = Shell(make());
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static ShellView Shell(ShellViewModel shell)
    {
        var view = new ShellView { DataContext = shell };
        view.Classes.Set("edge-bounce", BounceAtListEnds);
        if (SwipeBackFromTheEdge)
        {
            view.EnableBackSwipe();
        }

        return view;
    }
}
