using System.Runtime.InteropServices.JavaScript;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;

namespace FwAssist.App.Browser;

/// <summary>
/// Picks the phone's keyboard for the field being typed into. Avalonia's browser backend types
/// through one hidden <c>input</c> element and never sets its <c>inputmode</c>, so a number field
/// would open the letter keyboard. This sets it from the field's
/// <see cref="TextInputOptions.ContentTypeProperty"/> the moment the field takes the focus: the
/// decimal pad, with the comma, for a number and the digit pad for digits. It also keeps the keyboard
/// up when the user taps from one field to the next.
/// </summary>
internal static partial class BrowserKeyboard
{
    public static void Register()
    {
        InputElement.GotFocusEvent.AddClassHandler<TextBox>(OnGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);

        // A tap on a field, also on the one that has the focus already: the keyboard is wanted, and
        // services.js sees to it that iOS does not take it away on the way from one field to the next.
        InputElement.PointerPressedEvent.AddClassHandler<TextBox>((_, _) => FieldTapped(), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private static void OnGotFocus(TextBox box, RoutedEventArgs e) =>
        SetInputMode(TextInputOptions.GetContentType(box) switch
        {
            TextInputContentType.Number => "decimal",
            TextInputContentType.Digits or TextInputContentType.Pin => "numeric",
            TextInputContentType.Email => "email",
            TextInputContentType.Url => "url",
            _ => "text",
        });

    [JSImport("fieldTapped", BrowserServicesModule.Name)]
    private static partial void FieldTapped();

    [JSImport("setInputMode", BrowserServicesModule.Name)]
    private static partial void SetInputMode(string mode);
}
