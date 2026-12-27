using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using FwAssist.AppLogic.Helpers;
using FwAssist.AppLogic.Licences;
using FwAssist.AppLogic.Referenz;
using FwAssist.AppLogic.Services;
using FwAssist.AppLogic.Services.Documents;
using FwAssist.AppLogic.Services.Location;
using FwAssist.AppLogic.Services.Map;
using FwAssist.AppLogic.ViewModels;
using FwAssist.Composition;
using FwAssist.Core.Map;
using FwAssist.Helpers.Baustoffe;
using FwAssist.Helpers.DekonPlatz;
using FwAssist.Helpers.Dokumente;
using FwAssist.Helpers.Elektro;
using FwAssist.Helpers.Erstmassnahmen;
using FwAssist.Helpers.Funkalphabet;
using FwAssist.Helpers.Hydranten;
using FwAssist.Helpers.Hydranten.Ui;
using FwAssist.Helpers.Kennzeichnungen;
using FwAssist.Helpers.Kennzeichnungen.Ui;
using FwAssist.Helpers.Motorsaege;
using FwAssist.Helpers.RthLandeplatz;
using FwAssist.Helpers.Sandsack;
using FwAssist.Helpers.Schaummittel;
using FwAssist.Helpers.Seilwinde;
using FwAssist.Helpers.Stoppuhr;
using FwAssist.Helpers.Strahlenschutz;
using FwAssist.Helpers.Tuis;
using FwAssist.Helpers.Zmz;
using FwAssist.Ui.Controls;
using FwAssist.Ui.Map;

namespace FwAssist.Acceptance.Tests;

// The screens a new user sees, in order. Doubles as the screenshot source: `make screenshots`,
// `make phone-screenshots` and `make play-screenshots` run this class with RENDER_OUT set.
public class DemoFlowRenderTests
{
    private static List<string?> Texts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

    // The spelled line only: the reference table below it shows every code word anyway.
    private static string? SpelledLine(Control root)
    {
        var spelled = root.GetVisualDescendants().OfType<TextBlock>().Single(c => c.Name == "Spelled");
        Assert.True(spelled.IsVisible);
        return spelled.Text;
    }

