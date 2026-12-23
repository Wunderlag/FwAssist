using FwAssist.AppLogic.Services;

namespace FwAssist.App.Browser;

/// <summary>A web app has one icon on the home screen, so no helper can have its own.</summary>
internal sealed class NoLauncherIcons : ILauncherIcons
{
    public bool IsEnabled(string helperId) => false;

    public bool TrySetEnabled(string helperId, bool enabled) => false;
}
