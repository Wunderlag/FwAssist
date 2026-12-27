using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using FwAssist.Helpers.Baustoffe;
using FwAssist.Helpers.Sandsack;
using FwAssist.Helpers.Schaummittel;
using FwAssist.Helpers.Seilwinde;
using FwAssist.Helpers.Strahlenschutz;
using FwAssist.Ui.Controls;
using FwAssist.Ui.Views;

namespace FwAssist.Acceptance.Tests;

// On a tablet a Rechner has its input on the right, its result on the left, and a number pad of its
// own under the input.
public class RechnerTabletTests
{
    private const int Long = 1194;
    private const int Short = 834;

    private static readonly string[] Ids =
    [
        SchaummittelModule.HelperId,
        SandsackModule.HelperId,
        StrahlenschutzModule.HelperId,
        BaustoffeModule.HelperId,
        SeilwindeModule.HelperId,
    ];

    public static TheoryData<string> RechnerIds => [.. Ids];

    public static TheoryData<string, int, int> Rechner
    {
        get
        {
            var data = new TheoryData<string, int, int>();
            foreach (var id in Ids)
            {
                data.Add(id, Long, Short);
                data.Add(id, Short, Long);
            }

            return data;
        }
    }

    private static PhoneRender Open(string id, int width, int height)
    {
        var tablet = new PhoneRender();
        tablet.Window.Width = width;
        tablet.Window.Height = height;
        tablet.Shell.Open(id);
        if (tablet.Shell.Current is StrahlenschutzViewModel strahlenschutz)
        {
            strahlenschutz.IsTkz = true;
        }

        PhoneRender.Settle();
        return tablet;
    }

    private static T Only<T>(PhoneRender tablet)
        where T : Control =>
        tablet.Window.GetVisualDescendants().OfType<T>().Single();

