using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FwAssist.Composition;
using FwAssist.Helpers.Baustoffe;
using FwAssist.Helpers.Hydranten;
using FwAssist.Helpers.Sandsack;
using FwAssist.Helpers.Schaummittel;
using FwAssist.Helpers.Seilwinde;
using FwAssist.Helpers.Strahlenschutz;
using FwAssist.Helpers.Zmz;
using FwAssist.Ui.Views;

namespace FwAssist.Acceptance.Tests;

// On a tablet or a phone held sideways a page keeps to one column in the middle instead of
// stretching a tile or a button across the whole screen. The Hydrantenkarte, the Übersicht and the
// Rechner use the screen (#129); TabletLayoutTests and RechnerTabletTests hold how.
public class ContentColumnTests
{
    private const double Column = 640;
    private const int Tablet = 800;

    // The Übersicht is the third kind. The Rechner put their input beside the result.
    private static readonly string[] Wide =
    [
        HydrantenModule.HelperId,
        SchaummittelModule.HelperId,
        SandsackModule.HelperId,
        SeilwindeModule.HelperId,
        StrahlenschutzModule.HelperId,
        BaustoffeModule.HelperId,
    ];

    public static TheoryData<string> Pages
    {
        get
        {
            var pages = new TheoryData<string> { "Einstellungen", "Info" };
            foreach (var module in CompositionRoot.Modules.Where(m => !Wide.Contains(m.Id)))
            {
                pages.Add(module.Id);
            }

            return pages;
        }
    }

    private static PhoneRender Open(string page, int width)
    {
        var phone = new PhoneRender();
        phone.Window.Width = width;
        switch (page)
        {
            case "Übersicht":
                break;
            case "Einstellungen":
                phone.Shell.Home.OpenSettingsCommand.Execute(null);
                break;
            case "Info":
                phone.Shell.Home.OpenAboutCommand.Execute(null);
                break;
            default:
                phone.Shell.Open(page);
                break;
        }

        PhoneRender.Settle();
        return phone;
    }

    // The view the shell shows for the current page, and where it lies in the window.
    private static Rect PageBounds(PhoneRender phone)
    {
        var page = phone.Window.GetVisualDescendants().OfType<ContentControl>().Single(c => c.Name == "Page");
        var view = page.GetVisualDescendants().OfType<UserControl>().First();
        var at = view.TranslatePoint(default, phone.Window) ?? throw new InvalidOperationException("The page is not in the window.");
        return new Rect(at, view.Bounds.Size);
    }

    [AvaloniaTheory]
    [MemberData(nameof(Pages))]
    public void On_a_tablet_a_page_keeps_to_a_column_in_the_middle(string page)
    {
        var phone = Open(page, Tablet);

        var bounds = PageBounds(phone);

        Assert.Equal(Column, bounds.Width, precision: 0);
        Assert.Equal((Tablet - Column) / 2, bounds.X, precision: 0);
    }

    [AvaloniaTheory]
    [MemberData(nameof(Pages))]
    public void On_a_phone_a_page_is_as_wide_as_the_screen(string page)
    {
        var phone = Open(page, 412);

        var bounds = PageBounds(phone);

        Assert.Equal(412, bounds.Width, precision: 0);
        Assert.Equal(0, bounds.X, precision: 0);
    }

    public static TheoryData<string> WidePages => [.. Wide, "Übersicht"];

    [AvaloniaTheory]
    [MemberData(nameof(WidePages))]
    public void The_overview_the_Hydrantenkarte_and_the_Rechner_keep_the_whole_screen(string page)
    {
        var phone = Open(page, Tablet);

        var bounds = PageBounds(phone);

        Assert.Equal(Tablet, bounds.Width, precision: 0);
        Assert.Equal(0, bounds.X, precision: 0);
    }

    [AvaloniaFact]
    public void The_tabs_of_a_helper_lie_in_the_column_above_what_they_switch()
    {
        var phone = Open(ZmzModule.HelperId, Tablet);

        var tabs = phone.Window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Tabs");
        var at = tabs.TranslatePoint(default, phone.Window) ?? throw new InvalidOperationException("The tabs are not in the window.");

        Assert.Equal((Tablet - Column) / 2, at.X, precision: 0);
        Assert.Equal(Column, tabs.Bounds.Width, precision: 0);
    }

    // A field is a UserControl too, shown through a ContentControl of its own. Only the page the
    // shell shows is limited.
    [AvaloniaFact]
    public void A_field_inside_a_page_is_not_limited_itself()
    {
        var phone = Open(SandsackModule.HelperId, Tablet);

        var fields = phone.Window.GetVisualDescendants().OfType<NumberFieldView>().ToList();

        Assert.NotEmpty(fields);
        Assert.All(fields, f => Assert.True(double.IsPositiveInfinity(f.MaxWidth), $"a field is limited to {f.MaxWidth}"));
    }
}
