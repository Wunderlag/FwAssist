namespace FwAssist.AppLogic.Helpers;

/// <summary>
/// A helper's view model that has to know when the user comes to its page and leaves it, to start
/// and stop what only runs while it is on screen, such as the GPS, and that may have something of
/// its own for system Back to close. The shell keeps the view model,
/// so it is not disposed.
/// </summary>
public interface IHelperPage
{
    /// <summary>The user came to this page. Called once per coming; not when the page is only prepared.</summary>
    void Enter();

    /// <summary>The user went to another page. Called once per leaving.</summary>
    void Leave();

    /// <summary>
    /// System Back while this page is shown: closes what is open on top of it, one thing at a time.
    /// <see langword="false"/> when nothing is, and Back then leaves the page.
    /// </summary>
    bool TryGoBack();

    /// <summary>
    /// Whether <see cref="TryGoBack"/> would close something now. A Back that is shown while the
    /// finger still moves asks before it happens.
    /// </summary>
    bool CanGoBack { get; }
}