    private static List<TextBox> Boxes(PhoneRender tablet) =>
        [.. tablet.Window.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyVisible)];

    private static Rect In(PhoneRender tablet, Control control)
    {
        var at = control.TranslatePoint(default, tablet.Window) ?? throw new InvalidOperationException("The control is not in the window.");
        return new Rect(at, control.Bounds.Size);
    }

    private static void Tap(PhoneRender tablet, Control control)
    {
        var at = In(tablet, control).Center;
        tablet.Window.MouseDown(at, MouseButton.Left);
        tablet.Window.MouseUp(at, MouseButton.Left);
        PhoneRender.Settle();
    }

    private static Button Key(PhoneRender tablet, string label) =>
        Only<Ziffernfeld>(tablet).GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == label);

    [AvaloniaTheory]
    [MemberData(nameof(Rechner))]
    public void On_a_tablet_the_input_stands_right_of_the_result_with_the_buttons_under_it(string id, int width, int height)
    {
        var tablet = Open(id, width, height);
        var typed = id == SandsackModule.HelperId ? "2" : "20";
        Boxes(tablet).ForEach(b => b.Text = typed);
        Boxes(tablet)[0].Focus();
        PhoneRender.Settle();
        tablet.Capture($"rechner-{id}-{width}.png");

        var seite = Only<Rechnerseite>(tablet);
        var input = In(tablet, seite.Children[0]);
        var result = In(tablet, seite.Children[1]);
        var unten = In(tablet, tablet.Window.GetVisualDescendants().OfType<Panel>().Single(p => p.Classes.Contains("unten")));
        var pad = Only<Ziffernfeld>(tablet);

        Assert.True(result.Right < input.X, $"{result} and {input}");
        Assert.True(input.Bottom <= unten.Y + 0.5 && unten.Bottom <= height, $"{input} and {unten}");
        Assert.Equal(input.X, unten.X, precision: 0);
        Assert.Equal(input.Right, unten.Right, precision: 0);
        Assert.True(pad.IsEffectivelyVisible);
        Assert.All(pad.GetVisualDescendants().OfType<Button>(), k => Assert.True(k.Bounds.Height >= 48 && k.Bounds.Width >= 48, $"a key is {k.Bounds.Size}"));
        Assert.All(Boxes(tablet), b => Assert.False(InputMethod.GetIsInputMethodEnabled(b), "The system's keyboard would cover the pad."));
    }

    [AvaloniaTheory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    public void On_a_phone_the_systems_keyboard_stays_and_there_is_no_pad(int width, int height)
    {
        var phone = Open(SchaummittelModule.HelperId, width, height);

        Assert.False(Only<Ziffernfeld>(phone).IsEffectivelyVisible);
        Assert.All(Boxes(phone), b => Assert.True(InputMethod.GetIsInputMethodEnabled(b)));
    }

    [AvaloniaFact]
    public void The_keys_type_into_the_first_empty_field_and_weiter_goes_to_the_next()
    {
        var tablet = Open(SandsackModule.HelperId, Long, Short);
        var vm = Assert.IsType<SandsackViewModel>(tablet.Shell.Current);

        Tap(tablet, Key(tablet, "1"));
        Tap(tablet, Key(tablet, "2"));
        Tap(tablet, Key(tablet, "WEITER"));
        Tap(tablet, Key(tablet, "0"));
        Tap(tablet, Key(tablet, ","));
        Tap(tablet, Key(tablet, "5"));
        Tap(tablet, Key(tablet, "5"));
        Tap(tablet, Only<Ziffernfeld>(tablet).GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Loeschen"));

        Assert.Equal("12", vm.Laenge.Text);
        Assert.Equal("0,5", vm.Hoehe.Text);
        Assert.True(Boxes(tablet)[1].IsFocused, "The keys leave the focus in the field.");
    }

    [AvaloniaFact]
    public void Weiter_selects_what_stands_in_the_next_field_so_a_digit_replaces_it()
    {
        var tablet = Open(SchaummittelModule.HelperId, Long, Short);
        var boxes = Boxes(tablet);
        boxes[^2].Focus();
        PhoneRender.Settle();
        Assert.Equal("0", boxes[^1].Text);

        Tap(tablet, Key(tablet, "WEITER"));
        Tap(tablet, Key(tablet, "7"));

        Assert.Equal("7", boxes[^1].Text);
    }

    // Eighteen choices and three numbers: the pad comes only for the numbers.
    [AvaloniaFact]
    public void The_seilwinde_shows_the_pad_only_while_a_number_is_typed()
    {
        var tablet = Open(SeilwindeModule.HelperId, Long, Short);
        var pad = Only<Ziffernfeld>(tablet);
        tablet.Capture("rechner-seilwinde-ohne-ziffernfeld.png");
        Assert.False(pad.IsEffectivelyVisible);

        var boxes = Boxes(tablet);
        boxes[0].Focus();
        PhoneRender.Settle();
        Assert.True(pad.IsEffectivelyVisible);

        Tap(tablet, Key(tablet, "2"));
        Assert.True(pad.IsEffectivelyVisible, "A key leaves the pad open.");

        for (var i = 0; i < boxes.Count; i++)
        {
            Key(tablet, "WEITER").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PhoneRender.Settle();
        }

        Assert.False(pad.IsEffectivelyVisible);
        Assert.Equal("2", boxes[0].Text);
    }

    [AvaloniaTheory]
    [MemberData(nameof(RechnerIds))]
    public void On_an_unfolded_phone_the_pad_comes_only_while_a_number_is_typed(string id)
    {
        var duo = Open(id, 867, 669);
        var pad = Only<Ziffernfeld>(duo);
        duo.Capture($"rechner-{id}-duo.png");
        Assert.False(pad.IsEffectivelyVisible);

        var box = Boxes(duo)[0];
        box.Focus();
        PhoneRender.Settle();
        duo.Capture($"rechner-{id}-duo-ziffern.png");

        Assert.True(pad.IsEffectivelyVisible);
        Assert.True(In(duo, box).X > In(duo, Only<Rechnerseite>(duo).Children[1]).Right);
        Assert.True(In(duo, box).Bottom <= In(duo, pad).Y);
    }

    [AvaloniaFact]
    public void A_field_under_the_pad_that_comes_up_is_scrolled_into_sight()
    {
        var tablet = Open(SeilwindeModule.HelperId, Long, Short);

        var last = Boxes(tablet)[^1];
        last.Focus();
        PhoneRender.Settle();

        Assert.True(In(tablet, last).Bottom <= In(tablet, Only<Ziffernfeld>(tablet)).Y, $"The field lies at {In(tablet, last)}.");
    }

    [AvaloniaFact]
    public void A_reference_tab_without_input_keeps_to_a_column_in_the_middle()
    {
        var tablet = Open(StrahlenschutzModule.HelperId, Long, Short);
        Assert.IsType<StrahlenschutzViewModel>(tablet.Shell.Current).IsEinsatz = true;
        PhoneRender.Settle();
        tablet.Capture("strahlenschutz-einsatz-tablet.png");

        var page = In(tablet, Only<Rechnerseite>(tablet).Children[1]);

        Assert.Equal(640, page.Width, precision: 0);
        Assert.Equal((Long + 264) / 2.0, page.Center.X, precision: 0);
        Assert.False(Only<Ziffernfeld>(tablet).IsEffectivelyVisible);
    }
}
