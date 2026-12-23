using System.Runtime.InteropServices.JavaScript;
using FwAssist.AppLogic.Services;
using FwAssist.AppLogic.Services.Documents;

namespace FwAssist.App.Browser;

/// <summary>
/// The back camera through <c>getUserMedia</c> in an overlay with ABBRECHEN, read by
/// <c>BarcodeDetector</c> where the browser has it, and otherwise, as in Safari, by
/// <see cref="QrFrameDecoder"/> from the middle of the picture. The frames stay in memory. Limits on
/// iOS Safari: the decoding runs on the page's one thread, and a home-screen web app may ask for the
/// camera again after each start.
/// </summary>
internal sealed partial class BrowserQrScanner : IQrScanner
{
    private const string Refused = "Ohne Kamera-Freigabe kein Scannen. Den Link bitte von Hand eintragen.";
    private const string NoCamera = "Der QR-Scanner kann die Kamera nicht öffnen. Den Link bitte von Hand eintragen.";

    // The pause between two frames, which is also when the page draws and takes taps.
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(200);

    private bool _scanning;

    public async Task<string?> ScanAsync(CancellationToken cancellationToken = default)
    {
        // One scanner at a time: a second tap while the first is open counts as backed out.
        if (_scanning)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        _scanning = true;
        try
        {
            using var registration = cancellationToken.Register(Close);
            var opened = await Open();
            cancellationToken.ThrowIfCancellationRequested();
            switch (opened)
            {
                case "native":
                    var found = await Result();
                    cancellationToken.ThrowIfCancellationRequested();
                    return found is { Length: > 0 and <= NextcloudShareLink.MaxLinkLength } ? found : null;
                case "ok":
                    return await DecodeAsync(cancellationToken);
                case "cancelled":
                    return null;
                case "denied":
                    throw new QrScannerUnavailableException(Refused, canRetry: true);
                case "failed":
                    throw new QrScannerUnavailableException(NoCamera, canRetry: true);
                default:
                    throw new QrScannerUnavailableException(NoCamera, canRetry: false);
            }
        }
        catch (JSException e)
        {
            throw new QrScannerUnavailableException(NoCamera, e);
        }
        finally
        {
            Close();
            _scanning = false;
        }
    }

    private static async Task<string?> DecodeAsync(CancellationToken cancellationToken)
    {
        var closed = Result();
        while (!closed.IsCompleted)
        {
            var frame = GrabFrame();
            var side = (int)Math.Sqrt(frame.Length);
            if (side > 0 && QrFrameDecoder.TryDecode(frame, side, side, side, out var text))
            {
                return text;
            }

            await Task.WhenAny(closed, Task.Delay(Pause, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
        }

        return null;
    }

    [JSImport("openScanner", BrowserServicesModule.Name)]
    private static partial Task<string> Open();

    [JSImport("scannerResult", BrowserServicesModule.Name)]
    private static partial Task<string?> Result();

    [JSImport("grabFrame", BrowserServicesModule.Name)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    private static partial byte[] GrabFrame();

    [JSImport("closeScanner", BrowserServicesModule.Name)]
    private static partial void Close();
}