    // The result lines only, label then value: the form above them holds similar words.
    private static List<string?> ResultTexts(Control root)
    {
        var results = root.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "Results");
        Assert.True(results.IsEffectivelyVisible);
        return Texts(results);
    }

    private static SchaummittelViewModel OpenSchaummittel(PhoneRender phone)
    {
        phone.Shell.Open(SchaummittelModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<SchaummittelViewModel>().First();
    }

    [AvaloniaFact]
    public void Home_lists_every_helper_with_its_summary()
    {
        var phone = new PhoneRender();

        var texts = Texts(phone.Window);
        foreach (var module in CompositionRoot.Modules)
        {
            Assert.Contains(module.Title, texts);
            Assert.Contains(module.Summary, texts);
        }

        Assert.Equal(HelperCategory.All.Select(c => c.Title), GroupHeaders(phone).Select(AutomationProperties.GetName));

        phone.Capture("01-uebersicht.png");
    }

    private static List<ToggleButton> GroupHeaders(PhoneRender phone) =>
        phone.Window.GetVisualDescendants().OfType<ToggleButton>().Where(b => b.Classes.Contains("group-header")).ToList();

    private static Button TileOf(PhoneRender phone, string title) =>
        phone.Window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.Classes.Contains("tile") && b.DataContext is HelperTileViewModel tile && tile.Title == title);

    // The phone keeps the render size, so a screenshot run gets the size it asked for.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tapping_a_group_header_folds_and_unfolds_only_that_group(bool tablet)
    {
        var phone = new PhoneRender();
        if (tablet)
        {
            phone.Window.Width = 800;
        }

        PhoneRender.Settle();

        // A page is at most 640 wide, ContentMaxWidth: on the tablet the header fills that column.
        var width = Math.Min(phone.Window.Width, 640);
        var brand = GroupHeaders(phone)[0];
        var schaummittel = TileOf(phone, new SchaummittelModule().Title);
        var rth = TileOf(phone, new RthLandeplatzModule().Title);

        Assert.All(GroupHeaders(phone), h => Assert.True(h.Bounds.Height >= 48, $"{AutomationProperties.GetName(h)} is {h.Bounds.Height} high"));
        Assert.True(brand.Bounds.Width >= width - 40, $"the header is {brand.Bounds.Width} wide");
        Assert.True(brand.IsChecked);

        Tap(phone, brand);

        Assert.False(brand.IsChecked);
        Assert.False(schaummittel.IsEffectivelyVisible);
        Assert.True(rth.IsEffectivelyVisible);
        Assert.False(phone.Shell.Home.Groups[0].IsExpanded);
        if (!tablet)
        {
            // A phone has no hover; a mouse left on the header would paint one into the picture.
            phone.Window.MouseMove(new Point(0, phone.Window.Height - 1));
            PhoneRender.Settle();
            phone.Capture("uebersicht-zugeklappt.png");
        }

        Tap(phone, brand);

        Assert.True(brand.IsChecked);
        Assert.True(schaummittel.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Info_on_the_home_screen_opens_the_about_page()
    {
        var phone = new PhoneRender();
        var info = phone.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AboutButton");

        Assert.True(info.Bounds.Height >= 48, $"INFO is {info.Bounds.Height} high");
        Assert.NotNull(info.Command);
        info.Command.Execute(null);
        PhoneRender.Settle();

        var texts = Texts(phone.Window);
        Assert.Contains("0.1.0", texts);
        Assert.Contains("Ein Projekt von CodeForFire", texts);
        Assert.Contains("https://www.github.com/codeforfire/FwAssist", texts);
        Assert.Contains("Veröffentlicht unter der MIT-Lizenz.", texts);
        Assert.Contains("Copyright (C) 2026 Christian Arlt", texts);
        Assert.True(phone.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RepositoryLink").Bounds.Height >= 48);

        // Google Play wants the privacy policy reachable inside the app, not only on the listing.
        Assert.Contains("DATENSCHUTZ", texts);
        Assert.Contains("https://codeforfire.github.io/fwassist/datenschutz/", texts);
        var privacy = phone.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PrivacyPolicyLink");
        Assert.True(privacy.IsEffectivelyVisible);
        Assert.True(privacy.Bounds.Height >= 48, $"the privacy link is {privacy.Bounds.Height} high");

        phone.Capture("11-info.png");
    }

    // The MIT text and every shipped licence can be read in the app, folded out in place (#42).
    [AvaloniaFact]
    public void The_about_page_folds_out_the_licences_and_shows_a_text_verbatim()
    {
        var phone = new PhoneRender();
        phone.Shell.Home.OpenAboutCommand.Execute(null);
        PhoneRender.Settle();
        var toggle = phone.Window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "LicencesToggle");
        Assert.True(toggle.Bounds.Height >= 48, $"LIZENZEN is {toggle.Bounds.Height} high");
        Assert.False(Named(phone, "Licences").IsEffectivelyVisible);

        Tap(phone, toggle);

        var licences = Named(phone, "Licences");
        Assert.True(licences.IsEffectivelyVisible);
        var texts = VisibleTexts(licences);
        Assert.All(ThirdPartyLicences.Components, c => Assert.Contains(c.Name, texts));
        var documents = licences.GetVisualDescendants().OfType<ToggleButton>().ToList();
        Assert.Equal(ThirdPartyLicences.Components.Sum(c => c.Documents.Count), documents.Count);
        Assert.All(documents, d => Assert.True(d.Bounds.Height >= 48, $"{AutomationProperties.GetName(d)} is {d.Bounds.Height} high"));
        Assert.Equal("Lizenztext LICENSE", AutomationProperties.GetName(documents[0]));

        Tap(phone, documents[0]);

        var text = licences.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.IsEffectivelyVisible);
        Assert.Equal(ThirdPartyLicences.Read(ThirdPartyLicences.Components[0].Documents[0]), text.Text);
        Assert.True(text.Bounds.Right <= licences.Bounds.Width, "The licence text runs off the screen.");
        var scroller = phone.Window.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.IsEffectivelyVisible);
        scroller.Offset = new Vector(0, toggle.TranslatePoint(default, (Visual)scroller.Content!)?.Y ?? 0);
        PhoneRender.Settle();
        phone.Capture("lizenzen.png");
    }

    [AvaloniaFact]
    public void Tapping_the_stoppuhr_tile_opens_it_and_the_time_runs()
    {
        var phone = new PhoneRender();
        var tile = TileOf(phone, "Stoppuhr");

        Assert.NotNull(tile.Command);
        tile.Command.Execute(null);
        PhoneRender.Settle();
        var start = phone.Window.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "START"));
        Assert.NotNull(start.Command);
        start.Command.Execute(null);
        phone.Time.Advance(TimeSpan.FromSeconds(247));
        phone.Ticker.Tick();
        PhoneRender.Settle();

        var texts = Texts(phone.Window);
        Assert.Contains("04:07", texts);
        Assert.Contains("Stoppuhr", texts);
        Assert.True(phone.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "HomeButton").IsVisible);

        phone.Capture("02-stoppuhr.png");
    }

    // Past the Höchstzeit the time turns red and says so in words; the last Zeitansage stays on screen (#99).
    [AvaloniaFact]
    public void The_stoppuhr_holds_a_leistungspruefung_to_its_zeitansagen_and_hoechstzeit()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(StoppuhrModule.HelperId);
        PhoneRender.Settle();
        var brand = phone.Window.GetVisualDescendants().OfType<RadioButton>().Single(b => b.DataContext is VorgabeOption { Label: "BRAND I" });
        Assert.Equal(Leistungspruefung.Vorgaben[0].Title, AutomationProperties.GetName(brand));
        Assert.True(brand.Bounds.Height >= 48, $"BRAND I is {brand.Bounds.Height} high");

        brand.IsChecked = true;
        PhoneRender.Settle();
        var start = phone.Window.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "START"));
        start.Command?.Execute(null);
        phone.Time.Advance(TimeSpan.FromSeconds(195));
        phone.Ticker.Tick();
        PhoneRender.Settle();

        var texts = VisibleTexts(phone.Window);
        Assert.Contains("03:15", texts);
        Assert.Contains(StoppuhrViewModel.UeberschrittenText, texts);
        Assert.Contains("180 s – Zeitansage", texts);
        Assert.Contains("Höchstzeit 03:10 · Zeitmarken 60 s, 120 s, 180 s", texts);
        Assert.Contains(Leistungspruefung.Vorgaben[0].Start, texts);
        var display = (TextBlock)Named(phone, "Display");
        Assert.True(phone.Window.TryFindResource("SignalColor", phone.Window.ActualThemeVariant, out var signal));
        Assert.Equal(signal, Assert.IsType<ISolidColorBrush>(display.Foreground, exactMatch: false).Color);

        phone.Capture("24-stoppuhr-leistungspruefung.png");
    }

    // A mis-tap with gloves while it ran changed the marks being followed (#179).
    [AvaloniaFact]
    public void The_vorgabe_is_locked_until_the_stoppuhr_is_back_at_zero()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(StoppuhrModule.HelperId);
        var vm = Assert.IsType<StoppuhrViewModel>(phone.Shell.Current);
        vm.Vorgaben.Single(o => o.Id == EigeneZeiten.Id).IsSelected = true;
        vm.Hoechstzeit = "3:00";
        vm.Marken = "1:30 Wasser am Verteiler";
        vm.StartStopCommand.Execute(null);
        phone.Time.Advance(TimeSpan.FromSeconds(42));
        phone.Ticker.Tick();
        PhoneRender.Settle();
        phone.Capture("stoppuhr-vorgabe-gesperrt.png");

        var options = phone.Window.GetVisualDescendants().OfType<RadioButton>().Where(b => b.GroupName == "Vorgabe").ToList();
        Assert.Equal(vm.Vorgaben.Count, options.Count);
        Assert.True(options.Single(b => b.DataContext is VorgabeOption { Label: "EIGENE" }).IsChecked);
        AssertLocked(true, "while running");

        vm.StartStopCommand.Execute(null);
        PhoneRender.Settle();
        AssertLocked(true, "after STOPP");

        vm.ResetCommand.Execute(null);
        PhoneRender.Settle();
        AssertLocked(false, "after ZURÜCKSETZEN");

        void AssertLocked(bool locked, string when)
        {
            Assert.All(options, b => Assert.True(b.IsEffectivelyEnabled != locked, $"{b.Content} {when}"));
            Assert.Equal(locked, ((TextBox)Named(phone, "Hoechstzeit")).IsReadOnly);
            Assert.Equal(locked, ((TextBox)Named(phone, "Zeitmarken")).IsReadOnly);
            var hint = (TextBlock)Named(phone, "VorgabeGesperrt");
            Assert.Equal(locked, hint.IsEffectivelyVisible);
            Assert.Equal(StoppuhrViewModel.GesperrtText, hint.Text);
        }
    }

    // A mark passed while the screen was off rang only when it woke (#129).
    [AvaloniaFact]
    public void A_running_stoppuhr_holds_the_screen_and_a_time_from_the_phone_s_clock_says_so()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(StoppuhrModule.HelperId);
        var vm = Assert.IsType<StoppuhrViewModel>(phone.Shell.Current);
        PhoneRender.Settle();
        Assert.False(phone.Awake.IsOn);
        Assert.False(Named(phone, "Geschaetzt").IsVisible);

        vm.StartStopCommand.Execute(null);
        phone.Shell.GoHome();

        Assert.Equal([StoppuhrModule.HelperId], phone.Awake.Holders);

        phone.Shell.Open(StoppuhrModule.HelperId);
        vm.StartStopCommand.Execute(null);

        Assert.False(phone.Awake.IsOn);

        vm.IsGeschaetzt = true;
        PhoneRender.Settle();

        var hint = (TextBlock)Named(phone, "Geschaetzt");
        Assert.True(hint.IsEffectivelyVisible);
        Assert.Equal(StoppuhrViewModel.GeschaetztText, hint.Text);
        phone.Capture("stoppuhr-nach-neustart.png");
    }

    // One tap on FZG LÖSCHEN lost the vehicle; one on ZURÜCKSETZEN every number typed (#129).
    [AvaloniaFact]
    public void Fzg_loeschen_asks_before_the_vehicle_is_gone()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        PhoneRender.Settle();
        Assert.False(Named(phone, "ConfirmLoeschen").IsEffectivelyVisible);
        var loeschen = phone.Window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "FZG LÖSCHEN"));

        loeschen.Command?.Execute(null);
        PhoneRender.Settle();

        Assert.True(Named(phone, "ConfirmLoeschen").IsEffectivelyVisible);
        Assert.False(loeschen.IsEffectivelyVisible);
        Assert.False(Named(phone, "Nearest").IsEffectivelyVisible);
        Assert.Contains(HydrantenkarteViewModel.LoeschenFrage, VisibleTexts(Named(phone, "ConfirmLoeschen")));
        var really = (Button)Named(phone, "ReallyLoeschen");
        var keep = (Button)Named(phone, "KeepFahrzeug");
        Assert.True(really.Bounds.Height >= 48 && keep.Bounds.Height >= 48, "A button of the question is lower than 48.");
        phone.Capture("hydranten-fzg-loeschen-frage.png");

        keep.Command?.Execute(null);
        PhoneRender.Settle();

        Assert.Equal(FictionalRegionPack.Musterstrasse1, vm.Fahrzeug);
        Assert.False(Named(phone, "ConfirmLoeschen").IsEffectivelyVisible);
        Assert.True(loeschen.IsEffectivelyVisible);

        loeschen.Command?.Execute(null);
        really.Command?.Execute(null);
        PhoneRender.Settle();

        Assert.Null(vm.Fahrzeug);
        Assert.False(Named(phone, "ConfirmLoeschen").IsEffectivelyVisible);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, ((TextBlock)Named(phone, "StatusText")).Text);
    }

    [AvaloniaFact]
    public void Zuruecksetzen_in_a_rechner_offers_rueckgaengig_above_it_until_a_number_is_typed()
    {
        var phone = new PhoneRender();
        var page = FilledSandsack(phone);
        var undo = (Button)Named(phone, "UndoButton");
        var reset = (Button)Named(phone, "ResetButton");
        Assert.False(undo.IsEffectivelyVisible);

        reset.Command?.Execute(null);
        PhoneRender.Settle();

        Assert.True(undo.IsEffectivelyVisible);
        Assert.Equal("RÜCKGÄNGIG", undo.Content);
        Assert.True(undo.Bounds.Height >= 48, $"RÜCKGÄNGIG is {undo.Bounds.Height} high");
        Assert.True(undo.Bounds.Bottom <= reset.Bounds.Top, "RÜCKGÄNGIG lies on ZURÜCKSETZEN.");
        phone.Capture("sandsack-nach-zuruecksetzen.png");

        undo.Command?.Execute(null);
        PhoneRender.Settle();

        Assert.Equal("100", page.Laenge.Text);
        Assert.True(Named(phone, "ResultPanel").IsEffectivelyVisible);
        Assert.False(undo.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Schaummittel_strahlenschutz_and_the_stoppuhr_offer_rueckgaengig_too()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(SchaummittelModule.HelperId);
        var schaum = Assert.IsType<SchaummittelViewModel>(phone.Shell.Current);
        schaum.Laenge.Text = "10";
        schaum.ResetCommand.Execute(null);
        PhoneRender.Settle();
        Assert.True(Named(phone, "UndoButton").IsEffectivelyVisible);

        phone.Shell.Open(StrahlenschutzModule.HelperId);
        var strahlen = Assert.IsType<StrahlenschutzViewModel>(phone.Shell.Current);
        strahlen.IsTkz = true;
        strahlen.Tkz.Text = "5";
        strahlen.ResetCommand.Execute(null);
        PhoneRender.Settle();
        Assert.True(Named(phone, "UndoButton").IsEffectivelyVisible);

        // The reference tabs have nothing to reset, so nothing to take back either.
        strahlen.IsEinsatz = true;
        PhoneRender.Settle();
        Assert.False(Named(phone, "UndoButton").IsEffectivelyVisible);

        phone.Shell.Open(StoppuhrModule.HelperId);
        var uhr = Assert.IsType<StoppuhrViewModel>(phone.Shell.Current);
        PhoneRender.Settle();
        Assert.False(Named(phone, "UndoButton").IsEffectivelyVisible);
        uhr.StartStopCommand.Execute(null);
        phone.Time.Advance(TimeSpan.FromSeconds(83));
        uhr.StartStopCommand.Execute(null);
        uhr.ResetCommand.Execute(null);
        PhoneRender.Settle();

        var undo = (Button)Named(phone, "UndoButton");
        Assert.True(undo.IsEffectivelyVisible);
        phone.Capture("stoppuhr-nach-zuruecksetzen.png");

        undo.Command?.Execute(null);
        PhoneRender.Settle();

        Assert.Equal("01:23", uhr.Display);
        Assert.False(undo.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Reihenfolge_zuruecksetzen_offers_rueckgaengig()
    {
        var phone = new PhoneRender();
        OpenSettings(phone, SettingsPage.Uebersicht);
        var order = Assert.IsType<HelperOrderSection>(Assert.IsType<SettingsViewModel>(phone.Shell.Current).Order);
        var before = order.Ids;
        var undo = (Button)Named(phone, "UndoResetOrder");
        Assert.False(undo.IsEffectivelyVisible);
        order.MoveGroup(2, 0);
        var moved = order.Ids;

        ((Button)Named(phone, "ResetOrder")).Command?.Execute(null);
        PhoneRender.Settle();

        Assert.Equal(before, order.Ids);
        Assert.True(undo.IsEffectivelyVisible);
        undo.BringIntoView();
        PhoneRender.Settle();
        phone.Capture("einstellungen-reihenfolge-rueckgaengig.png");

        undo.Command?.Execute(null);
        PhoneRender.Settle();

        Assert.Equal(moved, order.Ids);
        Assert.False(undo.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Settings_list_a_launcher_icon_switch_per_helper()
    {
        var phone = new PhoneRender();
        OpenSettings(phone, SettingsPage.Symbole);

        var toggles = Named(phone, "LauncherIcons").GetVisualDescendants().OfType<ToggleSwitch>().ToList();
        Assert.Equal(CompositionRoot.Modules.Count, toggles.Count);
        Assert.All(toggles, t => Assert.True(t.IsChecked));

        phone.Capture("03-einstellungen.png");
    }

    // Only the 52 x 32 dp switch took a tap; now the row does, and it is the one stop a screen
    // reader makes, with the helper's name and the state (#129).
    [AvaloniaFact]
    public void A_tap_anywhere_on_a_launcher_icon_row_switches_it()
    {
        var phone = new PhoneRender();
        OpenSettings(phone, SettingsPage.Symbole);
        var rows = Named(phone, "LauncherIcons").GetVisualDescendants().OfType<ToggleButton>().Where(b => b.Classes.Contains("switch-row")).ToList();
        Assert.Equal(CompositionRoot.Modules.Count, rows.Count);
        var row = rows[0];
        var module = CompositionRoot.Modules[0];
        var shown = row.GetVisualDescendants().OfType<ToggleSwitch>().Single();

        Assert.Equal(module.Title, AutomationProperties.GetName(row));
        Assert.True(row.Bounds.Height >= 48 - 0.5, $"The row is {row.Bounds.Height} high.");
        Assert.True(row.Bounds.Width >= Math.Min(phone.Window.Width, 640) - 32 - 0.5, $"The row is {row.Bounds.Width} wide.");
        Assert.Contains(shown.GetVisualAncestors(), a => a is SilentContent); // Only shows the state (#225).

        Tap(phone, row);
        PhoneRender.Settle();

        Assert.False(row.IsChecked);
        Assert.False(shown.IsChecked);
        Assert.False(phone.Icons.IsEnabled(module.Id));

        Tap(phone, row);
        PhoneRender.Settle();

        Assert.True(shown.IsChecked);
        Assert.True(phone.Icons.IsEnabled(module.Id));
    }

    // With many helpers, turning every icon off one by one is a long way: one switch above the list
    // does it, and turning it on again brings back the icons that were on, not all of them.
    [AvaloniaFact]
    public void One_switch_above_the_helpers_takes_every_icon_off_and_brings_back_those_that_were_on()
    {
        var phone = new PhoneRender();
        OpenSettings(phone, SettingsPage.Symbole);
        var off = CompositionRoot.Modules[1].Id;
        phone.Icons.ChangeOutside(off, false);
        var all = (ToggleButton)Named(phone, "AllIcons");
        var list = Named(phone, "LauncherIcons");
        var newHelpers = (ToggleButton)Named(phone, "NewHelperIcons");

        Assert.Equal("Eigene Symbole für Helfer", AutomationProperties.GetName(all));
        Assert.True(all.Bounds.Height >= 48 - 0.5, $"The row is {all.Bounds.Height} high.");
        Assert.True(all.TranslatePoint(default, list)?.Y < 0, "The switch is not above the helpers.");
        Assert.True(newHelpers.IsEffectivelyVisible);
        Assert.False(Named(phone, "NoIcons").IsVisible);

        Tap(phone, all);
        PhoneRender.Settle();

        Assert.False(all.IsChecked);
        Assert.All(CompositionRoot.Modules, m => Assert.False(phone.Icons.IsEnabled(m.Id)));
        Assert.False(list.IsEffectivelyVisible);
        Assert.False(newHelpers.IsEffectivelyVisible);
        Assert.True(Named(phone, "NoIcons").IsEffectivelyVisible);
        phone.Capture("einstellungen-symbole-aus.png");

        Tap(phone, all);
        PhoneRender.Settle();

        Assert.True(list.IsEffectivelyVisible);
        Assert.False(phone.Icons.IsEnabled(off));
        Assert.All(CompositionRoot.Modules.Where(m => !string.Equals(m.Id, off, StringComparison.Ordinal)), m => Assert.True(phone.Icons.IsEnabled(m.Id)));

        Tap(phone, newHelpers);
        PhoneRender.Settle();

        Assert.False(Assert.IsType<SettingsViewModel>(phone.Shell.Current).Icons?.NewHelpersGetIcon);
    }

    // Dragging is a gesture a screen reader, a switch and a thick glove cannot make (#129).
    [AvaloniaFact]
    public void The_arrows_in_einstellungen_move_a_helper_inside_its_bereich_on_the_overview()
    {
        var phone = new PhoneRender();
        var first = CompositionRoot.Modules[0].Title;
        var second = CompositionRoot.Modules[1].Title;
        OpenSettings(phone, SettingsPage.Uebersicht);
        var buttons = Named(phone, "HelperOrderGroups").GetVisualDescendants().OfType<Button>().ToList();
        var down = buttons.Single(b => AutomationProperties.GetName(b) == first + " nach unten");
        var up = buttons.Single(b => AutomationProperties.GetName(b) == first + " nach oben");

        Assert.False(up.IsEffectivelyEnabled);
        Assert.True(down.IsEffectivelyEnabled);
        Assert.True(down.Bounds.Width >= 48 - 0.5 && down.Bounds.Height >= 48 - 0.5);

        // At a large font the first row lies below the fold, and a tap there hits nothing.
        down.BringIntoView();
        PhoneRender.Settle();
        Tap(phone, down);
        PhoneRender.Settle();

        var order = Assert.IsType<SettingsViewModel>(phone.Shell.Current).Order;
        Assert.NotNull(order);
        Assert.Equal([second, first], order.Groups[0].Rows.Take(2).Select(r => r.Title));
        Assert.Equal($"{first}, Platz 2 von {order.Groups[0].Rows.Count}", phone.ScreenReader.Said[^1]);
        phone.Capture("einstellungen-reihenfolge-pfeile.png");

        phone.Shell.GoHome();
        PhoneRender.Settle();
        var tiles = Named(phone, "Groups").GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("tile")).Select(b => (b.DataContext as HelperTileViewModel)?.Title).ToList();
        Assert.True(tiles.IndexOf(second) < tiles.IndexOf(first));
    }

    // Einstellungen shows the Bereiche the overview shows, and an arrow moves one whole (#257).
    [AvaloniaFact]
    public void The_arrow_of_a_bereich_in_einstellungen_moves_it_with_its_helpers_on_the_overview()
    {
        var phone = new PhoneRender();
        var index = CompositionRoot.Modules.ToList().FindIndex(m => m.Category != CompositionRoot.Modules[0].Category);
        var group = CompositionRoot.Modules[index].Category;
        OpenSettings(phone, SettingsPage.Uebersicht);
        var up = Named(phone, "HelperOrderGroups").GetVisualDescendants().OfType<Button>()
            .Single(b => AutomationProperties.GetName(b) == $"Bereich {group.Title} nach oben");
        Assert.True(up.IsEffectivelyEnabled);

        Tap(phone, up);
        PhoneRender.Settle();

        Assert.Equal($"Bereich {group.Title}, Platz 1 von {HelperCategory.All.Count}", phone.ScreenReader.Said[^1]);
        phone.Shell.GoHome();
        PhoneRender.Settle();
        Assert.Equal(group.Title, AutomationProperties.GetName(GroupHeaders(phone)[0]));
        Assert.Equal(
            CompositionRoot.Modules[0].Category.Title,
            AutomationProperties.GetName(GroupHeaders(phone)[1]));
    }

    // The road graph is a download of its own, offered in the row of the installed pack it was
    // built with (#60).
    [AvaloniaFact]
    public async Task An_installed_kartenpaket_offers_its_road_graph_in_its_row()
    {
        var phone = new PhoneRender(roads: false);
        OpenSettings(phone, SettingsPage.Karten);
        var maps = Assert.IsType<SettingsViewModel>(phone.Shell.Current).Maps;
        Assert.NotNull(maps);

        await maps.LoadCatalogCommand.ExecuteAsync(null);
        PhoneRender.Settle();

        var button = phone.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "InstallRoads" && b.IsEffectivelyVisible);
        Assert.Equal("STRASSENNETZ LADEN", button.Content);
        Assert.Same(maps.Packs.Single(p => p.Slug == "ffb"), button.DataContext);
        Assert.Contains("Straßennetz für Routen: 16 MB", Texts(phone.Window).ToList());
        Assert.True(button.Bounds.Height >= 48);
        button.BringIntoView();
        PhoneRender.Settle();
        phone.Capture("einstellungen-kartenpakete-strassennetz.png");
    }

    // A failure and "ist installiert" were the same grey line. A failure is framed and carries a
    // sign now, and a list on its way shows that it is (#129).
    [AvaloniaFact]
    public void A_kartenpaket_failure_a_notice_and_a_loading_list_each_look_their_part()
    {
        var phone = new PhoneRender();
        OpenSettings(phone, SettingsPage.Karten);
        var maps = Assert.IsType<SettingsViewModel>(phone.Shell.Current).Maps;
        Assert.NotNull(maps);
        Assert.False(Named(phone, "MapPacksError").IsVisible);
        Assert.False(Named(phone, "MapPacksStatus").IsVisible);
        Assert.False(Named(phone, "CatalogLoading").IsVisible);

        maps.IsError = true;
        maps.Status = "Die Liste der Kartenpakete ist beschädigt. Später erneut versuchen.";
        PhoneRender.Settle();

        var error = Named(phone, "MapPacksError");
        Assert.True(error.IsVisible);
        Assert.False(Named(phone, "MapPacksStatus").IsVisible);
        Assert.Equal(maps.Status, ((TextBlock)Named(phone, "MapPacksErrorText")).Text);
        Assert.Single(error.GetVisualDescendants().OfType<PathIcon>());
        Named(phone, "MapPacks").BringIntoView();
        PhoneRender.Settle();
        phone.Capture("einstellungen-kartenpakete-fehler.png");

        maps.IsError = false;
        maps.Status = "„Landkreis Musterkreis“ ist installiert.";
        PhoneRender.Settle();

        Assert.False(Named(phone, "MapPacksError").IsVisible);
        Assert.True(Named(phone, "MapPacksStatus").IsVisible);
        phone.Capture("einstellungen-kartenpakete-hinweis.png");

        maps.Status = null;
        maps.IsCatalogLoading = true;
        PhoneRender.Settle();

        var loading = Named(phone, "CatalogLoading");
        Assert.True(loading.IsVisible);
        var bar = loading.GetVisualDescendants().OfType<ProgressBar>().Single();
        Assert.True(bar.IsIndeterminate);
        Assert.Equal("Liste wird geladen", AutomationProperties.GetName(bar));
        phone.Capture("einstellungen-kartenpakete-laedt.png");
    }

    [AvaloniaFact]
    public void Dragging_a_bereich_by_its_grip_in_einstellungen_moves_it_on_the_overview()
    {
        var phone = new PhoneRender();

        // The second Bereich, with all its helpers, moves above the first.
        var index = CompositionRoot.Modules.ToList().FindIndex(m => m.Category != CompositionRoot.Modules[0].Category);
        var first = CompositionRoot.Modules[0].Title;
        var group = CompositionRoot.Modules[index].Category;

        // On its own tab the list starts at the top, so the Bereiche and the space above them are
        // on the screen as the page opens (#247).
        OpenSettings(phone, SettingsPage.Uebersicht);
        var grip = phone.Window.GetVisualDescendants().OfType<Border>()
            .Single(b => AutomationProperties.GetName(b) == $"Bereich {group.Title} verschieben");
        var above = phone.Window.GetVisualDescendants().OfType<Border>()
            .First(b => b.Classes.Contains("order-group")).Bounds.Height;
        var start = grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), phone.Window);
        Assert.NotNull(start);
        Assert.True(above > 0);

        // Up past most of the first Bereich, in small steps as a finger moves, and let go there.
        var distance = above * 0.8;
        phone.Window.MouseDown(start.Value, MouseButton.Left);
        for (var step = 1; step <= 10; step++)
        {
            phone.Window.MouseMove(start.Value - new Point(0, distance * step / 10));
        }

        phone.Window.MouseUp(start.Value - new Point(0, distance), MouseButton.Left);
        PhoneRender.Settle();
        phone.Capture("einstellungen-reihenfolge-bereiche.png");
        phone.Shell.GoHome();
        PhoneRender.Settle();

        // The Bereich comes up with its helpers in their order, and the first Bereich follows it.
        var partners = CompositionRoot.Modules
            .Where(m => m.Category == group)
            .Select(m => m.Title)
            .ToList();
        var third = partners[0];
        partners.RemoveAt(0);
        Assert.NotEqual(group, CompositionRoot.Modules[0].Category);
        var tiles = Named(phone, "Groups").GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("tile")).Select(b => (b.DataContext as HelperTileViewModel)?.Title).ToList();
        Assert.Equal<string?>([third, .. partners, first], tiles.Take(partners.Count + 2));
        Assert.Equal(group.Title, AutomationProperties.GetName(GroupHeaders(phone)[0]));
    }

    // A drag in Einstellungen, picked up at the grip of the helper at index, and moved up by rows.
    private static (HelperOrderSection Order, Point At) StartDrag(PhoneRender phone, int index, double rows)
    {
        OpenSettings(phone, SettingsPage.Uebersicht);
        var order = Assert.IsType<SettingsViewModel>(phone.Shell.Current).Order;
        Assert.NotNull(order);
        var grip = phone.Window.GetVisualDescendants().OfType<Border>()
            .Single(b => AutomationProperties.GetName(b) == CompositionRoot.Modules[index].Title + " verschieben");

        // The row itself, not the list's end: with every helper the list is longer than the screen.
        grip.BringIntoView();
        PhoneRender.Settle();
        var rowHeight = grip.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("order-row")).Bounds.Height;
        var start = grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), phone.Window);
        Assert.NotNull(start);
        phone.Window.MouseDown(start.Value, MouseButton.Left);
        for (var step = 1; step <= 10; step++)
        {
            phone.Window.MouseMove(start.Value - new Point(0, rowHeight * rows * step / 10));
        }

        return (order, start.Value - new Point(0, rowHeight * rows));
    }

    [AvaloniaFact]
    public void While_a_helper_is_dragged_the_order_cannot_be_reset()
    {
        var phone = new PhoneRender();
        var (order, at) = StartDrag(phone, 2, 2.2);

        Assert.True(order.IsDragging);
        Assert.False(Named(phone, "ResetOrder").IsEffectivelyEnabled);

        phone.Window.MouseUp(at, MouseButton.Left);
        PhoneRender.Settle();
        Assert.False(order.IsDragging);
        Assert.True(Named(phone, "ResetOrder").IsEffectivelyEnabled);
        Assert.Equal(CompositionRoot.Modules[2].Id, order.Ids[0]);
    }

    [AvaloniaFact]
    public void A_second_finger_let_go_elsewhere_does_not_end_the_first_fingers_drag()
    {
        var phone = new PhoneRender();
        var before = CompositionRoot.Modules.Select(m => m.Id).ToList();
        var (order, at) = StartDrag(phone, 2, 2.2);
        var rows = Named(phone, "HelperOrderGroups");

        // Another finger, touching and letting go of another row while the first still drags.
        var other = new Pointer(Pointer.GetNextFreeId(), PointerType.Touch, isPrimary: false);
        rows.RaiseEvent(new PointerReleasedEventArgs(
            rows, other, phone.Window, new Point(10, 10), 0, new PointerPointProperties(), KeyModifiers.None, MouseButton.Left));
        PhoneRender.Settle();

        Assert.Equal(before, order.Ids);
        Assert.True(order.IsDragging);

        phone.Window.MouseUp(at, MouseButton.Left);
        PhoneRender.Settle();
        Assert.Equal(CompositionRoot.Modules[2].Id, order.Ids[0]);
    }

    [AvaloniaFact]
    public void The_funkalphabet_spells_what_is_typed_and_switches_to_the_din_table()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(FunkalphabetModule.HelperId);
        PhoneRender.Settle();
        var input = phone.Window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "Input");

        input.Text = "Schlauch";
        PhoneRender.Settle();

        Assert.Contains("BOS (DIN 5009:1983)", Texts(phone.Window));
        Assert.Equal("Schule · Ludwig · Anton · Ulrich · Charlotte", SpelledLine(phone.Window));

        phone.Capture("04-funkalphabet.png");

        var alt = phone.Window.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Name == "AltTable");
        var din = phone.Window.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Name == "Din2022Table");
        Assert.True(alt.IsChecked);
        din.IsChecked = true;
        PhoneRender.Settle();

        Assert.False(alt.IsChecked);
        Assert.Contains("DIN 5009:2022", Texts(phone.Window));
        Assert.Equal(
            "Salzwedel · Chemnitz · Hamburg · Leipzig · Aachen · Unna · Chemnitz · Hamburg",
            SpelledLine(phone.Window));

        var nato = phone.Window.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Name == "NatoTable");
        nato.IsChecked = true;
        PhoneRender.Settle();

        Assert.False(din.IsChecked);
        Assert.True(nato.IsChecked);
        Assert.Contains("NATO", Texts(phone.Window));
        Assert.Equal(
            "Sierra · Charlie · Hotel · Lima · Alfa · Uniform · Charlie · Hotel",
            SpelledLine(phone.Window));

        var clear = phone.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ClearButton");
        Assert.NotNull(clear.Command);
        clear.Command.Execute(null);
        PhoneRender.Settle();

        Assert.True(string.IsNullOrEmpty(input.Text));
    }

    [AvaloniaFact]
    public void The_schaummittel_rechner_works_out_a_room_and_shows_only_that_mode()
    {
        var phone = new PhoneRender();
        var page = OpenSchaummittel(phone);
        var panels = phone.Window.GetVisualDescendants().OfType<StackPanel>().ToList();
        var raum = phone.Window.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Name == "RaumMode");
        var vorrat = phone.Window.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Name == "VorratMode");
        Assert.True(raum.IsChecked);
        var tabs = Assert.IsType<TabGrid>(raum.Parent);
        Assert.Equal([raum, vorrat], tabs.Children);
        Assert.Equal(["BENÖTIGTES MATERIAL"], VisibleTexts(raum));
        Assert.Equal(["MAX. MÖGLICHES VOLUMEN"], VisibleTexts(vorrat));

        page.Verschaeumungszahl.Text = "10";
        page.Laenge.Text = "10";
        page.Breite.Text = "5";
        page.Hoehe.Text = "3";
        PhoneRender.Settle();

        Assert.True(page.IsRaum);
        Assert.True(panels.Single(p => p.Name == "RaumFields").IsVisible);
        Assert.False(panels.Single(p => p.Name == "VorratFields").IsVisible);
        Assert.Equal(
            ["Raum", "150,0 m³", "Schaum", "150,0 m³", "Gemisch", "15.000 l", "Schaummittel", "450 l", "Wasser", "14.550 l"],
            ResultTexts(phone.Window));

        phone.Capture("05-schaummittel.png");
    }

    [AvaloniaFact]
    public void The_schaummittel_mode_labels_wrap_rather_than_clip_on_a_320_dp_phone()
    {
        var phone = new PhoneRender();
        phone.Window.Width = 320;
        OpenSchaummittel(phone);

        var modes = phone.Window.GetVisualDescendants().OfType<RadioButton>().Where(b => b.Classes.Contains("tab")).ToList();
        Assert.Equal(2, modes.Count);
        foreach (var mode in modes)
        {
            var label = mode.GetVisualDescendants().OfType<TextBlock>().Single();
            Assert.True(label.Bounds.Right <= mode.Bounds.Width, $"{label.Text} runs {label.Bounds.Right} into {mode.Bounds.Width}");
            Assert.True(label.DesiredSize.Width <= label.Bounds.Width + 1, $"{label.Text} is cut at {label.Bounds.Width}");
            Assert.True(mode.Bounds.Height >= 48, $"{label.Text} is {mode.Bounds.Height} high");
        }
    }

    [AvaloniaFact]
    public void A_bad_schaummittel_value_shows_its_error_under_the_field()
    {
        var phone = new PhoneRender();
        var page = OpenSchaummittel(phone);

        page.Zumischrate.Text = "300";
        PhoneRender.Settle();

        var errors = phone.Window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("field-error") && t.IsEffectivelyVisible)
            .Select(t => t.Text);
        Assert.Equal(["Von 0,1 bis 50 % möglich."], errors);
    }

    [AvaloniaFact]
    public void The_smallest_schaummittel_preset_sets_a_valid_zumischrate()
    {
        var phone = new PhoneRender();
        var page = OpenSchaummittel(phone);
        var button = phone.Window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "0,1 %"));

        Assert.NotNull(button.Command);
        button.Command.Execute(button.CommandParameter);
        PhoneRender.Settle();

        Assert.Equal("0,1", page.Zumischrate.Text);
        Assert.Equal(0.1m, page.Zumischrate.Value);
    }

    [AvaloniaTheory]
    [InlineData("Zumischrate in %", "0,1 %")]
    [InlineData("Zumischrate in %", "1 %")]
    [InlineData("Verschäumungszahl", "LEICHT 500")]
    public void A_schaummittel_preset_sits_beside_its_field_at_glove_size(string field, string preset)
    {
        var phone = new PhoneRender();
        OpenSchaummittel(phone);

        var input = phone.Window.GetVisualDescendants().OfType<TextBox>()
            .Single(t => AutomationProperties.GetName(t) == field);
        var button = phone.Window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, preset));
        var inputTop = input.TranslatePoint(default, phone.Window);
        var buttonTop = button.TranslatePoint(default, phone.Window);

        Assert.NotNull(inputTop);
        Assert.NotNull(buttonTop);
        Assert.Equal(inputTop.Value.Y, buttonTop.Value.Y, precision: 0);
        Assert.True(button.Bounds.Height >= 48, $"{preset} is {button.Bounds.Height} high");
    }

    [AvaloniaFact]
    public void The_schaummittel_zuschlag_is_as_narrow_as_the_fields_with_presets()
    {
        var phone = new PhoneRender();
        var page = OpenSchaummittel(phone);
        page.IsRaum = true;
        PhoneRender.Settle();

        double WidthOf(string field) => phone.Window.GetVisualDescendants().OfType<TextBox>()
            .Single(t => AutomationProperties.GetName(t) == field).Bounds.Width;

        Assert.Equal(WidthOf("Zumischrate in %"), WidthOf("Zuschlag für Verluste in %"), precision: 0);
    }

    [AvaloniaFact]
    public void Every_schaummittel_preset_stays_glove_wide_on_a_320_dp_phone()
    {
        var phone = new PhoneRender();
        phone.Window.Width = 320;
        OpenSchaummittel(phone);

        var presets = phone.Window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("preset")).ToList();

        Assert.Equal(7, presets.Count);
        Assert.All(presets, b => Assert.True(b.Bounds.Width >= 48, $"{b.Content} is {b.Bounds.Width} wide"));
    }

    // 780 dp is about what a 915 dp phone leaves between its status and navigation bars.
    // The explanation below may scroll; the fields and every result may not.
    [AvaloniaFact]
    public void A_whole_schaummittel_room_result_fits_without_scrolling()
    {
        var phone = new PhoneRender();
        phone.Window.Height = 780;

        // A promise for the font size the phone ships with: at 130 % the page scrolls, and may.
        phone.Shell.TextSize.SystemScale = 1.0;
        FilledSchaummittelRaum(phone);

        AssertResultsFit(phone);
    }

    [AvaloniaFact]
    public void The_schaummittel_explains_its_calculation_below_the_result()
    {
        var phone = new PhoneRender();
        var page = FilledSchaummittelRaum(phone);

        Assert.Equal(page.Rechenweg, VisibleTexts(Named(phone, "Rechenweg")));
        Assert.Contains("Gemisch: 150,0 m³ × 1.000 l/m³ ÷ 10 = 15.000 l.", page.Rechenweg);
    }

    private static SchaummittelViewModel FilledSchaummittelRaum(PhoneRender phone)
    {
        var page = OpenSchaummittel(phone);
        page.IsRaum = true;
        page.Verschaeumungszahl.Text = "10";
        page.Laenge.Text = "10";
        page.Breite.Text = "5";
        page.Hoehe.Text = "3";
        PhoneRender.Settle();
        return page;
    }

    private static void AssertResultsFit(PhoneRender phone)
    {
        var form = phone.Window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "Form");
        var results = Named(phone, "ResultPanel");
        var bottom = results.TranslatePoint(new Point(0, results.Bounds.Height), form);
        Assert.NotNull(bottom);
        Assert.True(
            bottom.Value.Y <= form.Viewport.Height + 1,
            $"The results end at {bottom.Value.Y} in a viewport of {form.Viewport.Height}");
    }

    private static StrahlenschutzViewModel OpenStrahlenschutz(PhoneRender phone)
    {
        phone.Shell.Open(StrahlenschutzModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<StrahlenschutzViewModel>().First();
    }

    [AvaloniaFact]
    public void The_strahlenschutz_opens_on_einsatz_with_the_referenzwerte_and_the_4a_regel_and_their_source()
    {
        var phone = new PhoneRender();
        var page = OpenStrahlenschutz(phone);

        Assert.True(page.IsEinsatz);
        Assert.True(((RadioButton)Named(phone, "EinsatzMode")).IsChecked);
        Assert.False(IsShown(phone, "TkzFields"));
        Assert.False(Named(phone, "ResetButton").IsVisible);
        var texts = VisibleTexts(Named(phone, "Abschnitte"));
        foreach (var abschnitt in Strahlenschutzreferenz.Of(Modus.Einsatz))
        {
            Assert.Contains(abschnitt.Titel, texts);
            Assert.Contains(abschnitt.Quelle, texts);
        }

        Assert.Contains("Einsatz zum Schutz von Menschenleben oder der Gesundheit.", texts);

        phone.Capture("20-strahlenschutz.png");
    }

    [AvaloniaFact]
    public void The_strahlenschutz_strahlung_tab_shows_every_section_with_its_source()
    {
        var phone = new PhoneRender();
        var page = OpenStrahlenschutz(phone);

        ((RadioButton)Named(phone, "StrahlungMode")).IsChecked = true;
        PhoneRender.Settle();

        Assert.True(page.IsStrahlung);

        var texts = VisibleTexts(Named(phone, "Abschnitte"));
        foreach (var abschnitt in Strahlenschutzreferenz.Of(Modus.Strahlung))
        {
            Assert.Contains(abschnitt.Titel, texts);
            Assert.Contains(abschnitt.Quelle, texts);
            Assert.All(abschnitt.Zeilen, z => Assert.Contains(z.Text, texts));
        }

        phone.Capture("strahlenschutz-strahlung.png");
    }

    [AvaloniaFact]
    public void The_strahlenschutz_tkz_shows_the_dose_rate_beside_the_package()
    {
        var phone = new PhoneRender();
        var page = OpenStrahlenschutz(phone);
        page.IsTkz = true;

        page.Tkz.Text = "2";
        page.TkzAbstand.Text = "2";
        PhoneRender.Settle();

        Assert.Equal(["In 1 m", "20 µSv/h", "In 2 m", "5,0 µSv/h"], ResultTexts(phone.Window));
        Assert.Equal(page.Rechenweg, VisibleTexts(Named(phone, "Rechenweg")));
        Assert.Contains("In 2 m: 20 µSv/h × (1 m ÷ 2 m)² = 5,0 µSv/h.", page.Rechenweg);
        Assert.Contains("VERSANDSTÜCK-KATEGORIEN", VisibleTexts(Named(phone, "Abschnitte")));
        AssertResultsFit(phone);
    }

    [AvaloniaFact]
    public void The_strahlenschutz_tkz_shows_on_the_gefahrzettel_where_to_read_the_tkz()
    {
        var phone = new PhoneRender();
        var page = OpenStrahlenschutz(phone);
        page.IsTkz = true;
        PhoneRender.Settle();

        Assert.True(Named(phone, "TkzHilfe").IsEffectivelyVisible);
        var zettel = Named(phone, "TkzZettel");
        Assert.Equal("Gefahrzettel 7B und 7C, das Feld für die TKZ ist markiert", AutomationProperties.GetName(zettel));
        var images = zettel.GetVisualDescendants().OfType<Image>().ToList();
        Assert.Equal(2, images.Count);
        Assert.All(images, i => Assert.NotNull(i.Source));
        Assert.Equal(2, zettel.GetVisualDescendants().OfType<Rectangle>().Count(r => r.Classes.Contains("tkz-mark")));
        Assert.Contains("7A (I-WEISS) hat kein TKZ-Feld: TKZ 0. Auch das Beförderungspapier nennt die TKZ.", VisibleTexts(Named(phone, "TkzHilfe")));

        phone.Capture("strahlenschutz-tkz.png");
    }

    [AvaloniaFact]
    public void The_tkz_rechner_and_its_explanation_are_hidden_on_the_reference_tabs()
    {
        var phone = new PhoneRender();
        var page = OpenStrahlenschutz(phone);

        page.IsStrahlung = true;
        PhoneRender.Settle();

        Assert.False(IsShown(phone, "TkzHilfe"));
        Assert.False(IsShown(phone, "RechenwegPanel"));
    }

    [AvaloniaFact]
    public void A_bad_strahlenschutz_value_shows_its_error_under_the_field()
    {
        var phone = new PhoneRender();
        var page = OpenStrahlenschutz(phone);
        page.IsTkz = true;

        page.TkzAbstand.Text = "0";
        PhoneRender.Settle();

        var errors = phone.Window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("field-error") && t.IsEffectivelyVisible)
            .Select(t => t.Text);
        Assert.Equal(["Von 0,1 bis 10.000 m möglich."], errors);
    }

    [AvaloniaFact]
    public void The_strahlenschutz_tabs_stay_glove_sized_on_a_320_dp_phone()
    {
        var phone = new PhoneRender();
        phone.Window.Width = 320;
        _ = OpenStrahlenschutz(phone);
        PhoneRender.Settle();

        foreach (var name in new[] { "TkzMode", "EinsatzMode", "StrahlungMode" })
        {
            var control = Named(phone, name);
            Assert.True(control.Bounds.Height >= 48, $"{name} is {control.Bounds.Height} high");
            Assert.True(control.Bounds.Width >= 48, $"{name} is {control.Bounds.Width} wide");
        }

        var label = Named(phone, "StrahlungMode").GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "STRAHLUNG");
        Assert.True(label.Bounds.Right <= Named(phone, "StrahlungMode").Bounds.Width + 1, "STRAHLUNG is cut off");
    }

    [AvaloniaFact]
    public void The_strahlenschutz_tabs_read_einsatz_strahlung_tkz_from_the_left()
    {
        var phone = new PhoneRender();
        _ = OpenStrahlenschutz(phone);

        var links = new[] { "EinsatzMode", "StrahlungMode", "TkzMode" }
            .Select(name => Named(phone, name).TranslatePoint(default, phone.Window)?.X ?? double.NaN)
            .ToList();
        Assert.True(links[0] < links[1] && links[1] < links[2], string.Join(", ", links));
    }

    // The keys of one section share a column, so the texts beside them start in one line.
    [AvaloniaFact]
    public void The_keys_of_a_reference_section_share_one_column()
    {
        var phone = new PhoneRender();
        _ = OpenStrahlenschutz(phone);

        var texts = Named(phone, "Abschnitte").GetVisualDescendants().OfType<TextBlock>()
            .Where(t => Strahlenschutzreferenz.Referenzwerte.Zeilen.Any(z => z.Text == t.Text))
            .Select(t => t.TranslatePoint(default, phone.Window)?.X ?? double.NaN)
            .ToList();
        Assert.Equal(Strahlenschutzreferenz.Referenzwerte.Zeilen.Count, texts.Count);
        Assert.All(texts, x => Assert.Equal(texts[0], x, precision: 0));
    }

    private static SandsackViewModel OpenSandsack(PhoneRender phone)
    {
        phone.Shell.Open(SandsackModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<SandsackViewModel>().First();
    }

    private static SandsackViewModel FilledSandsack(PhoneRender phone)
    {
        var page = OpenSandsack(phone);
        page.Laenge.Text = "100";
        page.Hoehe.Text = "1";
        page.Helfer.Text = "10";
        PhoneRender.Settle();
        return page;
    }

    [AvaloniaFact]
    public void The_sandsack_shows_sacks_sand_and_time_for_a_dam()
    {
        var phone = new PhoneRender();
        FilledSandsack(phone);

        Assert.Equal(
            ["Sandsäcke", "16.000", "Sand", "300,0 m³", "Sand, nass", "600,0 t", "Arbeitszeit", "80 h"],
            ResultTexts(phone.Window));

        phone.Capture("21-sandsack.png");
    }

    [AvaloniaFact]
    public void A_bad_sandsack_height_shows_its_error_under_the_field()
    {
        var phone = new PhoneRender();
        var page = OpenSandsack(phone);

        page.Hoehe.Text = "3";
        PhoneRender.Settle();

        var errors = phone.Window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("field-error") && t.IsEffectivelyVisible)
            .Select(t => t.Text);
        Assert.Equal(["Von 0,1 bis 2,0 m möglich."], errors);
    }

    [AvaloniaFact]
    public void The_sandsack_fields_and_reset_stay_glove_sized_on_a_320_dp_phone()
    {
        var phone = new PhoneRender();
        phone.Window.Width = 320;
        OpenSandsack(phone);

        var controls = phone.Window.GetVisualDescendants().OfType<TextBox>().Cast<Control>()
            .Append(Named(phone, "ResetButton"))
            .ToList();
        Assert.Equal(4, controls.Count);
        foreach (var control in controls)
        {
            Assert.True(control.Bounds.Height >= 48, $"{control.GetType().Name} is {control.Bounds.Height} high");
        }
    }

    // 780 dp is about what a 915 dp phone leaves between its status and navigation bars.
    // The explanation below may scroll; the fields and every result may not.
    [AvaloniaFact]
    public void A_whole_sandsack_result_fits_without_scrolling()
    {
        var phone = new PhoneRender();
        phone.Window.Height = 780;
        FilledSandsack(phone);

        AssertResultsFit(phone);
    }

    [AvaloniaFact]
    public void The_sandsack_explains_its_calculation_below_the_result()
    {
        var phone = new PhoneRender();
        var page = FilledSandsack(phone);

        var lines = Named(phone, "Rechenweg").GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible)
            .Select(t => t.Text ?? string.Empty)
            .ToList();
        Assert.Equal(page.Rechenweg, lines);
        Assert.Contains(lines, l => l.StartsWith("Sand, trocken: 300,0 m³ × 1,2 bis 1,6 t/m³ = 360,0 bis 480,0 t.", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void The_deichverteidigung_tab_opens_as_an_index_of_folded_sections()
    {
        var phone = new PhoneRender();
        OpenSandsack(phone).IsDeichverteidigung = true;
        PhoneRender.Settle();

        var headers = DeichHeaders(phone);
        string[] titel =
        [
            Deichverteidigung.SandsackTitel, Deichverteidigung.DammTitel, Deichverteidigung.QuellkadeTitel,
            Deichverteidigung.DeichfussTitel, Deichverteidigung.AmDeichTitel, Deichverteidigung.MaterialTitel,
        ];
        Assert.Equal(titel, headers.Select(h => AutomationProperties.GetName(h)));
        Assert.All(headers, h => Assert.True(h.Bounds.Height >= 48, $"{AutomationProperties.GetName(h)} is {h.Bounds.Height} high"));
        Assert.All(headers, h => Assert.False(h.IsChecked));
        var texts = VisibleTexts(phone.Window);
        Assert.Contains(Deichverteidigung.Quelle, texts);
        Assert.Contains(Deichverteidigung.SourceNote, texts);
        Assert.False(Named(phone, "ResetButton").IsEffectivelyVisible);

        phone.Capture("40-sandsack-deichverteidigung.png");
    }

    [AvaloniaFact]
    public void Every_deichverteidigung_section_unfolds_with_its_drawings_and_tables()
    {
        var phone = new PhoneRender();
        OpenSandsack(phone).IsDeichverteidigung = true;
        PhoneRender.Settle();

        foreach (var header in DeichHeaders(phone))
        {
            header.IsChecked = true;
        }

        PhoneRender.Settle();

        var drawings = Drawings(phone);
        Assert.Equal(14, drawings.Count);
        Assert.All(drawings, d => Assert.True(d.Bounds.Width > 200 && d.Bounds.Height > 50, $"{AutomationProperties.GetName(d)} is {d.Bounds}"));
        var texts = VisibleTexts(phone.Window);
        Assert.All(Sandsackvorgaben.Dammtabelle, z => Assert.Contains(z.Quer, texts));
        Assert.All(Deichverteidigung.Begriffe, b => Assert.Contains(b, texts));
        Assert.All(Deichverteidigung.Materialien, m => Assert.Contains(m.Text, texts));
        Assert.Contains(Deichverteidigung.Quellkade5, texts);
        Assert.Contains(Deichverteidigung.Durchlaessig, texts);
    }

    // A label in a drawing cannot follow the text size, so at least it is never below the smallest
    // step of the type ramp on a 412 dp phone (AGENTS.md, "Font size"). The terms at the Deich are
    // drawn wider than the page for that, and scroll sideways.
    [AvaloniaFact]
    public void Every_label_in_a_deichverteidigung_drawing_reads_at_11_dp_or_more()
    {
        var phone = new PhoneRender();
        OpenSandsack(phone).IsDeichverteidigung = true;
        PhoneRender.Settle();
        foreach (var header in DeichHeaders(phone))
        {
            header.IsChecked = true;
        }

        PhoneRender.Settle();

        foreach (var drawing in Drawings(phone))
        {
            var canvas = drawing.GetVisualDescendants().OfType<Canvas>().Single();
            var scale = drawing.Bounds.Width / canvas.Bounds.Width;
            foreach (var label in canvas.Children.OfType<TextBlock>())
            {
                Assert.True(label.FontSize * scale >= 11 - 0.05, $"\"{label.Text}\" in {AutomationProperties.GetName(drawing)} reads at {label.FontSize * scale:0.0} dp");
            }
        }
    }

    [AvaloniaFact]
    public void The_quellkade_shows_how_to_build_it_step_by_step()
    {
        var phone = new PhoneRender();
        var page = OpenSandsack(phone);
        page.IsDeichverteidigung = true;
        page.QuellkadeOffen = true;
        PhoneRender.Settle();

        string[] schritte =
        [
            Deichverteidigung.Quellkade1, Deichverteidigung.Quellkade2, Deichverteidigung.Quellkade3,
            Deichverteidigung.Quellkade4, Deichverteidigung.Quellkade5,
        ];
        var texts = VisibleTexts(Named(phone, "Quellkade"));
        Assert.Equal(schritte, texts.Where(schritte.Contains));
        Assert.Contains(Deichverteidigung.QuellkadeBedarf.Value, texts);

        phone.Capture("41-sandsack-quellkade.png");
    }

    private static List<ToggleButton> DeichHeaders(PhoneRender phone) =>
        Named(phone, "Deich").GetVisualDescendants().OfType<ToggleButton>().Where(b => b.Classes.Contains("group-header")).ToList();

    private static List<ContentControl> Drawings(PhoneRender phone) =>
        Named(phone, "Deich").GetVisualDescendants().OfType<ContentControl>()
            .Where(c => c is not ScrollViewer && c.GetVisualDescendants().OfType<Canvas>().Any())
            .ToList();

    // Einstellungen at one of its tabs (#247): what is on the others is not laid out.
    private static void OpenSettings(PhoneRender phone, SettingsPage page)
    {
        phone.Shell.Home.OpenSettingsCommand.Execute(null);
        Assert.IsType<SettingsViewModel>(phone.Shell.Current).Page = page;
        PhoneRender.Settle();
    }

    private static Control Named(PhoneRender phone, string name) =>
        phone.Window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);

    // Also for what a hidden ScrollViewer holds: that is not in the visual tree before it is shown.
    private static bool IsShown(PhoneRender phone, string name) =>
        phone.Window.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);

    private static List<string> VisibleTexts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible)
            .Select(t => t.Text ?? string.Empty)
            .ToList();

    private static List<string?> DrawingNames(Control root) =>
        root.GetVisualDescendants().OfType<UserControl>()
            .Where(c => c.GetType().Name.EndsWith("Drawing", StringComparison.Ordinal))
            .Select(AutomationProperties.GetName)
            .ToList();

    [AvaloniaFact]
    public void The_rth_landeplatz_shows_only_the_values_of_its_mode()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(RthLandeplatzModule.HelperId);
        PhoneRender.Settle();

        Assert.Equal("TAG", ((TextBlock)Named(phone, "ModeHeading")).Text);
        Assert.Equal(Landeplatzvorgaben.DayDefinition, ((TextBlock)Named(phone, "ModeDefinition")).Text);
        Assert.Contains(Landeplatzvorgaben.PilotDecides, VisibleTexts(phone.Window));
        Assert.DoesNotContain(Landeplatzvorgaben.AbortRule, VisibleTexts(phone.Window));
        Assert.Contains("Fläche: 30 m x 30 m oder größer", VisibleTexts(phone.Window));
        Assert.DoesNotContain(VisibleTexts(phone.Window), t => t.Contains("35 m x 70 m", StringComparison.Ordinal));

        phone.Capture("06-rth-landeplatz-tag.png");

        ((RadioButton)Named(phone, "NachtMode")).IsChecked = true;
        PhoneRender.Settle();

        Assert.Equal("NACHT", ((TextBlock)Named(phone, "ModeHeading")).Text);
        Assert.Equal(Landeplatzvorgaben.NightDefinition, ((TextBlock)Named(phone, "ModeDefinition")).Text);
        Assert.Contains(Landeplatzvorgaben.PilotDecides, VisibleTexts(phone.Window));
        Assert.Contains(Landeplatzvorgaben.AbortRule, VisibleTexts(phone.Window));
        Assert.Contains("Fläche: 35 m x 70 m oder größer", VisibleTexts(phone.Window));
        Assert.DoesNotContain(VisibleTexts(phone.Window), t => t.Contains("30 m x 30 m", StringComparison.Ordinal));

        phone.Capture("07-rth-landeplatz-nacht.png");
    }

    [AvaloniaFact]
    public void The_mode_its_timeframe_the_pilot_line_and_the_abort_rule_stay_outside_the_scrolling_steps()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(RthLandeplatzModule.HelperId);
        PhoneRender.Settle();

        var scroller = Named(phone, "Sections").GetVisualAncestors().OfType<ScrollViewer>().First();

        Assert.False(scroller.IsVisualAncestorOf(Named(phone, "ModeHeading")));
        Assert.False(scroller.IsVisualAncestorOf(Named(phone, "ModeDefinition")));
        Assert.False(scroller.IsVisualAncestorOf(Named(phone, "PilotDecides")));
        Assert.False(scroller.IsVisualAncestorOf(Named(phone, "AbortRule")));
    }

    [AvaloniaFact]
    public void Every_rth_landeplatz_drawing_tells_a_screen_reader_what_it_shows()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(RthLandeplatzModule.HelperId);
        PhoneRender.Settle();

        var tag = DrawingNames(phone.Window);
        ((RadioButton)Named(phone, "NachtMode")).IsChecked = true;
        PhoneRender.Settle();
        var nacht = DrawingNames(phone.Window);

        Assert.Equal(
            Landeplatzvorgaben.Tag.SelectMany(s => s.Drawings).Select(d => d.Description),
            tag);
        Assert.Equal(
            Landeplatzvorgaben.Nacht.SelectMany(s => s.Drawings).Select(d => d.Description),
            nacht);
    }

    [AvaloniaFact]
    public void The_rth_landeplatz_names_its_sources()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(RthLandeplatzModule.HelperId);
        PhoneRender.Settle();

        var texts = Texts(Named(phone, "SourceList"));

        Assert.All(Landeplatzvorgaben.Sources, source => Assert.Contains(source, texts));
        Assert.Contains(Landeplatzvorgaben.SourceNote, texts);
    }

    [AvaloniaFact]
    public void The_zmz_opens_a_taschenkarte_and_shows_the_flugunfall_and_the_signals()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(ZmzModule.HelperId);
        PhoneRender.Settle();

        var liste = VisibleTexts(phone.Window);
        Assert.Contains(Zmzinhalte.FeldjaegerNummer, liste);
        Assert.All(Zmzinhalte.Lagen, k => Assert.Contains(k.Title, liste));

        var kolonne = phone.Window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.DataContext is Lagekarte { Lage: ZmzLage.Kolonne });
        kolonne.Command?.Execute(kolonne.CommandParameter);
        PhoneRender.Settle();

        var karte = VisibleTexts(phone.Window);
        Assert.Contains("Militärische Kolonne", karte);
        Assert.Contains("Kolonnenführer finden und in die Einsatzleitung holen", karte);
        Assert.DoesNotContain("Kaserne", karte);
        phone.Capture("34-zmz-kolonne.png");

        ((RadioButton)Named(phone, "FlugunfallTab")).IsChecked = true;
        PhoneRender.Settle();

        var flug = VisibleTexts(phone.Window);
        Assert.Contains(Zmzinhalte.UnfalldienstNummer, flug);
        Assert.Contains("Absichern: mindestens 300 m Abstand", flug);
        Assert.DoesNotContain("Kolonnenführer finden und in die Einsatzleitung holen", flug);
        phone.Capture("35-zmz-flugunfall.png");

        ((RadioButton)Named(phone, "SignaleTab")).IsChecked = true;
        PhoneRender.Settle();

        var signale = VisibleTexts(phone.Window);
        Assert.All(Zmzinhalte.Signale, s => Assert.Contains(s.Muster, signale));
        var balken = phone.Window.GetVisualDescendants().OfType<Rectangle>()
            .Where(r => r.Classes.Contains("ton") && r.IsEffectivelyVisible).ToList();
        Assert.Equal(6, balken.Count);
        Assert.Equal(4, balken.Count(r => Math.Abs(r.Bounds.Width - 24) <= 0.5));
        Assert.Equal(2, balken.Count(r => Math.Abs(r.Bounds.Width - 72) <= 0.5));
        phone.Capture("36-zmz-signale.png");
    }

    // At 200 % on a 320 dp phone a number is wider than its card: it takes a second line rather
    // than losing its last digits.
    [AvaloniaFact]
    public void The_zmz_numbers_wrap_rather_than_clip_at_the_largest_text_on_a_320_dp_phone()
    {
        var phone = new PhoneRender();
        phone.Shell.TextSize.Selected = TextSize.Gross;
        phone.Shell.TextSize.SystemScale = 2.0;
        phone.Window.Width = 320;
        phone.Shell.Open(ZmzModule.HelperId);
        PhoneRender.Settle();
        ((RadioButton)Named(phone, "FlugunfallTab")).IsChecked = true;
        PhoneRender.Settle();

        foreach (var name in new[] { "FeldjaegerNummer", "UnfalldienstNummer" })
        {
            var number = (TextBlock)Named(phone, name);
            Assert.True(
                number.TextLayout.WidthIncludingTrailingWhitespace <= number.Bounds.Width + 0.5,
                $"{name} needs {number.TextLayout.WidthIncludingTrailingWhitespace} but has {number.Bounds.Width}.");
        }

        // ANRUFEN stays inside its card too, under the number.
        foreach (var (button, card) in new[] { ("FeldjaegerAnrufen", "FeldjaegerCard"), ("UnfalldienstAnrufen", "UnfalldienstCard") })
        {
            var b = Named(phone, button);
            var c = Named(phone, card);
            var left = b.TranslatePoint(default, c) ?? throw new InvalidOperationException($"{button} is not in {card}.");
            Assert.True(left.X >= -0.5 && left.X + b.Bounds.Width <= c.Bounds.Width + 0.5, $"{button} runs out of {card}.");
            Assert.All(
                b.GetVisualDescendants().OfType<TextBlock>(),
                t => Assert.True(t.TextLayout.WidthIncludingTrailingWhitespace <= t.Bounds.Width + 0.5, $"{button}: {t.Text} is cut off."));
        }

        phone.Capture("zmz-nummern-320-200.png");
    }

    // Both numbers have a visible ANRUFEN button, glove-sized, named with its number for a screen
    // reader, that opens the dialer with that number (#199).
    [AvaloniaFact]
    public void Anrufen_opens_the_dialer_with_the_number_above_it()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(ZmzModule.HelperId);
        PhoneRender.Settle();
        ((RadioButton)Named(phone, "FlugunfallTab")).IsChecked = true;
        PhoneRender.Settle();

        foreach (var (name, number, tel) in new[]
        {
            ("FeldjaegerAnrufen", Zmzinhalte.FeldjaegerNummer, "tel:08001909999"),
            ("UnfalldienstAnrufen", Zmzinhalte.UnfalldienstNummer, "tel:022039086666"),
        })
        {
            var button = (Button)Named(phone, name);
            Assert.True(button.IsEffectivelyVisible, $"{name} is hidden.");
            Assert.True(button.Bounds.Height >= 48 - 0.5, $"{name} is {button.Bounds.Height} high.");
            Assert.Contains(number, AutomationProperties.GetName(button), StringComparison.Ordinal);
            Assert.Equal("ANRUFEN", button.GetVisualDescendants().OfType<TextBlock>().Single().Text);

            button.Command?.Execute(button.CommandParameter);
            Assert.Equal(tel, phone.Dialer.Dialled[^1].OriginalString);
        }

        Assert.False(Named(phone, "AnrufStatus").IsEffectivelyVisible);
        phone.Capture("zmz-anrufen.png");
    }

    [AvaloniaFact]
    public void Without_a_dialer_the_page_says_to_dial_by_hand_under_the_feldjaeger_number()
    {
        var phone = new PhoneRender();
        phone.Dialer.Result = false;
        phone.Shell.Open(ZmzModule.HelperId);
        PhoneRender.Settle();

        var button = (Button)Named(phone, "FeldjaegerAnrufen");
        button.Command?.Execute(button.CommandParameter);
        PhoneRender.Settle();

        var status = (TextBlock)Named(phone, "AnrufStatus");
        Assert.True(status.IsEffectivelyVisible);
        Assert.Equal(Zmzinhalte.KeinTelefon, status.Text);
        Assert.Contains(Zmzinhalte.KeinTelefon, phone.ScreenReader.Said);
        phone.Capture("zmz-kein-telefon.png");
    }

    [AvaloniaFact]
    public void Every_zmz_page_names_its_sources()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(ZmzModule.HelperId);
        PhoneRender.Settle();

        foreach (var (tab, shot) in new[]
        {
            ("LagenTab", "zmz-lagen.png"),
            ("FlugunfallTab", "zmz-flugunfall.png"),
            ("RegelnTab", "zmz-regeln.png"),
            ("SignaleTab", "zmz-signale.png"),
            ("BegriffeTab", "zmz-begriffe.png"),
        })
        {
            ((RadioButton)Named(phone, tab)).IsChecked = true;
            PhoneRender.Settle();

            var texts = VisibleTexts(phone.Window);
            Assert.All(Zmzinhalte.Sources, source => Assert.Contains(source, texts));
            Assert.Contains(Zmzinhalte.FeldjaegerNummer, texts);
            phone.Capture(shot);
        }
    }

    private static ErstmassnahmenViewModel OpenErstmassnahmen(PhoneRender phone)
    {
        phone.Shell.Open(ErstmassnahmenModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<ErstmassnahmenViewModel>().First();
    }

    // The three tabs a crew sees, with the README's screenshots: GAMS with the Aufstellung, the
    // Bereiche, and the questions of the Erkundung (#117).
    [AvaloniaFact]
    public void The_erstmassnahmen_show_gams_the_bereiche_and_the_erkundung()
    {
        var phone = new PhoneRender();
        OpenErstmassnahmen(phone);

        var tabs = new[]
        {
            ("GamsTab", Erstmassnahmeninhalte.Gams, "42-erstmassnahmen-gams.png"),
            ("AbsperrenTab", Erstmassnahmeninhalte.Absperren, "43-erstmassnahmen-absperren.png"),
            ("ErkundenTab", Erstmassnahmeninhalte.Erkunden, "44-erstmassnahmen-erkunden.png"),
        };
        foreach (var (tab, abschnitte, shot) in tabs)
        {
            ((RadioButton)Named(phone, tab)).IsChecked = true;
            PhoneRender.Settle();

            var texts = VisibleTexts(phone.Window);
            Assert.All(abschnitte, a =>
            {
                Assert.Contains(a.Titel, texts);
                Assert.Contains(a.Quelle, texts);
                Assert.All(a.Zeilen, z => Assert.Contains(z.Text, texts));
            });
            Assert.All(Erstmassnahmeninhalte.Quellen, q => Assert.Contains(q, texts));
            Assert.Contains(Erstmassnahmeninhalte.SourceNote, texts);
            phone.Capture(shot);
        }
    }

    [AvaloniaFact]
    public void The_erstmassnahmen_show_only_the_chosen_tab_and_start_it_at_the_top()
    {
        var phone = new PhoneRender();
        var vm = OpenErstmassnahmen(phone);
        var scroller = (ScrollViewer)Named(phone, "Scroller");
        scroller.Offset = new Vector(0, 400);
        PhoneRender.Settle();

        ((RadioButton)Named(phone, "ErkundenTab")).IsChecked = true;
        PhoneRender.Settle();

        Assert.Equal(ErstmassnahmenSeite.Erkunden, vm.Seite);
        Assert.True(Math.Abs(scroller.Offset.Y) <= 0.5, $"The tab starts {scroller.Offset.Y} px down.");
        var texts = VisibleTexts(phone.Window);
        Assert.DoesNotContain(Erstmassnahmeninhalte.Gams[0].Titel, texts);
        Assert.DoesNotContain(Erstmassnahmeninhalte.Absperren[0].Titel, texts);
    }

    // The key is set in another font than the rule beside it, with its baseline further down. The
    // template is shared by every reference page, bullets included (#281).
    [AvaloniaTheory]
    [InlineData(ErstmassnahmenModule.HelperId, 1.0)]
    [InlineData(ErstmassnahmenModule.HelperId, 2.0)]
    [InlineData(ElektroModule.HelperId, 1.0)]
    [InlineData(MotorsaegeModule.HelperId, 1.0)]
    public void The_key_of_a_reference_line_stands_on_the_baseline_of_its_text(string helperId, double fontScale)
    {
        var phone = new PhoneRender();
        phone.Shell.TextSize.SystemScale = fontScale;
        phone.Shell.Open(helperId);
        PhoneRender.Settle();

        var keys = phone.Window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("key")).ToList();

        Assert.NotEmpty(keys);
        Assert.All(keys, key =>
        {
            var row = Assert.IsType<BaselineGrid>(key.GetVisualParent());
            var text = row.Children.OfType<TextBlock>().Single(t => t != key);
            var off = key.Bounds.Y + key.TextLayout.Baseline - (text.Bounds.Y + text.TextLayout.Baseline);
            Assert.True(Math.Abs(off) <= 0.6, $"{key.Text} stands {off} px below \"{text.Text}\".");
        });
    }

    private static MotorsaegeViewModel OpenMotorsaege(PhoneRender phone)
    {
        phone.Shell.Open(MotorsaegeModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<MotorsaegeViewModel>().First();
    }

    // The six tabs, one per Modul plus Sicherheit and Einsatz, with the README's screenshots, and
    // every drawing on its tab, found by its key and drawn (#122).
    [AvaloniaFact]
    public void The_motorsaege_shows_every_tab_with_its_drawings()
    {
        var phone = new PhoneRender();
        OpenMotorsaege(phone);

        var tabs = new[]
        {
            ("ModulATab", Motorsaegeinhalte.ModulA, "52-motorsaege-modul-a.png"),
            ("ModulBTab", Motorsaegeinhalte.ModulB, "53-motorsaege-modul-b.png"),
            ("ModulCTab", Motorsaegeinhalte.ModulC, "54-motorsaege-modul-c.png"),
            ("ModulDTab", Motorsaegeinhalte.ModulD, "55-motorsaege-modul-d.png"),
            ("SicherheitTab", Motorsaegeinhalte.Sicherheit, "56-motorsaege-sicherheit.png"),
            ("EinsatzTab", Motorsaegeinhalte.Einsatz, "57-motorsaege-einsatz.png"),
        };
        foreach (var (tab, abschnitte, shot) in tabs)
        {
            ((RadioButton)Named(phone, tab)).IsChecked = true;
            PhoneRender.Settle();

            var texts = VisibleTexts(phone.Window);
            Assert.All(abschnitte, a =>
            {
                Assert.Contains(a.Titel, texts);
                Assert.Contains(a.Quelle, texts);
                Assert.All(a.Zeilen, z => Assert.Contains(z.Text, texts));
                Assert.All(a.Hinweise, h => Assert.Contains(h, texts));
            });
            Assert.All(Motorsaegeinhalte.Quellen, q => Assert.Contains(q, texts));
            Assert.Contains(Motorsaegeinhalte.SourceNote, texts);

            var drawn = phone.Window.GetVisualDescendants().OfType<ZeichnungControl>()
                .Where(z => z.IsEffectivelyVisible).ToList();
            Assert.Equal(
                abschnitte.Select(a => a.Zeichnung?.Key).OfType<string>(),
                drawn.Select(z => z.Key).OfType<string>());
            Assert.All(drawn, z =>
            {
                Assert.NotNull(z.Template);
                Assert.Contains(z.GetVisualDescendants(), v => v is Canvas);
                var zeichnung = z.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("zeichnung"));
                Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(zeichnung)));
            });
            phone.Capture(shot);
        }
    }

    // Two drawings shown whole, for the README: the Musterstock and the Rigging.
    [AvaloniaTheory]
    [InlineData("ModulBTab", "Musterstock", "58-motorsaege-musterstock.png")]
    [InlineData("ModulDTab", "Rigging", "59-motorsaege-rigging.png")]
    public void The_motorsaege_draws_its_pictures_to_scale(string tab, string key, string shot)
    {
        var phone = new PhoneRender();
        OpenMotorsaege(phone);
        ((RadioButton)Named(phone, tab)).IsChecked = true;
        PhoneRender.Settle();

        var zeichnung = phone.Window.GetVisualDescendants().OfType<ZeichnungControl>().Single(z => z.Key == key);
        var scroller = (ScrollViewer)Named(phone, "Scroller");
        zeichnung.BringIntoView();
        PhoneRender.Settle();

        Assert.True(zeichnung.Bounds.Width >= 300, $"{key} is {zeichnung.Bounds.Width} dp wide.");
        Assert.True(scroller.Offset.Y > 0);
        phone.Capture(shot);
    }

    [AvaloniaFact]
    public void The_motorsaege_shows_only_the_chosen_tab_and_starts_it_at_the_top()
    {
        var phone = new PhoneRender();
        var vm = OpenMotorsaege(phone);
        var scroller = (ScrollViewer)Named(phone, "Scroller");
        scroller.Offset = new Vector(0, 400);
        PhoneRender.Settle();

        ((RadioButton)Named(phone, "ModulDTab")).IsChecked = true;
        PhoneRender.Settle();

        Assert.Equal(MotorsaegeSeite.ModulD, vm.Seite);
        Assert.True(Math.Abs(scroller.Offset.Y) <= 0.5, $"The tab starts {scroller.Offset.Y} px down.");
        var texts = VisibleTexts(phone.Window);
        Assert.DoesNotContain(Motorsaegeinhalte.ModulA[1].Titel, texts);
        Assert.DoesNotContain(Motorsaegeinhalte.ModulC[1].Titel, texts);
    }

    private static ElektroViewModel OpenElektro(PhoneRender phone)
    {
        phone.Shell.Open(ElektroModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<ElektroViewModel>().First();
    }

    // The seven tabs with the README's screenshots, and every drawing on its tab, found by its key
    // and drawn (#245).
    [AvaloniaFact]
    public void The_elektro_shows_every_tab_with_its_drawings()
    {
        var phone = new PhoneRender();
        OpenElektro(phone);

        var tabs = new[]
        {
            ("RegelnTab", Elektroinhalte.Regeln, "60-elektro-regeln.png"),
            ("AbstandTab", Elektroinhalte.Abstand, "61-elektro-abstand.png"),
            ("LoeschenTab", Elektroinhalte.Loeschen, "62-elektro-loeschen.png"),
            ("FreileitungTab", Elektroinhalte.Freileitung, "63-elektro-freileitung.png"),
            ("PvSpeicherTab", Elektroinhalte.PvSpeicher, "64-elektro-pv-speicher.png"),
            ("EFahrzeugTab", Elektroinhalte.EFahrzeug, "65-elektro-e-fahrzeug.png"),
            ("EinsatzTab", Elektroinhalte.Einsatz, "66-elektro-einsatz.png"),
        };
        foreach (var (tab, abschnitte, shot) in tabs)
        {
            ((RadioButton)Named(phone, tab)).IsChecked = true;
            PhoneRender.Settle();

            var texts = VisibleTexts(phone.Window);
            Assert.All(abschnitte, a =>
            {
                Assert.Contains(a.Titel, texts);
                Assert.Contains(a.Quelle, texts);
                Assert.All(a.Zeilen, z => Assert.Contains(z.Text, texts));
                Assert.All(a.Hinweise, h => Assert.Contains(h, texts));
            });
            Assert.All(Elektroinhalte.Quellen, q => Assert.Contains(q, texts));
            Assert.Contains(Elektroinhalte.SourceNote, texts);

            var drawn = phone.Window.GetVisualDescendants().OfType<ZeichnungControl>()
                .Where(z => z.IsEffectivelyVisible).ToList();
            Assert.Equal(
                abschnitte.Select(a => a.Zeichnung?.Key).OfType<string>(),
                drawn.Select(z => z.Key).OfType<string>());
            Assert.All(drawn, z =>
            {
                Assert.NotNull(z.Template);
                Assert.Contains(z.GetVisualDescendants(), v => v is Canvas);
                var zeichnung = z.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("zeichnung"));
                Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(zeichnung)));
            });
            phone.Capture(shot);
        }
    }

    // Two drawings shown whole, for the README: the Isolatorlängen and the PV-Anlage.
    [AvaloniaTheory]
    [InlineData("FreileitungTab", "Freileitungen", "67-elektro-isolatoren.png")]
    [InlineData("PvSpeicherTab", "PvAnlage", "68-elektro-pv-anlage.png")]
    public void The_elektro_draws_its_pictures_whole(string tab, string key, string shot)
    {
        var phone = new PhoneRender();
        OpenElektro(phone);
        ((RadioButton)Named(phone, tab)).IsChecked = true;
        PhoneRender.Settle();

        var zeichnung = phone.Window.GetVisualDescendants().OfType<ZeichnungControl>().Single(z => z.Key == key);
        zeichnung.BringIntoView();
        PhoneRender.Settle();

        Assert.True(zeichnung.Bounds.Width >= 300, $"{key} is {zeichnung.Bounds.Width} dp wide.");
        phone.Capture(shot);
    }

    [AvaloniaFact]
    public void The_elektro_shows_only_the_chosen_tab_and_starts_it_at_the_top()
    {
        var phone = new PhoneRender();
        var vm = OpenElektro(phone);
        var scroller = (ScrollViewer)Named(phone, "Scroller");
        scroller.Offset = new Vector(0, 400);
        PhoneRender.Settle();

        ((RadioButton)Named(phone, "EFahrzeugTab")).IsChecked = true;
        PhoneRender.Settle();

        Assert.Equal(ElektroSeite.EFahrzeug, vm.Seite);
        Assert.True(Math.Abs(scroller.Offset.Y) <= 0.5, $"The tab starts {scroller.Offset.Y} px down.");
        var texts = VisibleTexts(phone.Window);
        Assert.DoesNotContain(Elektroinhalte.Regeln[0].Titel, texts);
        Assert.DoesNotContain(Elektroinhalte.PvSpeicher[0].Titel, texts);
    }

    private static SeilwindeViewModel OpenSeilwinde(PhoneRender phone)
    {
        phone.Shell.Open(SeilwindeModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<SeilwindeViewModel>().First();
    }

    // The worked example of #17: a PKW in Schlamm bis über Achse, 6° bergauf, with a MZ 16.
    private static SeilwindeViewModel FilledSeilwinde(PhoneRender phone)
    {
        var page = OpenSeilwinde(phone);
        page.Gewicht.Text = "1,5";
        page.Untergruende.Single(u => Equals(u.Wert, Untergrund.SchlammAchse)).IsSelected = true;
        page.Neigung.Text = "6";
        page.Nennzugkraft.Text = "16";
        PhoneRender.Settle();
        return page;
    }

    // Scrolls ZUGKRAFT so that the named control stands at the top of the page.
    private static void ScrollSeilwindeTo(PhoneRender phone, string name)
    {
        var form = (ScrollViewer)Named(phone, "Form");
        var top = Named(phone, name).TranslatePoint(default, form)?.Y ?? 0;
        form.Offset = new Vector(0, form.Offset.Y + top);
        PhoneRender.Settle();
    }

    [AvaloniaFact]
    public void The_seilwinde_shows_one_lose_rolle_in_yellow_for_the_worked_example()
    {
        var phone = new PhoneRender();
        FilledSeilwinde(phone);

        string[] expected =
        [
            "Seilkraft am Gerät", "von 16 kN Nennzugkraft", "9,3 kN", "Anschlagmittel an der Last", "16,6 kN",
            "Anschlagmittel am Festpunkt", "Seilende", "9,3 kN", "Anschlagmittel am Gerät", "9,3 kN",
            "Aufrichten aus der Seitenlage", "halbe Gewichtskraft, Faustwert", "7,5 kN",
        ];
        Assert.Equal(expected, ResultTexts(phone.Window).Where(t => !string.IsNullOrEmpty(t)));
        var zugkraft = (TextBlock)Named(phone, "Zugkraft");
        Assert.Equal("16,6 kN", zugkraft.Text);
        Assert.Contains("gelb", zugkraft.Classes);
        Assert.DoesNotContain("rot", zugkraft.Classes);
        Assert.Contains("1 LOSE ROLLE", VisibleTexts(Named(phone, "Marke")));

        phone.Capture("45-seilwinde-zugkraft.png");
    }

    [AvaloniaFact]
    public void The_seilwinde_draws_the_setup_and_explains_its_calculation()
    {
        var phone = new PhoneRender();
        var page = FilledSeilwinde(phone);

        var lines = Named(phone, "Rechenweg").GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible)
            .Select(t => t.Text ?? string.Empty)
            .ToList();
        Assert.Equal(page.Rechenweg, lines);
        var drawing = VisibleTexts(Named(phone, "SoUmgelenkt"));
        Assert.Equal(2, drawing.Count(t => t == "9,3 kN"));
        Assert.Contains("16,6 kN", drawing);
        Assert.Contains("Liegen Gerät und Seilende am selben Festpunkt, trägt er 18,6 kN.", drawing);

        ScrollSeilwindeTo(phone, "HinweisOben");
        phone.Capture("46-seilwinde-umgelenkt.png");
    }

    [AvaloniaFact]
    public void The_seilwinde_turns_red_when_one_rolle_is_not_enough_and_hints_at_two()
    {
        var phone = new PhoneRender();
        var page = FilledSeilwinde(phone);
        page.Gewicht.Text = "1,7";
        page.Untergruende.Single(u => Equals(u.Wert, Untergrund.SchlammRaeder)).IsSelected = true;
        PhoneRender.Settle();

        var zugkraft = (TextBlock)Named(phone, "Zugkraft");
        Assert.Equal("35,8 kN", zugkraft.Text);
        Assert.Contains("rot", zugkraft.Classes);
        Assert.True(Named(phone, "ZweiRollen").IsEffectivelyVisible);
        Assert.False(Named(phone, "Rat").IsEffectivelyVisible);
        Assert.Contains("REICHT NICHT", VisibleTexts(Named(phone, "Marke")));

        ScrollSeilwindeTo(phone, "HinweisOben");
        phone.Capture("47-seilwinde-zwei-rollen.png");

        page.Untergruende.Single(u => Equals(u.Wert, Untergrund.SchlammAufbau)).IsSelected = true;
        page.Gewicht.Text = "1,5";
        page.Neigung.Text = "10";
        PhoneRender.Settle();
        Assert.Equal("47,7 kN", zugkraft.Text);
        Assert.False(Named(phone, "ZweiRollen").IsEffectivelyVisible);
        Assert.True(Named(phone, "Rat").IsEffectivelyVisible);
        Assert.False(Named(phone, "SoUmgelenkt").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void The_seilwinde_says_nur_ein_hinweis_on_both_tabs()
    {
        var phone = new PhoneRender();
        var page = OpenSeilwinde(phone);

        Assert.Equal(2, VisibleTexts(phone.Window).Count(t => t == SeilwindeViewModel.NurEinHinweis));

        page.IsUmlenkungen = true;
        PhoneRender.Settle();
        var texts = VisibleTexts(phone.Window);
        Assert.Single(texts, t => t == SeilwindeViewModel.NurEinHinweis);
        Assert.All(SeilwindeViewModel.AnschlagRegeln, r => Assert.Contains(r, texts));
        Assert.False(Named(phone, "ResetButton").IsEffectivelyVisible);

        phone.Capture("48-seilwinde-umlenkungen.png");
    }

    [AvaloniaFact]
    public void The_seilwinde_names_a_rundschlinge_for_each_anschlagmittel_and_lists_the_festpunkte()
    {
        var phone = new PhoneRender();
        var page = FilledSeilwinde(phone);

        var schlingen = VisibleTexts(Named(phone, "RundschlingenPanel"));
        Assert.Contains("16,6 kN = 1,7 t", schlingen);
        Assert.Equal(2, schlingen.Count(t => t == "9,3 kN = 1,0 t"));
        Assert.Contains("GRÜN", schlingen);
        Assert.Contains("GELB", schlingen);
        Assert.Contains(SeilwindeViewModel.Kanten, schlingen);
        Assert.Contains(SeilwindeViewModel.UFoermigHinweis, schlingen);

        ScrollSeilwindeTo(phone, "RundschlingenPanel");
        phone.Capture("seilwinde-rundschlinge.png");

        page.IsUmlenkungen = true;
        PhoneRender.Settle();
        var festpunkte = VisibleTexts(Named(phone, "Festpunkte"));
        Assert.All(SeilwindeViewModel.Festpunkte, f => Assert.Contains(f.Label, festpunkte));
        Assert.Contains(SeilwindeViewModel.UmlenkrolleText, VisibleTexts(Named(phone, "Umlenkungen")));

        var umlenkungen = (ScrollViewer)Named(phone, "Umlenkungen");
        var top = Named(phone, "Festpunkte").TranslatePoint(default, umlenkungen)?.Y ?? 0;
        umlenkungen.Offset = new Vector(0, umlenkungen.Offset.Y + top - 60);
        PhoneRender.Settle();
        phone.Capture("seilwinde-festpunkte.png");
    }

    [AvaloniaFact]
    public void The_seilwinde_result_bar_keeps_the_zugkraft_in_sight_and_leads_to_the_result()
    {
        var phone = new PhoneRender();
        var page = OpenSeilwinde(phone);
        var bar = (Button)Named(phone, "Ergebnisleiste");
        Assert.False(bar.IsEffectivelyVisible);

        page.Gewicht.Text = "1,5";
        page.Untergruende.Single(u => Equals(u.Wert, Untergrund.SchlammAchse)).IsSelected = true;
        page.Neigung.Text = "6";
        page.Geraete[0].IsSelected = true;
        PhoneRender.Settle();

        Assert.True(bar.IsEffectivelyVisible);
        Assert.Equal("Benötigte Zugkraft 16,6 kN, 1 LOSE ROLLE. Zum Ergebnis.", AutomationProperties.GetName(bar));
        var zugkraft = (TextBlock)Named(phone, "LeisteZugkraft");
        Assert.Equal("16,6 kN", zugkraft.Text);
        Assert.Contains("gelb", Named(phone, "LeisteMarke").Classes);
        Assert.Equal(["PKW, 1,5 t"], page.Gewichte.Where(g => g.IsSelected).Select(g => g.Name));
        Assert.Equal(["MZ 16"], page.Geraete.Where(g => g.IsSelected).Select(g => g.Name));

        bar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PhoneRender.Settle();

        var form = (ScrollViewer)Named(phone, "Form");
        var top = Named(phone, "ResultPanel").TranslatePoint(default, form)?.Y ?? double.NaN;
        Assert.True(Math.Abs(top) <= 1.0, $"the result starts {top} below the top of the page");
    }

    [AvaloniaFact]
    public void The_seilwinde_result_bar_shares_a_row_with_zuruecksetzen_on_a_phone_held_sideways()
    {
        var phone = new PhoneRender();
        FilledSeilwinde(phone);
        var bar = Named(phone, "Ergebnisleiste");
        var reset = Named(phone, "ResetButton");

        var upright = (Bar: TopLeft(phone, bar), Reset: TopLeft(phone, reset));
        Assert.True(upright.Reset.Y >= upright.Bar.Y + bar.Bounds.Height, "upright, ZURÜCKSETZEN is under the bar");

        // A small one: from 692 dp on the result stands beside the input, and the bar is gone.
        phone.Window.Width = 640;
        phone.Window.Height = 360;
        PhoneRender.Settle();

        var sideways = (Bar: TopLeft(phone, bar), Reset: TopLeft(phone, reset));
        Assert.True(Math.Abs(sideways.Reset.Y - sideways.Bar.Y) <= 1.0, $"the bar is at {sideways.Bar.Y}, ZURÜCKSETZEN at {sideways.Reset.Y}");
        Assert.True(sideways.Reset.X >= sideways.Bar.X + bar.Bounds.Width, "ZURÜCKSETZEN is right of the bar");
        Assert.True(reset.Bounds.Height >= 48, $"ZURÜCKSETZEN is {reset.Bounds.Height} high");

        phone.Window.Width = 915;
        phone.Window.Height = 412;
        PhoneRender.Settle();

        Assert.False(bar.IsEffectivelyVisible);
        Assert.True(Named(phone, "ResultPanel").IsEffectivelyVisible);

        static Point TopLeft(PhoneRender phone, Control control) =>
            control.TranslatePoint(default, phone.Window) ?? new Point(double.NaN, double.NaN);
    }

    [AvaloniaFact]
    public void The_seilwinde_choices_and_presets_stay_glove_sized_on_a_320_dp_phone()
    {
        var phone = new PhoneRender();
        phone.Window.Width = 320;
        OpenSeilwinde(phone);

        string[] kinds = ["chip", "segment", "wahl"];
        var controls = phone.Window.GetVisualDescendants().OfType<RadioButton>()
            .Where(r => kinds.Any(r.Classes.Contains))
            .ToList();
        Assert.Equal(Seilwindevorgaben.Gewichte.Count + Seilwindevorgaben.Geraete.Count + Seilwindevorgaben.Untergruende.Count + 2, controls.Count);
        foreach (var control in controls)
        {
            Assert.True(control.Bounds.Height >= 48, $"{control.GetType().Name} is {control.Bounds.Height} high");
        }
    }

    private static BaustoffeViewModel OpenBaustoffe(PhoneRender phone)
    {
        phone.Shell.Open(BaustoffeModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<BaustoffeViewModel>().First();
    }

    // The HOLZ tab with the beam of the issue's mock-up, its explanation, and the reference tabs (#16).
    [AvaloniaFact]
    public void The_baustoffe_work_out_a_burnt_beam_and_show_the_other_materials()
    {
        var phone = new PhoneRender();
        var page = OpenBaustoffe(phone);
        page.Breite.Text = "14";
        page.Hoehe.Text = "24";
        page.Brenndauer.Text = "30";
        PhoneRender.Settle();

        Assert.Equal(
            ["Abbrandtiefe", "2,4 cm", "Mit durchwärmter Schicht", "3,1 cm", "Restquerschnitt", "7,8 × 20,9 cm", "Restfläche", "48 %", "Rest-Biegewiderstand", "42 %"],
            ResultTexts(phone.Window));
        var texts = VisibleTexts(phone.Window);
        Assert.Contains("NACH 30 MINUTEN BRAND", texts);
        Assert.Contains(BaustoffeViewModel.Richtwert, texts);
        Assert.Contains(BaustoffeViewModel.ZeitHinweis, texts);
        Assert.True(Named(phone, "Zeichnung").IsEffectivelyVisible);
        Assert.True(Named(phone, "ResetButton").IsEffectivelyVisible);
        phone.Capture("49-baustoffe-holz.png");

        var rechenweg = Named(phone, "RechenwegPanel");
        rechenweg.BringIntoView();
        PhoneRender.Settle();
        texts = VisibleTexts(phone.Window);
        Assert.All(page.Rechenweg, line => Assert.Contains(line, texts));
        Assert.Contains(BaustoffeRechenweg.Quelle, texts);
        phone.Capture("50-baustoffe-rechenweg.png");

        var tabs = new (string Tab, IReadOnlyList<ReferenzAbschnitt> Abschnitte, string? Shot)[]
        {
            ("StahlTab", Baustoffinhalte.Stahl, "51-baustoffe-stahl.png"),
            ("BetonTab", Baustoffinhalte.Beton, null),
            ("MauerwerkTab", Baustoffinhalte.Mauerwerk, null),
        };
        foreach (var (tab, abschnitte, shot) in tabs)
        {
            ((RadioButton)Named(phone, tab)).IsChecked = true;
            PhoneRender.Settle();

            texts = VisibleTexts(phone.Window);
            Assert.False(Named(phone, "HolzRechner").IsEffectivelyVisible);
            Assert.False(Named(phone, "ResetButton").IsEffectivelyVisible);
            Assert.All(abschnitte, a =>
            {
                Assert.Contains(a.Titel, texts);
                Assert.All(a.Zeilen, z => Assert.Contains(z.Text, texts));
            });
            Assert.All(Baustoffinhalte.Quellen, q => Assert.Contains(q, texts));
            if (shot is not null)
            {
                phone.Capture(shot);
            }
        }
    }

    // The choices are rows of buttons, so the results start on the first screen of a phone. A promise
    // for the font size the phone ships with: at a larger one the page scrolls, and may.
    [AvaloniaFact]
    public void The_baustoffe_results_start_on_the_first_screen()
    {
        var phone = new PhoneRender();
        phone.Shell.TextSize.Selected = TextSize.Mittel;
        phone.Shell.TextSize.SystemScale = 1.0;
        var page = OpenBaustoffe(phone);
        page.Breite.Text = "14";
        page.Hoehe.Text = "24";
        page.Brenndauer.Text = "30";
        PhoneRender.Settle();

        var heading = Named(phone, "ResultHeading");
        var scroller = Named(phone, "Scroller");
        var top = heading.TranslatePoint(default, scroller);
        Assert.NotNull(top);
        Assert.True(top.Value.Y + heading.Bounds.Height <= scroller.Bounds.Height, $"The results start {top.Value.Y} px down a {scroller.Bounds.Height} px page.");
    }

    // A legend label wraps beside the drawing at the largest text, and never runs off the page; nor does
    // the widest result, on the narrowest phone.
    [AvaloniaFact]
    public void The_baustoffe_legend_wraps_within_the_page_at_large_text()
    {
        var phone = new PhoneRender();
        phone.Shell.TextSize.Selected = TextSize.Gross;
        phone.Shell.TextSize.SystemScale = 2.0;
        phone.Window.Width = 320;
        var page = OpenBaustoffe(phone);
        page.Breite.Text = "300";
        page.Hoehe.Text = "300";
        page.Brenndauer.Text = "30";
        PhoneRender.Settle();

        var legend = phone.Window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Text is { } text && (text.StartsWith("verkohlt", StringComparison.Ordinal) || text.StartsWith("durchwärmt", StringComparison.Ordinal) || text == "trägt noch" || text == "Seite im Feuer"))
            .ToList();
        Assert.Equal(4, legend.Count);
        Assert.All(legend, label =>
        {
            var right = label.TranslatePoint(new Point(label.Bounds.Width, 0), phone.Window);
            Assert.NotNull(right);
            Assert.True(right.Value.X <= phone.Window.Width, $"{label.Text} ends at {right.Value.X} on a {phone.Window.Width} px page.");
            Assert.True(label.DesiredSize.Width <= label.Bounds.Width + 1, $"{label.Text} is cut at {label.Bounds.Width}.");
        });

        var values = Named(phone, "Results").GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("display")).ToList();
        Assert.Contains(values, v => v.Text == "293,8 × 296,9 cm");
        Assert.All(values, value =>
        {
            var right = value.TranslatePoint(new Point(value.Bounds.Width, 0), phone.Window);
            Assert.NotNull(right);
            Assert.True(right.Value.X <= phone.Window.Width, $"{value.Text} ends at {right.Value.X} on a {phone.Window.Width} px page.");
        });
    }

    [AvaloniaFact]
    public void The_baustoffe_show_a_column_without_a_bending_figure()
    {
        var phone = new PhoneRender();
        var page = OpenBaustoffe(phone);
        page.IsAlleSeiten = true;
        page.Breite.Text = "20";
        page.Hoehe.Text = "20";
        page.Brenndauer.Text = "30";
        PhoneRender.Settle();

        Assert.DoesNotContain("Rest-Biegewiderstand", ResultTexts(phone.Window));
        Assert.True(Named(phone, "ResultNote").IsEffectivelyVisible);
        Assert.Contains(BaustoffeViewModel.Stuetze, VisibleTexts(phone.Window));
    }

    private static TuisViewModel OpenTuis(PhoneRender phone)
    {
        phone.Shell.Open(TuisModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<TuisViewModel>().First();
    }

    private static void Click(PhoneRender phone, string name)
    {
        var button = (Button)Named(phone, name);
        Assert.True(button.IsEffectivelyVisible, $"{name} is hidden.");
        button.Command?.Execute(button.CommandParameter);
        PhoneRender.Settle();
    }

    // The three tabs a crew sees, with the README's screenshots: the Stufen, the National Response
    // Center with the others folded away, and the form partly filled in (#205).
    [AvaloniaFact]
    public void The_tuis_shows_the_stufen_the_national_response_center_and_the_form()
    {
        var phone = new PhoneRender();
        OpenTuis(phone);

        var stufen = VisibleTexts(phone.Window);
        Assert.All(Tuisinhalte.Stufen, s => Assert.Contains(s.Titel, stufen));
        Assert.DoesNotContain(Tuisinhalte.NationalResponseCenter.Nummer, stufen);
        phone.Capture("37-tuis-stufen.png");

        ((RadioButton)Named(phone, "AnfordernTab")).IsChecked = true;
        PhoneRender.Settle();

        var anfordern = VisibleTexts(phone.Window);
        Assert.Contains(Tuisinhalte.NationalResponseCenter.Nummer, anfordern);
        Assert.Contains(Tuisinhalte.WeitereHinweis, anfordern);
        Assert.Contains(Tuisinhalte.WeitereZeigen, anfordern);
        Assert.Contains(Tuisinhalte.UeberLeitstelle, anfordern);
        Assert.All(Tuisinhalte.WeitereLeitstellen, z => Assert.DoesNotContain(z.Nummer, anfordern));
        phone.Capture("38-tuis-anfordern.png");

        ((RadioButton)Named(phone, "BereithaltenTab")).IsChecked = true;
        PhoneRender.Settle();

        var boxes = phone.Window.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible).ToList();
        Assert.Equal(Tuisinhalte.Angaben.Count, boxes.Count);
        boxes[0].Text = "1203";
        boxes[1].Text = "33";
        boxes[2].Text = "Benzin";
        boxes[3].Text = "Tankfahrzeug, 3 Kammern, eine undicht";
        var haken = phone.Window.GetVisualDescendants().OfType<CheckBox>().Where(c => c.IsEffectivelyVisible).ToList();
        Assert.Equal(Tuisinhalte.Angaben.Count, haken.Count);
        haken[0].IsChecked = true;
        haken[1].IsChecked = true;
        haken[2].IsChecked = true;
        PhoneRender.Settle();
        Assert.True(Named(phone, "ZuruecksetzenButton").IsEffectivelyVisible);
        Assert.False(Named(phone, "LoeschenFrage").IsEffectivelyVisible);
        phone.Capture("39-tuis-bereithalten.png");
    }

    // The other Leitstellen fold out behind a visible button and back again, each with its own
    // ANRUFEN, glove-sized and named for a screen reader (#205).
    [AvaloniaFact]
    public void The_tuis_folds_the_other_leitstellen_out_and_every_anrufen_dials_its_number()
    {
        var phone = new PhoneRender();
        OpenTuis(phone).IsAnfordern = true;
        PhoneRender.Settle();

        Assert.False(Named(phone, "WeitereList").IsEffectivelyVisible);
        Click(phone, "NrcAnrufen");
        Assert.Equal("tel:+496216043333", phone.Dialer.Dialled[^1].OriginalString);

        Click(phone, "WeitereToggle");
        Assert.True(Named(phone, "WeitereList").IsEffectivelyVisible);
        Assert.Contains(Tuisinhalte.WeitereAusblenden, VisibleTexts(phone.Window));

        var buttons = Named(phone, "WeitereList").GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal(Tuisinhalte.WeitereLeitstellen.Count, buttons.Count);
        foreach (var (button, zentrale) in buttons.Zip(Tuisinhalte.WeitereLeitstellen))
        {
            Assert.True(button.Bounds.Height >= 48 - 0.5, $"{zentrale.Name}: ANRUFEN is {button.Bounds.Height} high.");
            Assert.Equal(zentrale.AnrufenName, AutomationProperties.GetName(button));
            button.Command?.Execute(button.CommandParameter);
            Assert.Equal(
                "tel:" + zentrale.Nummer.Replace(" ", string.Empty, StringComparison.Ordinal),
                phone.Dialer.Dialled[^1].OriginalString);
        }

        phone.Capture("tuis-anfordern-alle.png");

        Click(phone, "WeitereToggle");
        Assert.False(Named(phone, "WeitereList").IsEffectivelyVisible);
        Assert.False(Named(phone, "AnrufStatus").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Without_a_dialer_the_tuis_says_to_dial_by_hand_under_the_national_response_center()
    {
        var phone = new PhoneRender();
        phone.Dialer.Result = false;
        OpenTuis(phone).IsAnfordern = true;
        PhoneRender.Settle();

        Click(phone, "NrcAnrufen");

        var status = (TextBlock)Named(phone, "AnrufStatus");
        Assert.True(status.IsEffectivelyVisible);
        Assert.Equal(Tuisinhalte.KeinTelefon, status.Text);
        Assert.Contains(Tuisinhalte.KeinTelefon, phone.ScreenReader.Said);
    }

    // ZURÜCKSETZEN asks first; BEHALTEN keeps the form, WIRKLICH LÖSCHEN empties it (#205).
    [AvaloniaFact]
    public void Zuruecksetzen_asks_before_the_tuis_form_is_cleared()
    {
        var phone = new PhoneRender();
        var vm = OpenTuis(phone);
        vm.IsBereithalten = true;
        PhoneRender.Settle();
        var box = phone.Window.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
        box.Text = "1203";
        PhoneRender.Settle();
        Assert.Equal("1203", vm.Angaben[0].Text);

        Click(phone, "ZuruecksetzenButton");
        Assert.True(Named(phone, "LoeschenFrage").IsEffectivelyVisible);
        Assert.False(Named(phone, "ZuruecksetzenButton").IsEffectivelyVisible);
        Assert.Contains(Tuisinhalte.LoeschenFrage, VisibleTexts(phone.Window));
        phone.Capture("tuis-loeschen-frage.png");

        Click(phone, "BehaltenButton");
        Assert.Equal("1203", box.Text);
        Assert.False(Named(phone, "LoeschenFrage").IsEffectivelyVisible);

        Click(phone, "ZuruecksetzenButton");
        Click(phone, "WirklichLoeschenButton");
        Assert.True(string.IsNullOrEmpty(box.Text));
        Assert.True(Named(phone, "ZuruecksetzenButton").IsEffectivelyVisible);
        Assert.Contains(Tuisinhalte.Geloescht, phone.ScreenReader.Said);
    }

    // At 200 % on a 320 dp phone, every number and every ANRUFEN stays whole (#198's lesson).
    [AvaloniaFact]
    public void The_tuis_numbers_wrap_rather_than_clip_at_the_largest_text_on_a_320_dp_phone()
    {
        var phone = new PhoneRender();
        phone.Shell.TextSize.Selected = TextSize.Gross;
        phone.Shell.TextSize.SystemScale = 2.0;
        phone.Window.Width = 320;
        var vm = OpenTuis(phone);
        vm.IsAnfordern = true;
        vm.WeitereSichtbar = true;
        PhoneRender.Settle();

        // Width, not WidthIncludingTrailingWhitespace: a wrapped line ends in the space it broke at,
        // which takes room but draws nothing.
        var page = Named(phone, "Anfordern");
        Assert.All(
            page.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible),
            t => Assert.True(
                t.TextLayout.Width <= t.Bounds.Width + 0.5,
                $"{t.Text} needs {t.TextLayout.Width} but has {t.Bounds.Width}."));
        Assert.All(
            page.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible),
            b =>
            {
                var at = b.TranslatePoint(default, page) ?? throw new InvalidOperationException("A button is not on the page.");
                Assert.True(at.X >= -0.5 && at.X + b.Bounds.Width <= page.Bounds.Width + 0.5, $"{AutomationProperties.GetName(b)} runs off the page.");
            });
        phone.Capture("tuis-320-200.png");
    }

    [AvaloniaFact]
    public void Every_tuis_page_names_its_source()
    {
        var phone = new PhoneRender();
        OpenTuis(phone);

        foreach (var tab in new[] { "StufenTab", "AnfordernTab", "BereithaltenTab" })
        {
            ((RadioButton)Named(phone, tab)).IsChecked = true;
            PhoneRender.Settle();

            var texts = VisibleTexts(phone.Window);
            Assert.Contains(Tuisinhalte.Quelle, texts);
            Assert.Contains(Tuisinhalte.SourceNote, texts);
        }
    }

    [AvaloniaFact]
    public void The_dekon_platz_shows_only_the_values_of_its_stufe()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(DekonPlatzModule.HelperId);
        PhoneRender.Settle();

        Assert.Contains("7. Person warm halten", VisibleTexts(phone.Window));
        Assert.DoesNotContain(VisibleTexts(phone.Window), t => t.Contains("10 m x 25 m", StringComparison.Ordinal));
        phone.Capture("08-dekon-stufe-1.png");

        ((RadioButton)Named(phone, "StufeZwei")).IsChecked = true;
        PhoneRender.Settle();

        Assert.Contains("2. Fläche abgrenzen: 9 x 4 m, bei Schwarz-Weiß 8 x 4 m", VisibleTexts(phone.Window));
        Assert.DoesNotContain("7. Person warm halten", VisibleTexts(phone.Window));
        phone.Capture("09-dekon-stufe-2.png");

        ((RadioButton)Named(phone, "StufeDrei")).IsChecked = true;
        PhoneRender.Settle();

        Assert.Contains("Platzbedarf: 10 m x 25 m", VisibleTexts(phone.Window));
        Assert.DoesNotContain(VisibleTexts(phone.Window), t => t.Contains("9 x 4 m", StringComparison.Ordinal));
        phone.Capture("10-dekon-stufe-3.png");
    }

    [AvaloniaFact]
    public void Every_dekon_platz_drawing_tells_a_screen_reader_what_it_shows()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(DekonPlatzModule.HelperId);
        PhoneRender.Settle();

        ((RadioButton)Named(phone, "StufeZwei")).IsChecked = true;
        PhoneRender.Settle();
        var zwei = DrawingNames(phone.Window);
        ((RadioButton)Named(phone, "StufeDrei")).IsChecked = true;
        PhoneRender.Settle();
        var drei = DrawingNames(phone.Window);

        Assert.Equal(Dekonvorgaben.StufeZwei.SelectMany(s => s.Drawings).Select(d => d.Description), zwei);
        Assert.Equal(Dekonvorgaben.StufeDrei.SelectMany(s => s.Drawings).Select(d => d.Description), drei);
    }

    [AvaloniaFact]
    public void Choosing_another_stufe_starts_at_the_top_of_its_page()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(DekonPlatzModule.HelperId);
        PhoneRender.Settle();
        ((RadioButton)Named(phone, "StufeDrei")).IsChecked = true;
        PhoneRender.Settle();
        var scroller = (ScrollViewer)Named(phone, "Scroller");
        scroller.Offset = new Vector(0, 200);
        PhoneRender.Settle();
        Assert.True(scroller.Offset.Y > 100, "The page must have scrolled for this test to mean anything.");

        ((RadioButton)Named(phone, "StufeZwei")).IsChecked = true;
        PhoneRender.Settle();

        Assert.Equal(0, scroller.Offset.Y, precision: 0);
    }

    [AvaloniaFact]
    public void The_dekon_platz_names_its_sources()
    {
        var phone = new PhoneRender();
        phone.Shell.Open(DekonPlatzModule.HelperId);
        PhoneRender.Settle();

        var texts = Texts(Named(phone, "SourceList"));

        Assert.All(Dekonvorgaben.Sources, source => Assert.Contains(source, texts));
        Assert.Contains(Dekonvorgaben.SourceNote, texts);
    }

    private static HydrantenkarteViewModel OpenHydrantenkarte(PhoneRender phone)
    {
        phone.Shell.Open(HydrantenModule.HelperId);
        var vm = Assert.IsType<HydrantenkarteViewModel>(phone.Shell.Current);
        PhoneRender.SettleUntil(() => vm.Hydranten.Count > 0);
        return vm;
    }

    [AvaloniaFact]
    public void The_hydrantenkarte_shows_the_pack_and_asks_for_the_vehicle_first()
    {
        var phone = new PhoneRender();

        var vm = OpenHydrantenkarte(phone);

        Assert.Equal(3, vm.Hydranten.Count);
        Assert.True(Named(phone, "StatusBanner").IsVisible);
        Assert.Equal(HydrantenkarteViewModel.PlacingText, ((TextBlock)Named(phone, "StatusText")).Text);
        Assert.Equal(FictionalRegionPack.Attribution, vm.Map.Attribution);
        Assert.False(Named(phone, "Nearest").IsEffectivelyVisible);

        // The person at the vehicle pins it with one tap in thumb reach.
        var hier = (Button)Named(phone, "FahrzeugHier");
        Assert.True(hier.IsEffectivelyVisible);
        Assert.True(hier.Bounds.Height >= 48, "STANDORT ÜBERNEHMEN is lower than 48.");
        Assert.Equal(["STANDORT ÜBERNEHMEN"], VisibleTexts(hier));
        Assert.False(Named(phone, "CancelMove").IsEffectivelyVisible);

        // Or the map is moved under the pin in its middle, whose tip is the spot FAHRZEUG HIER SETZEN takes.
        var setzen = (Button)Named(phone, "FahrzeugSetzen");
        Assert.True(setzen.IsEffectivelyVisible);
        Assert.True(setzen.Bounds.Height >= 48, "FAHRZEUG HIER SETZEN is lower than 48.");
        var ziel = Named(phone, "ZielPin");
        var map = Named(phone, "Map");
        Assert.True(ziel.IsEffectivelyVisible);
        var tip = ziel.TranslatePoint(new Point(ziel.Bounds.Width / 2, ziel.Bounds.Height / 2), map);
        Assert.NotNull(tip);
        Assert.Equal(map.Bounds.Width / 2, tip.Value.X, precision: 0);
        Assert.Equal(map.Bounds.Height / 2, tip.Value.Y, precision: 0);
        phone.Capture("hydrantenkarte-fahrzeug-setzen.png");
        var icon = hier.GetVisualDescendants().OfType<PathIcon>().Single().Data;

        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        PhoneRender.Settle();
        Assert.False(hier.IsEffectivelyVisible);
        Assert.False(setzen.IsEffectivelyVisible);
        Assert.False(ziel.IsEffectivelyVisible);

        // The pin shows what the button showed: that is what tells the two belong together.
        Assert.Same(icon, Named(phone, "FahrzeugPin").GetVisualDescendants().OfType<PathIcon>().Single().Data);

        vm.FahrzeugVerschiebenCommand.Execute(null);
        PhoneRender.Settle();
        Assert.True(hier.IsEffectivelyVisible);
        Assert.True(Named(phone, "CancelMove").IsEffectivelyVisible);
        Assert.True(setzen.IsEffectivelyVisible);
        Assert.True(ziel.IsEffectivelyVisible);
        phone.Capture("hydrantenkarte-fahrzeug-verschieben.png");

        // The map is dragged, the pin stays, and the vehicle is set under it.
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(new GeoPoint(FictionalRegionPack.Musterstrasse1.Latitude, FictionalRegionPack.Musterstrasse1.Longitude + 0.0005), vm.Map.Zoom));
        PhoneRender.Settle();
        phone.Capture("hydrantenkarte-fahrzeug-verschoben.png");
        setzen.Command!.Execute(null);
        Assert.Equal(vm.Map.Center, vm.Fahrzeug);
    }

    [AvaloniaFact]
    public void A_tapped_vehicle_lists_the_nearest_hydranten_with_their_b_schlaeuche()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);

        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        PhoneRender.Settle();
        Assert.True(Named(phone, "Nearest").IsEffectivelyVisible);
        vm.NaechsteHydrantenCommand.Execute(null);
        PhoneRender.SettleUntil(() => vm.Nearest[0].HasWeg);

        Assert.False(Named(phone, "StatusBanner").IsVisible);
        Assert.Single(Named(phone, "FahrzeugPin").GetVisualDescendants().OfType<PathIcon>());
        var rows = VisibleTexts(Named(phone, "NearestRows"));
        Assert.Equal(
            ["1", "Unterflurhydrant DN 100", "56 m Schlauchweg · 3 B-Schläuche (Luftlinie 56 m)", "2", "Überflurhydrant DN 150", "105 m Schlauchweg · 6 B-Schläuche (Luftlinie 93 m)", "3", "Unterflurhydrant DN 80", "234 m Schlauchweg · 12 B-Schläuche (Luftlinie 167 m)"],
            rows);

        // The flags carry the list's numbers while it is open, and only then (#213).
        var map = phone.Window.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        Assert.Equal([1, 2, 3], vm.Nearest.Select(r => Assert.IsAssignableFrom<IReadOnlyDictionary<WaterPoint, int>>(map.WaterPointNumbers)[r.Point]));

        phone.Capture("12-hydrantenkarte-naechste.png");

        Assert.Contains(HydrantenRechenweg.Regel[1], VisibleTexts(Named(phone, "ListeRechenweg")));
        Assert.False(Named(phone, "ListeWegHinweis").IsVisible);

        vm.WaehleCommand.Execute(vm.Nearest[1]);
        PhoneRender.Settle();
        Assert.True(Named(phone, "HydrantCard").IsVisible);
        Assert.Equal("Überflurhydrant DN 150", ((TextBlock)Named(phone, "KartenTitel")).Text);
        Assert.Equal("105 m Schlauchweg", ((TextBlock)Named(phone, "StreckeText")).Text);
        Assert.Equal("6 B-Schläuche · Luftlinie 93 m", ((TextBlock)Named(phone, "StreckeNeben")).Text);

        // One hydrant, one action: the Fzg buttons give way to the Pfeil (#261).
        Assert.False(Named(phone, "Nearest").IsEffectivelyVisible);
        Assert.Equal("Schließen", AutomationProperties.GetName(Named(phone, "KarteSchliessen")));
        Assert.Contains("B-Schläuche: 105 m ÷ 20 m = 5,3, aufgerundet 6.", VisibleTexts(Named(phone, "KarteRechenweg")));
        var way = Assert.IsType<MapRouteLine>(Named(phone, "SchlauchwegLinie")).Points ?? [];
        Assert.NotEmpty(way);

        // The whole way is on the map beside the open card, clear of the buttons.
        Assert.All(way, p => Assert.True(new Rect(map.Bounds.Size).Deflate(8).Contains(MapDrawing.ToScreen(vm.Map.Center, vm.Map.Zoom, map.Bounds.Size, p))));
        Assert.DoesNotContain("OSM", VisibleTexts(Named(phone, "HydrantCard")));
        Assert.Null(map.WaterPointNumbers);

        phone.Capture("13-hydrantenkarte-hydrant.png");
    }

    // Without the road graph the list stays Luftlinie and says where the road graph is (#60).
    [AvaloniaFact]
    public void Without_the_road_graph_the_list_says_luftlinie_and_leads_to_the_kartenpakete()
    {
        var phone = new PhoneRender(roads: false);
        var vm = OpenHydrantenkarte(phone);

        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        vm.NaechsteHydrantenCommand.Execute(null);
        PhoneRender.SettleUntil(() => vm.WegHinweis is not null);

        Assert.Contains("56 m Luftlinie · mind. 3 B-Schläuche", VisibleTexts(Named(phone, "NearestRows")));
        Assert.Equal(HydrantenkarteViewModel.OhneStrassennetzText, ((TextBlock)Named(phone, "ListeWegHinweis")).Text);
        var button = (Button)Named(phone, "Kartenpakete");
        Assert.True(button.IsEffectivelyVisible);
        Assert.True(button.Bounds.Height >= 48);
        button.BringIntoView();
        PhoneRender.Settle();
        phone.Capture("hydrantenkarte-ohne-strassennetz.png");

        button.Command?.Execute(null);
        PhoneRender.Settle();
        Assert.IsType<SettingsViewModel>(phone.Shell.Current);
    }

    [AvaloniaFact]
    public async Task Einstellungen_list_the_kartenpakete_and_fetch_the_offer_only_on_request()
    {
        var phone = new PhoneRender();
        OpenSettings(phone, SettingsPage.Karten);

        Assert.Equal("1 installiert", ((TextBlock)Named(phone, "MapPacksSummary")).Text);
        Assert.Equal(["Landkreis Fürstenfeldbruck"], VisibleTexts(Named(phone, "MapPackRows")).Take(1));

        var settings = Assert.IsType<SettingsViewModel>(phone.Shell.Current);
        Assert.NotNull(settings.Maps);
        await settings.Maps.LoadCatalogCommand.ExecuteAsync(null);
        PhoneRender.Settle();

        var rows = VisibleTexts(Named(phone, "MapPackRows"));
        Assert.Contains("Landkreis Musterkreis", rows);
        Assert.Contains("HERUNTERLADEN", rows);
    }

    [AvaloniaFact]
    public async Task The_richtungspfeil_points_from_the_phone_to_the_chosen_hydrant()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[1]);
        PhoneRender.Settle();
        Assert.True(Named(phone, "PfeilStarten").IsEffectivelyVisible);

        await vm.PfeilStartenCommand.ExecuteAsync(null);

        // Up the Hauptstraße, north of the Marktplatz: the way runs south, then left into the Bahnhofstraße.
        phone.Location.Move(new Core.Map.GeoPoint(48.1800, 11.2555), phone.Time.GetUtcNow(), accuracy: 6);
        phone.Compass.Turn(150);
        var pfeil = Assert.IsType<RichtungspfeilViewModel>(vm.Pfeil);
        PhoneRender.SettleUntil(() => pfeil.Weg is not null);

        Assert.True(Named(phone, "Arrow").IsEffectivelyVisible);
        Assert.Equal("272 m", ((TextBlock)Named(phone, "Distance")).Text);
        Assert.Equal("Luftlinie 226 m", ((TextBlock)Named(phone, "PfeilLuftlinie")).Text);
        Assert.Equal("In 170 m leicht links, Bahnhofstraße", ((TextBlock)Named(phone, "Schritt")).Text);
        Assert.Equal("Richtung S (180°)", ((TextBlock)Named(phone, "Direction")).Text);
        Assert.Equal("Richtung S (180°)", AutomationProperties.GetName(Named(phone, "Arrow")));
        Assert.Contains("Als Nächstes leicht links, Bahnhofstraße", phone.ScreenReader.Said);

        phone.Capture("14-hydrantenkarte-pfeil.png");

        ((Button)Named(phone, "PfeilBeenden")).Command?.Execute(null);
        PhoneRender.Settle();
        Assert.False(phone.Location.IsRunning);
        Assert.False(Named(phone, "Richtungspfeil").IsEffectivelyVisible);
    }

    // At the hydrant: once the signal, AM HYDRANTEN in large letters, and the arrow, smaller, still showing the way (#70).
    [AvaloniaFact]
    public async Task At_the_hydrant_the_phone_signals_once_and_says_so_over_a_smaller_arrow()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[0]);
        await vm.PfeilStartenCommand.ExecuteAsync(null);
        phone.Location.Move(FictionalRegionPack.Musterstrasse1, phone.Time.GetUtcNow());
        phone.Compass.Turn(0);
        PhoneRender.Settle();
        var before = Named(phone, "ArrowBox").Bounds.Height;
        Assert.False(Named(phone, "Angekommen").IsVisible);
        Assert.Equal(0, phone.Signal.Played);

        // About 4 m south of the hydrant.
        Assert.NotNull(vm.Selected);
        var target = vm.Selected.Position;
        phone.Location.Move(new Core.Map.GeoPoint(target.Latitude - 0.00004, target.Longitude), phone.Time.GetUtcNow());
        PhoneRender.Settle();

        Assert.Equal(1, phone.Signal.Played);
        Assert.True(Named(phone, "Angekommen").IsEffectivelyVisible);
        Assert.Equal("AM HYDRANTEN", ((TextBlock)Named(phone, "Angekommen")).Text);
        Assert.True(Named(phone, "Arrow").IsEffectivelyVisible);
        Assert.True(Named(phone, "ArrowBox").Bounds.Height < before, "The arrow shrinks at the hydrant.");
        Assert.True(Named(phone, "Angekommen").Bounds.Bottom <= Named(phone, "ArrowBox").Bounds.Top, "AM HYDRANTEN stands above the arrow.");

        phone.Capture("angekommen.png");
    }

    [AvaloniaFact]
    public async Task Leaving_the_hydrantenkarte_switches_the_gps_off()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[0]);
        await vm.PfeilStartenCommand.ExecuteAsync(null);
        Assert.True(phone.Location.IsRunning);

        phone.Shell.GoHome();

        Assert.False(phone.Location.IsRunning);
        Assert.False(phone.Compass.IsRunning);
    }

    [AvaloniaFact]
    public async Task Mein_standort_sits_above_the_zoom_buttons_and_marks_the_phone_on_the_map()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        var standort = Named(phone, "Standort");
        var zoomIn = Named(phone, "ZoomIn");

        Assert.True(standort.IsEffectivelyVisible);
        Assert.Equal("Mein Standort", AutomationProperties.GetName(standort));
        var standortBox = standort.Bounds;
        var zoomBox = zoomIn.Bounds;
        Assert.True(standortBox.Bottom <= zoomBox.Top, "MEIN STANDORT sits above +.");
        Assert.True(Math.Abs(standortBox.Left - zoomBox.Left) <= 0.5, "MEIN STANDORT shares the zoom buttons' column.");

        await vm.StandortZeigenCommand.ExecuteAsync(null);
        phone.Location.Move(FictionalRegionPack.Musterstrasse1, phone.Time.GetUtcNow());
        PhoneRender.Settle();

        Assert.Equal(FictionalRegionPack.Musterstrasse1, vm.Map.Center);
        Assert.Single(Named(phone, "StandortDot").GetVisualDescendants().OfType<Ellipse>());
        Assert.False(phone.Location.IsRunning);

        phone.Capture("standort.png");
    }

    // The banner said "Kartenpakete unter Einstellungen laden" and left the way there to the user (#129).
    [AvaloniaFact]
    public void The_banner_about_a_missing_kartenpaket_has_a_button_that_goes_to_einstellungen()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        Assert.False(Named(phone, "StatusAction").IsVisible);
        Assert.False(Named(phone, "StatusDecline").IsVisible);

        vm.TapCommand.Execute(new GeoPoint(50.0, 8.0));
        PhoneRender.Settle();

        var action = (Button)Named(phone, "StatusAction");
        Assert.Equal(HydrantenkarteViewModel.NoPackForFahrzeugText, ((TextBlock)Named(phone, "StatusText")).Text);
        Assert.True(action.IsEffectivelyVisible);
        Assert.Equal(HydrantenkarteViewModel.KartenpaketeLabel, action.Content);
        Assert.True(action.Bounds.Height >= 48 - 0.5, $"The button is {action.Bounds.Height} high.");
        phone.Capture("hydrantenkarte-banner-kartenpakete.png");

        Tap(phone, action);
        PhoneRender.Settle();

        // The button lands on what it names, KARTEN, not at ANZEIGE (#215, #247).
        Assert.True(Assert.IsType<SettingsViewModel>(phone.Shell.Current).IsKarten);
        Assert.True(((RadioButton)Named(phone, "KartenTab")).IsChecked);
        var scroller = (ScrollViewer)Named(phone, "Scroller");
        Assert.True(OnScreen(scroller, Named(phone, "LoadCatalog")), "LISTE LADEN is not on the screen.");
        phone.Capture("einstellungen-kartenpakete-einsprung.png");

        // System Back returns to the map, the vehicle still set.
        Assert.True(phone.Shell.HandleSystemBack());
        PhoneRender.Settle();
        Assert.Same(vm, phone.Shell.Current);
        Assert.True(vm.HasFahrzeug);
    }

    [AvaloniaFact]
    public void Einstellungen_from_the_overview_still_open_at_the_top()
    {
        var phone = new PhoneRender();
        phone.Shell.Home.OpenSettingsCommand.Execute(null);
        PhoneRender.Settle();

        Assert.True(((RadioButton)Named(phone, "AnzeigeTab")).IsChecked);
        Assert.Equal(0, ((ScrollViewer)Named(phone, "Scroller")).Offset.Y, precision: 0);
    }

    // Whether the whole of a control lies within what the scroller shows.
    private static bool OnScreen(ScrollViewer scroller, Control control) =>
        control.TranslatePoint(default, scroller) is { } top
        && top.Y >= 0
        && top.Y + control.Bounds.Height <= scroller.Viewport.Height + 0.5;

    // Waiting for an accurate fix can take 20 seconds; a sentence alone looks as if nothing happened.
    [AvaloniaFact]
    public async Task While_the_gps_gets_more_accurate_a_bar_runs_under_the_message()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        Assert.False(Named(phone, "Suche").IsEffectivelyVisible);

        await vm.FahrzeugHierCommand.ExecuteAsync(null);
        phone.Location.Move(FictionalRegionPack.Musterstrasse1, DateTimeOffset.UnixEpoch, accuracy: 40);
        PhoneRender.Settle();

        var bar = Named(phone, "Suche").GetVisualDescendants().OfType<ProgressBar>().Single();
        Assert.True(bar.IsEffectivelyVisible);
        Assert.True(bar.IsIndeterminate);
        Assert.Equal(HydrantenkarteViewModel.StandortVerfeinertText(40), ((TextBlock)Named(phone, "StatusText")).Text);
        Assert.True(Named(phone, "CancelMove").IsEffectivelyVisible);
        phone.Capture("hydrantenkarte-standort-sucht.png");

        // With animations removed the sentence is what is left.
        phone.Shell.ReduceMotion = true;
        PhoneRender.Settle();
        Assert.False(bar.IsEffectivelyVisible);
        Assert.True(Named(phone, "StatusText").IsEffectivelyVisible);
        phone.Shell.ReduceMotion = false;

        phone.Location.Move(FictionalRegionPack.Musterstrasse1, DateTimeOffset.UnixEpoch, accuracy: 5);
        PhoneRender.Settle();
        Assert.False(bar.IsEffectivelyVisible);
        Assert.True(vm.HasFahrzeug);
    }

    // Refused for good, the page said "in den Android-Einstellungen erteilen" and had no way there (#129).
    [AvaloniaFact]
    public async Task A_refused_standort_explains_first_and_then_leads_to_android_s_settings()
    {
        var phone = new PhoneRender();

        // Refused once: the permission is not there, so opening the map does not look for the phone.
        phone.Location.IsGranted = false;
        phone.Location.NeedsExplanation = true;
        var vm = OpenHydrantenkarte(phone);

        await vm.StandortZeigenCommand.ExecuteAsync(null);
        PhoneRender.Settle();

        var action = (Button)Named(phone, "StatusAction");
        var decline = (Button)Named(phone, "StatusDecline");
        Assert.Equal(HydrantenkarteViewModel.StandortErklaerungText, ((TextBlock)Named(phone, "StatusText")).Text);
        Assert.Equal(HydrantenkarteViewModel.FreigebenLabel, action.Content);
        Assert.True(decline.IsEffectivelyVisible);
        Assert.Equal(0, phone.Location.Starts);
        phone.Capture("hydrantenkarte-standort-erklaerung.png");

        phone.Location.Access = LocationAccess.Denied;
        phone.Location.NeedsExplanation = false;
        Tap(phone, action);
        PhoneRender.Settle();

        Assert.Equal(1, phone.Location.Starts);
        Assert.Equal(HydrantenkarteViewModel.StandortVerweigertText, ((TextBlock)Named(phone, "StatusText")).Text);
        Assert.Equal(HydrantenkarteViewModel.AppEinstellungenLabel, action.Content);
        Assert.False(decline.IsVisible);
        phone.Capture("hydrantenkarte-standort-verweigert.png");

        Tap(phone, action);

        Assert.Equal(1, phone.SystemSettings.AppSettings);
    }

    [AvaloniaFact]
    public async Task A_refused_richtungspfeil_leads_to_android_s_settings_and_back()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[1]);
        phone.Location.Access = LocationAccess.Denied;

        await vm.PfeilStartenCommand.ExecuteAsync(null);
        PhoneRender.Settle();

        var action = (Button)Named(phone, "PfeilAction");
        Assert.Equal(RichtungspfeilViewModel.VerweigertText, ((TextBlock)Named(phone, "PfeilStatus")).Text);
        Assert.True(action.IsEffectivelyVisible);
        Assert.Equal(RichtungspfeilViewModel.AppEinstellungenLabel, action.Content);
        Assert.True(action.Bounds.Bottom <= Named(phone, "PfeilBeenden").Bounds.Top, "The action sits above BEENDEN.");
        phone.Capture("hydrantenkarte-pfeil-verweigert.png");

        Tap(phone, action);
        PhoneRender.Settle();

        Assert.Equal(1, phone.SystemSettings.AppSettings);
        Assert.Equal(RichtungspfeilViewModel.ErneutLabel, action.Content);

        phone.Location.Access = LocationAccess.Granted;
        Tap(phone, action);
        PhoneRender.Settle();

        Assert.True(phone.Location.IsRunning);
        Assert.False(action.IsVisible);
    }

    // With a fix of ± 1.800 m the arrow pointed as confidently as ever (#129).
    [AvaloniaFact]
    public async Task With_only_the_approximate_position_the_richtungspfeil_says_that_it_can_be_far_off()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[1]);
        phone.Location.IsApproximate = true;

        await vm.PfeilStartenCommand.ExecuteAsync(null);
        phone.Location.Move(FictionalRegionPack.Musterstrasse1, phone.Time.GetUtcNow(), accuracy: 1800);
        phone.Compass.Turn(30);
        PhoneRender.Settle();

        var hint = (TextBlock)Named(phone, "PfeilHinweis");
        Assert.True(hint.IsEffectivelyVisible);
        Assert.Equal(RichtungspfeilViewModel.UngefaehrText, hint.Text);
        Assert.Equal(RichtungspfeilViewModel.GenauLabel, ((Button)Named(phone, "PfeilAction")).Content);
        Assert.True(Named(phone, "Arrow").IsEffectivelyVisible);
        phone.Capture("hydrantenkarte-pfeil-ungefaehr.png");
    }

    // On a 360 x 640 phone the card and the list together left 53 dp of map, and a large font
    // took the rest (#129).
    [AvaloniaFact]
    public void On_a_small_phone_at_a_large_font_the_list_of_the_nearest_scrolls_and_the_map_keeps_its_buttons()
    {
        var phone = new PhoneRender();
        phone.Window.Width = 360;
        phone.Window.Height = 640;
        phone.Shell.TextSize.SystemScale = 1.5;
        var vm = OpenHydrantenkarte(phone);
        vm.TapCommand.Execute(FictionalRegionPack.Musterstrasse1);
        vm.NaechsteHydrantenCommand.Execute(null);
        vm.WaehleCommand.Execute(vm.Nearest[1]);
        PhoneRender.Settle();
        Assert.True(Named(phone, "HydrantCard").IsVisible);

        vm.NaechsteHydrantenCommand.Execute(null);
        PhoneRender.Settle();

        var scroll = (ScrollViewer)Named(phone, "PanelScroll");
        var page = scroll.FindAncestorOfType<UserControl>();
        Assert.NotNull(page);
        var map = Named(phone, "MapArea");
        Assert.False(Named(phone, "HydrantCard").IsVisible);
        Assert.True(Named(phone, "NearestList").IsVisible);
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, $"The list is {scroll.Extent.Height} high in a panel of {scroll.Viewport.Height} and scrolls.");
        Assert.True(map.Bounds.Height >= HydrantenkarteView.MapShare - 0.5, $"The map keeps {map.Bounds.Height} of {page.Bounds.Height} dp.");
        var zoomOut = Named(phone, "ZoomOut");
        var zoomBottom = zoomOut.TranslatePoint(new Point(0, zoomOut.Bounds.Height), map);
        Assert.NotNull(zoomBottom);
        Assert.True(zoomBottom.Value.Y <= map.Bounds.Height, "− is inside the map.");
        var compass = Named(phone, "Kompass").TranslatePoint(default, map);
        Assert.NotNull(compass);
        Assert.True(compass.Value.Y >= 0, "The compass is inside the map.");
        phone.Capture("hydrantenkarte-kleines-handy-liste.png");
    }

    // The compass turns with the map and is always there; a tap on it brings north back up (#107).
    [AvaloniaFact]
    public void The_compass_needle_turns_with_the_map_and_a_tap_turns_the_map_north_up()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        var kompass = Named(phone, "Kompass");
        var nadel = Assert.IsType<RotateTransform>(Named(phone, "Nadel").RenderTransform);

        Assert.True(kompass.IsEffectivelyVisible);
        Assert.Equal("Karte nach Norden ausrichten", AutomationProperties.GetName(kompass));
        var standort = Named(phone, "Standort");
        var buttons = kompass.GetVisualParent() ?? throw new InvalidOperationException("The compass stands in no column.");
        var standortTop = standort.TranslatePoint(default, buttons) ?? throw new InvalidOperationException("MEIN STANDORT is not beside the compass.");
        Assert.True(kompass.Bounds.Bottom <= standortTop.Y, "The compass sits above MEIN STANDORT.");
        Assert.True(kompass.Bounds.Height >= 48, "The compass is at least 48 dp.");
        Assert.Equal(0, nadel.Angle, precision: 3);

        vm.Map.ChangeViewCommand.Execute(new MapViewChange(vm.Map.Center, vm.Map.Zoom, 300));
        PhoneRender.Settle();
        Assert.Equal(300, nadel.Angle, precision: 3);
        phone.Capture("kompass-gedreht.png");

        Tap(phone, kompass);

        Assert.Equal(0, vm.Map.Rotation, precision: 3);
        Assert.Equal(0, nadel.Angle, precision: 3);
        Assert.True(kompass.IsEffectivelyVisible);
        phone.Capture("kompass-norden.png");
    }

    // Tapped where they are drawn, so nothing laid over the map may catch the tap instead (#68).
    [AvaloniaFact]
    public void Tapping_plus_and_minus_zooms_the_map_in_and_out()
    {
        var phone = new PhoneRender();
        var vm = OpenHydrantenkarte(phone);
        var before = vm.Map.Zoom;

        Tap(phone, Named(phone, "ZoomIn"));
        Assert.Equal(before + 1, vm.Map.Zoom, precision: 6);

        Tap(phone, Named(phone, "ZoomOut"));
        Assert.Equal(before, vm.Map.Zoom, precision: 6);
    }

    private static KennzeichnungenViewModel OpenKennzeichnungen(PhoneRender phone)
    {
        phone.Shell.Open(KennzeichnungenModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<KennzeichnungenViewModel>().First();
    }

    [AvaloniaFact]
    public void The_kennzeichnungen_read_a_gefahrnummer_and_show_every_group()
    {
        var phone = new PhoneRender();
        var vm = OpenKennzeichnungen(phone);

        ((TextBox)Named(phone, "Search")).Text = "X423";
        PhoneRender.Settle();
        Assert.True(Named(phone, "GefahrnummerCard").IsEffectivelyVisible);
        Assert.Contains(Gefahrnummern.WaterNote, VisibleTexts(phone.Window));
        phone.Capture("15-kennzeichnungen-nummer.png");

        vm.ClearCommand.Execute(null);
        ((RadioButton)Named(phone, "GefahrzettelGroup")).IsChecked = true;
        PhoneRender.Settle();
        Assert.False(Named(phone, "GefahrnummerCard").IsEffectivelyVisible);
        Assert.Contains("Entzündbare Gase", VisibleTexts(phone.Window));
        phone.Capture("16-kennzeichnungen-gefahrzettel.png");

        ((RadioButton)Named(phone, "GhsGroup")).IsChecked = true;
        PhoneRender.Settle();
        Assert.Contains("GHS01", VisibleTexts(phone.Window));
        phone.Capture("17-kennzeichnungen-ghs.png");

        ((RadioButton)Named(phone, "RohrleitungGroup")).IsChecked = true;
        PhoneRender.Settle();
        Assert.True(Named(phone, "GroupNote").IsEffectivelyVisible);
        Assert.Contains("Wasserdampf", VisibleTexts(phone.Window));
        phone.Capture("18-kennzeichnungen-rohrleitungen.png");

        ((RadioButton)Named(phone, "GasflascheGroup")).IsChecked = true;
        PhoneRender.Settle();
        Assert.Contains(vm.GroupNote, VisibleTexts(phone.Window));
        phone.Capture("19-kennzeichnungen-gasflaschen.png");
    }

    [AvaloniaFact]
    public void Every_kennzeichnungen_group_button_is_glove_sized()
    {
        var phone = new PhoneRender();
        _ = OpenKennzeichnungen(phone);

        foreach (var group in new[] { "WarntafelGroup", "GefahrzettelGroup", "GhsGroup", "RohrleitungGroup", "GasflascheGroup", "UnNummerGroup" })
        {
            var button = Named(phone, group);
            Assert.True(button.Bounds.Height >= 48, $"{group} is {button.Bounds.Height} high");
        }
    }

    [AvaloniaFact]
    public void Every_kennzeichen_shows_its_picture_and_names_it_for_a_screen_reader()
    {
        var phone = new PhoneRender();
        var vm = OpenKennzeichnungen(phone);

        foreach (var group in new[] { "WarntafelGroup", "GefahrzettelGroup", "GhsGroup", "RohrleitungGroup", "GasflascheGroup", "UnNummerGroup" })
        {
            ((RadioButton)Named(phone, group)).IsChecked = true;
            PhoneRender.Settle();

            var pictures = Named(phone, "Entries").GetVisualDescendants().OfType<PictureImage>().ToList();
            Assert.Equal(vm.Entries.Select(e => e.Name), pictures.Select(AutomationProperties.GetName));
            Assert.All(pictures, p => Assert.True(p.Source is not null, $"{p.Key} has no picture"));
        }
    }

    [AvaloniaFact]
    public void A_kennzeichnungen_search_without_hits_says_so()
    {
        var phone = new PhoneRender();
        _ = OpenKennzeichnungen(phone);

        ((TextBox)Named(phone, "Search")).Text = "Quarkspeise";
        PhoneRender.Settle();

        Assert.True(Named(phone, "NoHits").IsEffectivelyVisible);
        Assert.Empty(Named(phone, "Entries").GetVisualDescendants().OfType<PictureImage>());
    }

    // "Nummer" alone did not say which number to type (#108); the hint names the chosen tab (#148)
    // and has to fit the field in full on every one of them.
    [AvaloniaFact]
    public void The_kennzeichnungen_search_hint_names_the_chosen_tab_in_full()
    {
        var phone = new PhoneRender();
        var vm = OpenKennzeichnungen(phone);
        var search = (TextBox)Named(phone, "Search");
        Assert.Equal("In der gewählten Gruppe suchen", AutomationProperties.GetName(search));

        foreach (var group in new[] { "WarntafelGroup", "GefahrzettelGroup", "GhsGroup", "RohrleitungGroup", "GasflascheGroup", "UnNummerGroup" })
        {
            ((RadioButton)Named(phone, group)).IsChecked = true;
            PhoneRender.Settle();

            var expected = vm.SearchHint;
            Assert.Equal(expected, search.PlaceholderText);
            var hint = search.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == expected && t.IsEffectivelyVisible);
            var needed = new FormattedText(
                expected,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(hint.FontFamily, hint.FontStyle, hint.FontWeight),
                hint.FontSize,
                null).Width;
            var left = hint.TranslatePoint(default, search)?.X ?? throw new InvalidOperationException("The hint is not in the field.");
            var room = search.Bounds.Width - search.Padding.Right - search.BorderThickness.Right - left;
            Assert.True(needed <= room, $"{group}: the hint needs {needed} px, has {room}");
        }
    }

    [AvaloniaFact]
    public void The_kennzeichnungen_name_their_sources()
    {
        var phone = new PhoneRender();
        _ = OpenKennzeichnungen(phone);

        var texts = Texts(Named(phone, "SourceList"));

        Assert.All(Kennzeichenkatalog.Sources, source => Assert.Contains(source, texts));
        Assert.Contains(Kennzeichenkatalog.SourceNote, texts);
        Assert.Contains(TabelleA.Source, texts);
        Assert.Contains(TabelleA.SourceNote, texts);
    }

    private static void Tap(PhoneRender phone, Control control)
    {
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), phone.Window)
            ?? throw new InvalidOperationException($"{control.Name} is not in the window.");
        phone.Window.MouseDown(middle, MouseButton.Left);
        phone.Window.MouseUp(middle, MouseButton.Left);
        PhoneRender.Settle();
    }

    [AvaloniaFact]
    public void The_kennzeichnungen_look_up_a_un_nummer_and_a_stoff()
    {
        var phone = new PhoneRender();
        var vm = OpenKennzeichnungen(phone);
        ((RadioButton)Named(phone, "UnNummerGroup")).IsChecked = true;
        PhoneRender.Settle();
        Assert.True(Named(phone, "GroupNote").IsEffectivelyVisible);
        Assert.False(Named(phone, "ListTitle").IsEffectivelyVisible);

        ((TextBox)Named(phone, "Search")).Text = "1203";
        PhoneRender.Settle();
        var texts = VisibleTexts(phone.Window);
        Assert.True(Named(phone, "GroupNote").IsEffectivelyVisible);
        Assert.False(Named(phone, "GefahrnummerCard").IsEffectivelyVisible);
        Assert.Contains("33", texts);
        Assert.Contains("1203", texts);
        Assert.Contains("BENZIN oder OTTOKRAFTSTOFF", texts);
        Assert.Contains("Klasse 3 · Gefahrzettel 3", texts);
        phone.Capture("22-kennzeichnungen-un-nummer.png");

        vm.Query = "chlor";
        PhoneRender.Settle();
        texts = VisibleTexts(phone.Window);
        Assert.Contains("CHLOR", texts);
        Assert.Contains(vm.StoffeTitle, texts);
        phone.Capture("23-kennzeichnungen-stoff.png");

        vm.Query = "9999";
        PhoneRender.Settle();
        Assert.True(Named(phone, "NoHits").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void The_kennzeichnungen_clear_button_is_glove_sized_and_empties_the_field()
    {
        var phone = new PhoneRender();
        var vm = OpenKennzeichnungen(phone);
        vm.Query = "1005";
        PhoneRender.Settle();

        var clear = Named(phone, "ClearButton");
        Assert.True(clear.Bounds.Height >= 48, $"LÖSCHEN is {clear.Bounds.Height} high");
        Tap(phone, clear);
        Assert.Equal(string.Empty, ((TextBox)Named(phone, "Search")).Text);
    }

    private const string DemoShare = "https://cloud.ff-musterstadt.example/s/Muster1234567890";

    private static SharedDocument DemoDocument(string path, long size, int day) =>
        new(path, path[(path.LastIndexOf('/') + 1)..], size, new DateTimeOffset(2026, 11, day, 19, 0, 0, TimeSpan.Zero), "etag", new string('a', 64));

    // The ENTFERNEN of a Wehr sits in a row template, so it has no name to look it up by.
    private static Button RemoveButtonOf(PhoneRender phone) =>
        phone.Window.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "ENTFERNEN"));

    private static DokumenteViewModel OpenDokumente(PhoneRender phone)
    {
        phone.Shell.Open(DokumenteModule.HelperId);
        PhoneRender.Settle();
        return phone.Window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<DokumenteViewModel>().First();
    }

    [AvaloniaFact]
    public void The_dokumente_start_at_the_quelle_and_then_list_the_share_by_folder()
    {
        var phone = new PhoneRender();
        var vm = OpenDokumente(phone);

        Assert.True(Named(phone, "LinkField").IsEffectivelyVisible);
        Assert.DoesNotContain(phone.Window.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "ENTFERNEN"));
        phone.Capture("25-dokumente-quelle.png");

        phone.Documents.NextAdd = (link, _, _) =>
        {
            phone.Documents.Put(new ShelfWehr("muster", new ShareIndex(
                link.Text,
                "FF Musterstadt",
                new DateTimeOffset(2026, 12, 3, 13, 20, 0, TimeSpan.Zero),
                [
                    DemoDocument("Alarmplan Musterstadt.pdf", 1_258_291, 28),
                    DemoDocument("Atemschutz/Atemschutzüberwachung.pdf", 482_304, 15),
                    DemoDocument("Gefahrstoffe/Ölspur.pdf", 90_112, 2),
                ])));
            return Task.FromResult(new SyncReport(3, 0, []));
        };
        vm.LinkInput = DemoShare;
        vm.AddWehrCommand.Execute(null);
        PhoneRender.Settle();

        Assert.True(vm.IsDokumenteSelected);
        var texts = VisibleTexts(phone.Window);
        Assert.Contains("Alarmplan Musterstadt.pdf", texts);
        Assert.Contains("Atemschutz", texts);
        Assert.Contains("Gefahrstoffe", texts);
        phone.Capture("26-dokumente-themen.png");

        var folder = Assert.Single(vm.Folders, f => f.Name == "Atemschutz");
        vm.OpenFolderCommand.Execute(folder);
        PhoneRender.Settle();
        Assert.Contains("Atemschutzüberwachung.pdf", VisibleTexts(phone.Window));
        Assert.True(Named(phone, "UpButton").IsEffectivelyVisible);
        phone.Capture("27-dokumente-ordner.png");
    }

    [AvaloniaFact]
    public void The_dokumente_quelle_offers_the_qr_scanner_first_and_adds_the_scanned_wehr()
    {
        var phone = new PhoneRender();
        var vm = OpenDokumente(phone);
        ((RadioButton)Named(phone, "QuelleTab")).IsChecked = true;
        PhoneRender.Settle();

        var scan = (Button)Named(phone, "ScanButton");
        var add = (Button)Named(phone, "AddWehr");
        Assert.True(scan.IsEffectivelyVisible);
        Assert.True(scan.Bounds.Height >= 48, $"QR-CODE SCANNEN is {scan.Bounds.Height} high");
        Assert.True(scan.Bounds.Bottom <= Named(phone, "LinkField").Bounds.Top + 1, "QR-CODE SCANNEN is not above the link field");
        Assert.Contains("signal", scan.Classes);
        Assert.DoesNotContain("signal", add.Classes);
        phone.Capture("31-dokumente-scannen.png");

        phone.Documents.NextAdd = (link, _, _) =>
        {
            phone.Documents.Put(new ShelfWehr("muster", new ShareIndex(
                link.Text,
                "FF Musterstadt",
                new DateTimeOffset(2026, 12, 3, 13, 20, 0, TimeSpan.Zero),
                [DemoDocument("Alarmplan Musterstadt.pdf", 1_258_291, 28)])));
            return Task.FromResult(new SyncReport(1, 0, []));
        };
        phone.QrScanner.Result = DemoShare;
        scan.Command?.Execute(null);
        PhoneRender.Settle();

        Assert.Equal(1, phone.QrScanner.Calls);
        Assert.True(vm.IsDokumenteSelected);
        Assert.Contains("Alarmplan Musterstadt.pdf", VisibleTexts(phone.Window));
    }

    [AvaloniaFact]
    public void The_empty_dokumente_page_offers_the_qr_scanner_at_the_bottom_instead_of_aktualisieren()
    {
        var phone = new PhoneRender();
        var vm = OpenDokumente(phone);
        ((RadioButton)Named(phone, "DokumenteTab")).IsChecked = true;
        PhoneRender.Settle();

        Assert.True(vm.IsDokumenteSelected);
        Assert.True(Named(phone, "EmptyHint").IsEffectivelyVisible);
        Assert.False(Named(phone, "RefreshButton").IsEffectivelyVisible);
        var scan = (Button)Named(phone, "EmptyScanButton");
        Assert.True(scan.IsEffectivelyVisible);
        Assert.True(scan.Bounds.Height >= 48, $"QR-CODE SCANNEN is {scan.Bounds.Height} high");
        phone.Capture("32-dokumente-leer.png");
    }

    [AvaloniaFact]
    public void A_scanner_that_cannot_run_gives_way_to_its_reason_and_hinzufuegen_becomes_the_primary()
    {
        var phone = new PhoneRender();
        phone.QrScanner.Failure = new QrScannerUnavailableException("Der QR-Scanner kann die Kamera nicht öffnen. Den Link bitte von Hand eintragen.");
        var vm = OpenDokumente(phone);
        ((RadioButton)Named(phone, "QuelleTab")).IsChecked = true;
        PhoneRender.Settle();

        ((Button)Named(phone, "ScanButton")).Command?.Execute(null);
        PhoneRender.Settle();

        Assert.False(vm.CanScan);
        Assert.False(Named(phone, "ScanButton").IsEffectivelyVisible);
        Assert.True(Named(phone, "ScanUnavailableHint").IsEffectivelyVisible);
        Assert.Contains("signal", ((Button)Named(phone, "AddWehr")).Classes);
    }

    [AvaloniaFact]
    public void A_scanner_that_cannot_run_says_why_on_the_empty_dokumente_page_too()
    {
        const string why = "Der QR-Scanner kann die Kamera nicht öffnen. Den Link bitte von Hand eintragen.";
        var phone = new PhoneRender();
        phone.QrScanner.Failure = new QrScannerUnavailableException(why);
        var vm = OpenDokumente(phone);
        ((RadioButton)Named(phone, "DokumenteTab")).IsChecked = true;
        PhoneRender.Settle();
        Assert.False(Named(phone, "EmptyScanUnavailableHint").IsEffectivelyVisible);

        ((Button)Named(phone, "EmptyScanButton")).Command?.Execute(null);
        PhoneRender.Settle();
        phone.Capture("33-dokumente-leer-ohne-scanner.png");

        Assert.True(vm.IsDokumenteSelected);
        Assert.False(Named(phone, "EmptyScanButton").IsEffectivelyVisible);
        var hint = (TextBlock)Named(phone, "EmptyScanUnavailableHint");
        Assert.True(hint.IsEffectivelyVisible);
        Assert.Equal(why, hint.Text);
        Assert.True(Named(phone, "EmptyHint").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void The_dokumente_quelle_shows_the_host_the_size_and_a_way_to_remove_the_share()
    {
        var phone = new PhoneRender();
        phone.Documents.Put(new ShelfWehr("muster", new ShareIndex(
            DemoShare,
            "FF Musterstadt",
            new DateTimeOffset(2026, 12, 3, 13, 20, 0, TimeSpan.Zero),
            [DemoDocument("Alarmplan Musterstadt.pdf", 1_258_291, 28), DemoDocument("Atemschutz/Atemschutzüberwachung.pdf", 482_304, 15)])));
        var vm = OpenDokumente(phone);

        ((RadioButton)Named(phone, "QuelleTab")).IsChecked = true;
        PhoneRender.Settle();

        Assert.True(vm.IsQuelleSelected);
        Assert.Contains("Server: cloud.ff-musterstadt.example", VisibleTexts(phone.Window));
        Assert.True(RemoveButtonOf(phone).IsEffectivelyVisible);
        Assert.True(RemoveButtonOf(phone).Bounds.Height >= 48);
        phone.Capture("28-dokumente-quelle-freigabe.png");
    }

    [AvaloniaFact]
    public void Several_wehren_are_listed_side_by_side_and_each_can_be_removed()
    {
        var phone = new PhoneRender();
        phone.Documents.Put(new ShelfWehr("muster", new ShareIndex(
            DemoShare,
            "FF Musterstadt",
            new DateTimeOffset(2026, 12, 3, 13, 20, 0, TimeSpan.Zero),
            [DemoDocument("Alarmplan Musterstadt.pdf", 1_258_291, 28), DemoDocument("Atemschutz/Atemschutzüberwachung.pdf", 482_304, 15)])));
        phone.Documents.Put(new ShelfWehr("beispiel", new ShareIndex(
            "https://cloud.example.org/s/AbCdEfGhIjKlMnO",
            "FF Beispieldorf",
            new DateTimeOffset(2026, 12, 2, 18, 5, 0, TimeSpan.Zero),
            [DemoDocument("Gefahrstoffe/Ölspur.pdf", 90_112, 2)])));
        var vm = OpenDokumente(phone);

        var texts = VisibleTexts(phone.Window);
        Assert.Contains("FF Musterstadt", texts);
        Assert.Contains("FF Beispieldorf", texts);
        foreach (var button in Named(phone, "WehrRows").GetVisualDescendants().OfType<Button>())
        {
            Assert.True(button.Bounds.Height >= 48, $"A Wehr row is {button.Bounds.Height} high");
        }

        phone.Capture("29-dokumente-wehren.png");

        ((RadioButton)Named(phone, "QuelleTab")).IsChecked = true;
        PhoneRender.Settle();

        Assert.True(vm.IsQuelleSelected);
        var removeButtons = phone.Window.GetVisualDescendants().OfType<Button>().Where(b => Equals(b.Content, "ENTFERNEN")).ToList();
        Assert.Equal(2, removeButtons.Count);
        Assert.All(removeButtons, b => Assert.True(b.Bounds.Height >= 48, $"ENTFERNEN is {b.Bounds.Height} high"));
        Assert.Contains("Server: cloud.example.org", VisibleTexts(phone.Window));
        Assert.True(Named(phone, "AddWehr").Bounds.Height >= 48);
        phone.Capture("30-dokumente-quelle-wehren.png");
    }

    [AvaloniaFact]
    public void At_five_wehren_the_quelle_says_to_remove_one_instead_of_offering_the_field()
    {
        var phone = new PhoneRender();
        for (var i = 1; i <= 5; i++)
        {
            phone.Documents.Put(new ShelfWehr("w" + i, new ShareIndex(
                DemoShare + i,
                "FF Wehr " + i,
                new DateTimeOffset(2026, 12, 3, 13, 20, 0, TimeSpan.Zero),
                [DemoDocument("Alarmplan.pdf", 90_112, 2)])));
        }

        OpenDokumente(phone);
        ((RadioButton)Named(phone, "QuelleTab")).IsChecked = true;
        PhoneRender.Settle();

        Assert.False(Named(phone, "LinkField").IsEffectivelyVisible);
        Assert.False(Named(phone, "AddWehr").IsEffectivelyVisible);
        Assert.True(Named(phone, "CapHint").IsEffectivelyVisible);
        Assert.Contains("Höchstens 5 Wehren. Zum Wechseln eine entfernen.", VisibleTexts(phone.Window));
    }

    // Five Wehren failing at once, each with a long name and message, at double font size: the status
    // scrolls in a bounded box, so the list keeps its room and AKTUALISIEREN stays on screen.
    [AvaloniaFact]
    public void A_long_status_leaves_the_list_and_aktualisieren_on_screen()
    {
        var phone = new PhoneRender();
        phone.Shell.TextSize.SystemScale = 2.0;
        phone.Documents.Put(new ShelfWehr("muster", new ShareIndex(
            DemoShare,
            "FF Musterstadt",
            new DateTimeOffset(2026, 12, 3, 13, 20, 0, TimeSpan.Zero),
            [DemoDocument("Alarmplan Musterstadt.pdf", 1_258_291, 28)])));
        var vm = OpenDokumente(phone);
        var failed = Enumerable.Range(1, 5)
            .Select(i => new ShelfFailure(
                $"Freiwillige Feuerwehr Musterstadt-Nord Löschzug {i}",
                "Keine Verbindung zum Server. Internetverbindung prüfen. Die vorhandenen Dokumente bleiben erhalten."))
            .ToList();
        phone.Documents.NextSyncAll = (_, _) => Task.FromResult(new ShelfSyncReport(0, 0, [], failed));

        vm.SyncCommand.Execute(null);
        PhoneRender.SettleUntil(() => !vm.IsSyncing);
        PhoneRender.Settle();

        Assert.True(vm.IsError);
        var refresh = Named(phone, "RefreshButton");
        var bottom = refresh.TranslatePoint(new Point(0, refresh.Bounds.Height), phone.Window);
        Assert.NotNull(bottom);
        Assert.True(bottom.Value.Y <= phone.Window.Bounds.Height, $"AKTUALISIEREN ends at {bottom.Value.Y}, below the screen ({phone.Window.Bounds.Height})");
        Assert.True(Named(phone, "DokumenteScroller").Bounds.Height >= 96, $"The list keeps {Named(phone, "DokumenteScroller").Bounds.Height}");
    }

    [AvaloniaFact]
    public void Every_dokumente_control_is_glove_sized()
    {
        var phone = new PhoneRender();
        phone.Documents.Put(new ShelfWehr("muster", new ShareIndex(
            DemoShare,
            "FF Musterstadt",
            new DateTimeOffset(2026, 12, 3, 13, 20, 0, TimeSpan.Zero),
            [DemoDocument("Alarmplan Musterstadt.pdf", 1_258_291, 28), DemoDocument("Atemschutz/Atemschutzüberwachung.pdf", 482_304, 15)])));
        var vm = OpenDokumente(phone);
        vm.OpenFolderCommand.Execute(Assert.Single(vm.Folders));
        PhoneRender.Settle();
        Assert.True(Named(phone, "UpButton").IsEffectivelyVisible);

        foreach (var name in new[] { "DokumenteTab", "QuelleTab", "RefreshButton" })
        {
            var control = Named(phone, name);
            Assert.True(control.Bounds.Height >= 48, $"{name} is {control.Bounds.Height} high");
        }

        foreach (var button in Named(phone, "DokumenteScroller").GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible))
        {
            Assert.True(button.Bounds.Height >= 48, $"A Dokumente row is {button.Bounds.Height} high");
        }
    }
}
