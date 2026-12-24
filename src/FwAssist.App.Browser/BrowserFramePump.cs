using System.Runtime.InteropServices.JavaScript;
using Avalonia.Threading;

namespace FwAssist.App.Browser;

/// <summary>
/// Lets a finger's move reach the screen in the frame it arrives in. Avalonia's browser backend
/// hands a move to the app in a task of its own, which the browser runs after the frame has been
/// drawn, so a list trails the finger by one frame more than it has to. main.js calls this from
/// the move itself, after it has made Avalonia read its input: layout and the scene for the
/// compositor are then done before the browser asks for the frame.
/// </summary>
internal static partial class BrowserFramePump
{
    [JSExport]
    internal static void Run() => Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
}
