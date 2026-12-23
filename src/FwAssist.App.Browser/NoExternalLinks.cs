using FwAssist.AppLogic.Services;

namespace FwAssist.App.Browser;

/// <summary>Opening a link is not part of the spike.</summary>
internal sealed class NoExternalLinks : IExternalLinks
{
    public bool TryOpen(Uri uri) => false;
}
