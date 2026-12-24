using System.Runtime.InteropServices.JavaScript;
using FwAssist.AppLogic.Services;
using FwAssist.AppLogic.Services.Documents;

namespace FwAssist.App.Browser;

/// <summary>
/// Shows a synced document in an overlay over the app: an image or a video in the page itself, a
/// PDF in a frame with a button that opens it in the browser's own viewer. The file is read from the
/// site's private storage (OPFS), where main.js keeps it, not from memory. Only a PDF, image or
/// video is shown, always with its type from <see cref="DocumentTypes"/>. Limits on iOS Safari,
/// unchecked on a device so far: a frame may show a PDF's first page only, which is what the button
/// is for, and HEIC and MKV depend on what the browser can play.
/// </summary>
internal sealed partial class BrowserDocumentViewer : IDocumentViewer
{
    private readonly string _dataRoot;

    /// <param name="dataRoot">The folder main.js mirrors to the device, such as <c>/data</c>.</param>
    public BrowserDocumentViewer(string dataRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataRoot);
        _dataRoot = dataRoot.TrimEnd('/') + "/";
    }

    public bool TryOpen(string localPath, string displayName)
    {
        ArgumentException.ThrowIfNullOrEmpty(localPath);
        ArgumentException.ThrowIfNullOrEmpty(displayName);

        // Another type never reaches a viewer, and neither does a path outside the mirrored folder:
        // the false return surfaces as the view model's error.
        if (!DocumentTypes.TryGetMimeType(displayName, out var mime)
            || !localPath.StartsWith(_dataRoot, StringComparison.Ordinal)
            || localPath.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            return Open(localPath[_dataRoot.Length..], displayName, mime);
        }
        catch (JSException)
        {
            return false;
        }
    }

    [JSImport("openDocument", BrowserServicesModule.Name)]
    private static partial bool Open(string storedPath, string displayName, string mimeType);
}
