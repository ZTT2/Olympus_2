using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using SkiaSharp;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The walkthrough editor in the test designer (Stage C step 2, C2.4): the real <see cref="EditTestScreen"/> (its Walkthrough tab,
/// for the tests that draw the preview too) or <see cref="WalkthroughEditorPane"/> alone is drawn in a headless window with two
/// steps (one with a stored step image) and a manufacturer note, and the editor's keys, toast path and preview are exercised.
/// </summary>
public sealed class WalkthroughEditorPaneTests : IDisposable
{
    private const string FirstStepText = "Open the access panel.";
    private const string SecondStepText = "Take the reading.";

    // Each test uses its own image folder under the throw-away test Assets folder.
    private readonly string _subfolder = "TestSuites/images-pane-" + Guid.NewGuid().ToString("N");
    private readonly ContentImageStore _store;
    private int _edits;
    private readonly SuiteManager _suites = new();
    private readonly List<string> _sharedImages = new();

    public WalkthroughEditorPaneTests() => _store = new ContentImageStore(_subfolder);

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        var folder = Path.Combine(GlobalConfig.assetsRoot, _subfolder.Replace('/', Path.DirectorySeparatorChar));
        // A background picture write may still hold a file for a moment; the folder is under the throw-away test Assets root anyway.
        // The forms read their picture files on the thread pool; a read still in flight holds the file, so let go of the forms and wait for the
        // reads (pure pool work, no UI hop) before the folder is deleted. (This was the cause of an intermittent "file in use" failure here.)
        foreach (var editor in _editors)
        {
            editor.Dispose();
            editor.PoolReads.Wait(TimeSpan.FromSeconds(10));
        }
        foreach (var stored in _sharedImages)
        {
            var file = Path.Combine(GlobalConfig.assetsRoot, stored.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(file)) File.Delete(file);
        }
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(30, 90, 160));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    private static List<Units> SomeUnits() => new()
    {
        new Units { Make = "Siemens", Model = "Somatom", Modality = Modalities.CT },
        new Units { Make = "GE", Model = "Revolution", Modality = Modalities.CT },
        new Units { Make = "Siemens", Model = "Somatom", Modality = Modalities.CT }
    };

    /// <summary>A test with two steps (the first with a stored step image and a caption) and a manufacturer note for any Siemens model.</summary>
    private async Task<SuiteTest> TestWithTwoStepsAsync()
    {
        var stored = await _store.AddAsync(Png(40, 30), TestContext.Current.CancellationToken);
        Assert.NotNull(stored);
        var test = new SuiteTest { Id = "walkHvl", Name = "Half-value layer", Section = "Beam quality", Criteria = "2.5 mm Al or more" };
        test.Walkthrough.Purpose = "Check the beam quality.";
        test.Walkthrough.Steps = new List<WalkthroughStep>
        {
            new() { Text = FirstStepText, Image = stored, Caption = "The panel" },
            new() { Text = SecondStepText }
        };
        test.Walkthrough.ManufacturerNotes = new List<ManufacturerNote> { new() { Make = "Siemens", Note = "Use the service key." } };
        return test;
    }

    private readonly List<TestEditorViewModel> _editors = new();

    private TestEditorViewModel EditorFor(SuiteTest test, TestEditorContext? context = null)
    {
        var editor = new TestEditorViewModel(test, () => _edits++, null, context ?? new TestEditorContext
        {
            ImageStore = _store,
            Modality = Modalities.CT,
            UnitSource = SomeUnits
        });
        _editors.Add(editor);
        return editor;
    }

    private static Window ShowIn(Control pane, double width = 1400)
    {
        var window = new Window { Width = width, Height = 1600, Content = pane };
        window.Show();
        Settle(window);
        return window;
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static List<ListBoxItem> Cards(Visual pane) =>
        Named<ListBox>(pane, "StepList").GetVisualDescendants().OfType<ListBoxItem>().ToList();

    private static List<string?> VisibleTexts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    private static List<string?> VisibleButtons(Visual root) =>
        root.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(LabelOf).ToList();

    private static void PressKey(Control target, Key key, KeyModifiers modifiers, out KeyEventArgs args)
    {
        args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = target };
        target.RaiseEvent(args);
    }

    /// <summary>Stores a picture in the draft editor's image folder (<c>TestSuites/images</c>) and returns its stored path.</summary>
    private async Task<string> StoreInDraftImageFolderAsync(byte[] png)
    {
        var stored = await new ContentImageStore("TestSuites/images").AddAsync(png, TestContext.Current.CancellationToken);
        Assert.NotNull(stored);
        _sharedImages.Add(stored!);
        return stored!;
    }

    /// <summary>The text of a button: its string content, the label of its icon-and-label content, or its tooltip (an icon-only button).</summary>
    private static string? LabelOf(Button b) =>
        b.Content as string
        ?? (b.Content as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text
        ?? ToolTip.GetTip(b) as string;

    /// <summary>Selects a main tab of the Edit Test screen (0 Definition, 1 Walkthrough, 2 Preview): its controls are drawn only while it is selected.</summary>
    private static void ShowMainTab(Visual screen, Window window, int main)
    {
        Named<TabControl>(screen, "EditTestTabs").SelectedIndex = main;
        Settle(window);
    }

    /// <summary>Selects the Walkthrough tab of the Edit Test screen and one of its sub-tabs (0 Overview, 1 Steps).</summary>
    private static void ShowWalkthroughTab(Visual screen, Window window, int sub = 1)
    {
        ShowMainTab(screen, window, 1);
        ShowSubTab(screen, window, sub);
    }

    /// <summary>Selects the Overview (0) or Steps (1) sub-tab of a walkthrough editor.</summary>
    private static void ShowSubTab(Visual walkthrough, Window window, int sub)
    {
        Named<TabControl>(walkthrough, "WalkthroughTabs").SelectedIndex = sub;
        Settle(window);
    }

    /// <summary>
    /// Opens the test on the real Edit Test screen of a draft suite and returns the page; the test's editor is <c>page.ActiveEditor</c>.
    /// Signs in as the seeded Admin, adds one Siemens Somatom and one GE Revolution (the preview's unit picker lists them) and adds the
    /// test to the draft. The calling test holds the database.
    /// </summary>
    private async Task<TestSuitesViewModel> OpenTestOnEditScreenAsync(TestDatabase db, SuiteTest test)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        EquipmentManager.AddSite(new Sites
        {
            Name = "Walkthrough Hospital", FacilityName = "Walkthrough Health", AddressLine1 = "1 Main St", City = "Anchorage",
            State = "Alaska", ZIP = "99501", Shortcode = "WH"
        });
        var site = EquipmentManager.GetSites().Single(s => s.Name == "Walkthrough Hospital");
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "Siemens", Model = "Somatom", SerialNumber = "SN-WT-1", Room = "1", Department = "Radiology" });
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "SN-WT-2", Room = "2", Department = "Radiology" });

        var suite = _suites.GetSuiteByModality("CT")!;
        var draft = _suites.CreateDraft(suite.Id, null);
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == draft.Id);
        page.AddSuggestedTest(page.Draft!, test);
        await page.OpenSuiteCommand.ExecuteAsync(null);
        page.LeaveChooser = _ => Task.FromResult(LeaveChoice.Save);
        await page.OpenTestCommand.ExecuteAsync(page.Draft!.Definition.Find(test.Id));
        _editors.Add(page.ActiveEditor!);
        return page;
    }

    // ------------------------------------------------------------------ the drawn editor

    [AvaloniaFact]
    public async Task The_walkthrough_group_draws_the_step_cards_the_picture_and_the_preview()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var source = await TestWithTwoStepsAsync();
        // The draft's editor reads pictures from the TestSuites/images store, which resolves only its own folder: the picture goes there.
        source.Walkthrough.Steps[0].Image = await StoreInDraftImageFolderAsync(Png(41, 31));
        var page = await OpenTestOnEditScreenAsync(db, source);
        var vm = page.ActiveEditor!;
        var test = vm.Test;
        await vm.WalkthroughPreview!.LoadImagesAsync();
        var pane = new EditTestScreen { DataContext = page };
        var window = ShowIn(pane);
        ShowWalkthroughTab(pane, window);
        await vm.Walkthrough.Steps[0].LoadImageBytesAsync();
        Settle(window);
        try
        {
            // The Walkthrough tab and its Steps sub-tab are drawn when selected.
            Assert.True(Named<WalkthroughEditorPane>(pane, "WalkthroughEditor").Bounds.Height > 0);

            // The editor is not squashed: both step cards draw with room for their text box and buttons.
            var cards = Cards(pane);
            Assert.Equal(2, cards.Count);
            Assert.All(cards, c => Assert.True(c.Bounds.Height > 100 && c.Bounds.Width > 300, $"card bounds {c.Bounds}"));
            Assert.True(cards[1].Bounds.Top > cards[0].Bounds.Bottom - 1, "the cards are stacked, not overlapping");
            Assert.Equal(new[] { 1, 2 }, cards.Select(c => ((WalkthroughStepViewModel)c.DataContext!).Number).ToArray());
            Assert.Contains(FirstStepText, cards[0].GetVisualDescendants().OfType<TextBox>().Select(t => t.Text));
            Assert.Contains(SecondStepText, cards[1].GetVisualDescendants().OfType<TextBox>().Select(t => t.Text));

            // The step image draws on the first card only; the second card offers Add Picture….
            var picture = cards[0].GetVisualDescendants().OfType<Image>().Single();
            Assert.NotNull(picture.Source);
            Assert.True(picture.IsEffectivelyVisible && picture.Bounds.Width > 0 && picture.Bounds.Height > 0, $"picture bounds {picture.Bounds}");
            Assert.False(cards[1].GetVisualDescendants().OfType<Image>().Single().IsEffectivelyVisible);
            Assert.DoesNotContain("Image missing", VisibleTexts(cards[0]));
            Assert.Contains("Replace Picture", VisibleButtons(cards[0]));
            Assert.Contains("Remove Picture", VisibleButtons(cards[0]));
            Assert.DoesNotContain("Add Picture…", VisibleButtons(cards[0]));
            Assert.Contains("Add Picture…", VisibleButtons(cards[1]));
            Assert.DoesNotContain("Replace Picture", VisibleButtons(cards[1]));
            foreach (var card in cards)
                Assert.All(new[] { "Duplicate", "Move Up", "Move Down", "Remove" }, name => Assert.Contains(name, VisibleButtons(card)));

            // The caption box shows only for a step that has a picture.
            bool CaptionShown(Visual card) => card.GetVisualDescendants().OfType<TextBox>()
                .Single(t => t.PlaceholderText == "Caption for the picture").IsEffectivelyVisible;
            Assert.True(CaptionShown(cards[0]));
            Assert.False(CaptionShown(cards[1]));

            // The other lists and their buttons.
            Assert.Equal("Add Step", LabelOf(Named<Button>(pane, "AddStepButton")));
            Assert.Equal("Add Step", LabelOf(Named<Button>(pane, "AddStepBottomButton")));
            ShowSubTab(pane, window, 0);
            Assert.Equal("Add Equipment", LabelOf(Named<Button>(pane, "AddEquipmentButton")));
            Assert.Equal("Add Note", LabelOf(Named<Button>(pane, "AddNoteButton")));
            Assert.Equal("Add Manufacturer Note", LabelOf(Named<Button>(pane, "AddManufacturerNoteButton")));
            Assert.Equal("Check the beam quality.", Named<TextBox>(pane, "PurposeBox").Text);
            var noteRows = Named<ItemsControl>(pane, "ManufacturerNoteList");
            Assert.Equal(2, noteRows.GetVisualDescendants().OfType<ComboBox>().Count(a => a.IsEffectivelyVisible && a.Bounds.Width > 0));
            Assert.Contains("Use the service key.", noteRows.GetVisualDescendants().OfType<TextBox>().Select(t => t.Text));

            ShowMainTab(pane, window, 2);
            // The preview is the testing dialog's own entry: numbered steps, the picture, and the notes for "No unit" under "Other manufacturers".
            var entry = pane.GetVisualDescendants().OfType<WalkthroughEntryView>().Single();
            Assert.True(entry.IsEffectivelyVisible && entry.Bounds.Height > 0, $"preview bounds {entry.Bounds}");
            var texts = VisibleTexts(entry);
            Assert.Contains("1.", texts);
            Assert.Contains("2.", texts);
            Assert.Contains(FirstStepText, texts);
            Assert.Contains(SecondStepText, texts);
            Assert.Contains("Half-value layer", texts);
            Assert.Contains("Other manufacturers", texts);
            Assert.Contains("Siemens (all models): Use the service key.", texts);
            Assert.Contains(entry.GetVisualDescendants().OfType<Image>(), i => i.IsEffectivelyVisible && i.Source != null && i.Bounds.Width > 0);

            // The unit picker offers "No unit" and each make and model; choosing a Siemens unit moves its note under "For this unit".
            var unitBox = Named<ComboBox>(pane, "PreviewUnitBox");
            Assert.Equal(3, unitBox.ItemCount);
            Assert.Equal(WalkthroughPreviewUnit.NoUnit, unitBox.SelectedItem);
            vm.SelectedPreviewUnit = vm.PreviewUnits.Single(u => u.Make == "Siemens");
            Settle(window);
            var forUnit = pane.GetVisualDescendants().OfType<WalkthroughEntryView>().Single();
            Assert.Contains("FOR THIS UNIT (SIEMENS SOMATOM)", VisibleTexts(forUnit));
            Assert.DoesNotContain("Other manufacturers", VisibleTexts(forUnit));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Add_Step_adds_a_card_that_draws_and_the_preview_follows()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var source = await TestWithTwoStepsAsync();
        var page = await OpenTestOnEditScreenAsync(db, source);
        var vm = page.ActiveEditor!;
        var test = vm.Test;
        var draft = page.Draft!;
        var pane = new EditTestScreen { DataContext = page };
        var window = ShowIn(pane);
        ShowWalkthroughTab(pane, window);
        try
        {
            Named<Button>(pane, "AddStepButton").Command!.Execute(null);
            Settle(window);

            var cards = Cards(pane);
            Assert.Equal(3, cards.Count);
            Assert.True(cards[2].Bounds.Height > 100, $"new card bounds {cards[2].Bounds}");
            Assert.Equal(3, test.Walkthrough.Steps.Count);
            // The step edit reaches the draft's undo stack (the editor reports its change to the draft, not to a plain callback).
            Assert.True(draft.CanUndo);
            Assert.Equal("Walkthrough", vm.LastEditedField);
            Assert.Equal(3, vm.WalkthroughPreview!.Steps.Count);
            Assert.False(cards[2].GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText == "Caption for the picture").IsEffectivelyVisible);
            ShowMainTab(pane, window, 2);
            Assert.Contains("3.", VisibleTexts(pane.GetVisualDescendants().OfType<WalkthroughEntryView>().Single()));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Fit_To_Tablet_Width_sets_the_preview_to_768_pixels()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var page = await OpenTestOnEditScreenAsync(db, await TestWithTwoStepsAsync());
        var vm = page.ActiveEditor!;
        var pane = new EditTestScreen { DataContext = page };
        var window = ShowIn(pane);
        ShowMainTab(pane, window, 2);
        try
        {
            var frame = Named<Border>(pane, "WalkthroughPreviewFrame");
            Assert.True(double.IsNaN(vm.PreviewWidth));
            Assert.True(frame.Bounds.Width > 768, $"the preview is as wide as the form, got {frame.Bounds.Width}");

            var toggle = Named<CheckBox>(pane, "FitToTabletWidthBox");
            Assert.Equal("Fit To Tablet Width", toggle.Content);
            toggle.IsChecked = true;
            Settle(window);

            Assert.True(vm.FitToTabletWidth);
            Assert.Equal(768, vm.PreviewWidth);
            Assert.Equal(768, frame.Width);
            Assert.Equal(768, frame.Bounds.Width);

            toggle.IsChecked = false;
            Settle(window);

            Assert.False(vm.FitToTabletWidth);
            Assert.True(double.IsNaN(frame.Width));
        }
        finally
        {
            window.Close();
        }
    }

    // ------------------------------------------------------------------ keys, pictures and the toast

    [AvaloniaFact]
    public async Task Alt_Down_and_Alt_Up_move_the_step_of_the_focused_card()
    {
        var test = await TestWithTwoStepsAsync();
        var vm = EditorFor(test);
        var pane = new WalkthroughEditorPane { DataContext = vm.Walkthrough };
        var window = ShowIn(pane);
        ShowSubTab(pane, window, 1);
        try
        {
            var firstStep = vm.Walkthrough.Steps[0];
            var box = Cards(pane)[0].GetVisualDescendants().OfType<TextBox>().First();

            PressKey(box, Key.Down, KeyModifiers.Alt, out var down);
            Settle(window);

            Assert.True(down.Handled);
            Assert.Equal(new[] { SecondStepText, FirstStepText }, test.Walkthrough.Steps.Select(s => s.Text).ToArray());
            Assert.Equal(new[] { 1, 2 }, vm.Walkthrough.Steps.Select(s => s.Number).ToArray());
            Assert.Equal("Walkthrough", vm.LastEditedField);
            Assert.Equal(SecondStepText, vm.WalkthroughPreview!.Steps[0].Text);
            Assert.Equal(SecondStepText, ((WalkthroughStepViewModel)Cards(pane)[0].DataContext!).Text);

            // Alt+Up from the moved step's own card puts it back.
            var movedBox = Cards(pane).Single(c => ReferenceEquals(c.DataContext, firstStep)).GetVisualDescendants().OfType<TextBox>().First();
            PressKey(movedBox, Key.Up, KeyModifiers.Alt, out var up);
            Settle(window);

            Assert.True(up.Handled);
            Assert.Equal(new[] { FirstStepText, SecondStepText }, test.Walkthrough.Steps.Select(s => s.Text).ToArray());

            // Alt+Down on the last card has nowhere to go and changes nothing.
            var lastBox = Cards(pane)[1].GetVisualDescendants().OfType<TextBox>().First();
            PressKey(lastBox, Key.Down, KeyModifiers.Alt, out _);
            Assert.Equal(new[] { FirstStepText, SecondStepText }, test.Walkthrough.Steps.Select(s => s.Text).ToArray());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Alt_arrows_outside_the_step_list_do_not_move_a_step()
    {
        var test = await TestWithTwoStepsAsync();
        var vm = EditorFor(test);
        var pane = new WalkthroughEditorPane { DataContext = vm.Walkthrough };
        var window = ShowIn(pane);
        ShowSubTab(pane, window, 1);
        try
        {
            PressKey(Named<Button>(pane, "AddStepButton"), Key.Down, KeyModifiers.Alt, out var args);

            // (A ScrollViewer around the pane may mark the key handled to scroll; what matters is that no step moved.)
            Assert.Equal(new[] { FirstStepText, SecondStepText }, test.Walkthrough.Steps.Select(s => s.Text).ToArray());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_refused_picture_shows_a_notice_and_changes_nothing_and_nobody_listening_does_not_throw()
    {
        var test = await TestWithTwoStepsAsync();
        var vm = EditorFor(test);
        var pane = new WalkthroughEditorPane { DataContext = vm.Walkthrough };
        var window = ShowIn(pane);
        var notices = new List<(string Title, string Message)>();
        Action<string, string> listener = (title, message) => notices.Add((title, message));
        try
        {
            var step = vm.Walkthrough.Steps[1];
            await step.SetImageFromBytesAsync(new byte[] { 1, 2, 3 }, TestContext.Current.CancellationToken);   // nobody listens: no throw
            Assert.Empty(notices);

            UserNotices.Raised += listener;
            await step.SetImageFromBytesAsync(new byte[] { 1, 2, 3 }, TestContext.Current.CancellationToken);
            Settle(window);

            var notice = Assert.Single(notices);
            Assert.Equal("Picture not added", notice.Title);
            Assert.Equal(WalkthroughStepViewModel.ImageRejectedMessage, notice.Message);
            Assert.False(step.HasImage);
            Assert.Null(test.Walkthrough.Steps[1].Image);
        }
        finally
        {
            UserNotices.Raised -= listener;
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_picture_file_dropped_between_cards_adds_a_step_and_a_refused_one_adds_none()
    {
        var test = await TestWithTwoStepsAsync();
        var vm = EditorFor(test);
        var pane = new WalkthroughEditorPane { DataContext = vm.Walkthrough };
        var notices = new List<string>();
        Action<string, string> listener = (_, message) => notices.Add(message);
        UserNotices.Raised += listener;
        try
        {
            var added = await pane.AddStepWithPictureAsync(1, Png(20, 10));

            Assert.NotNull(added);
            Assert.Equal(3, vm.Walkthrough.Steps.Count);
            Assert.Same(added, vm.Walkthrough.Steps[1]);
            Assert.True(added!.HasImage);
            Assert.NotNull(test.Walkthrough.Steps[1].Image);
            Assert.Equal(new[] { 1, 2, 3 }, vm.Walkthrough.Steps.Select(s => s.Number).ToArray());
            Assert.Empty(notices);

            var refused = await pane.AddStepWithPictureAsync(0, new byte[] { 1, 2, 3 });

            Assert.Null(refused);
            Assert.Equal(3, vm.Walkthrough.Steps.Count);
            Assert.Equal(3, test.Walkthrough.Steps.Count);
            Assert.Single(notices);
        }
        finally
        {
            UserNotices.Raised -= listener;
        }
    }

    [AvaloniaTheory]
    [InlineData("shot.png", true)]
    [InlineData("shot.JPG", true)]
    [InlineData("shot.jpeg", true)]
    [InlineData("shot.bmp", true)]
    [InlineData("shot.webp", true)]
    [InlineData("notes.txt", false)]
    [InlineData("manual.pdf", false)]
    [InlineData("noextension", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_picture_files_are_taken_for_a_drop_or_a_paste(string? name, bool expected) =>
        Assert.Equal(expected, WalkthroughEditorPane.IsImageFileName(name));

    // ------------------------------------------------------------------ the form's walkthrough

    [AvaloniaFact]
    public async Task The_preview_is_rebuilt_after_an_edit_and_when_the_unit_changes()
    {
        var test = await TestWithTwoStepsAsync();
        var vm = EditorFor(test);
        var first = vm.WalkthroughPreview!;
        Assert.Equal(new[] { 1, 2 }, first.Steps.Select(s => s.Number).ToArray());
        Assert.False(first.CanGoBack);
        Assert.Equal(WalkthroughPreviewUnit.NoUnit, vm.SelectedPreviewUnit);
        Assert.False(first.HasUnitNotes);
        Assert.True(first.HasOtherNotes);   // "No unit": every manufacturer note is under "Other manufacturers"

        vm.Walkthrough.Steps[1].Text = "Changed.";

        Assert.NotSame(first, vm.WalkthroughPreview);
        Assert.Equal("Changed.", vm.WalkthroughPreview!.Steps[1].Text);
        Assert.Equal("Walkthrough", vm.LastEditedField);

        var second = vm.WalkthroughPreview;
        vm.SelectedPreviewUnit = vm.PreviewUnits.Single(u => u.Make == "Siemens");

        Assert.NotSame(second, vm.WalkthroughPreview);
        Assert.True(vm.WalkthroughPreview!.HasUnitNotes);
        Assert.False(vm.WalkthroughPreview.HasOtherNotes);

        vm.SelectedPreviewUnit = vm.PreviewUnits.Single(u => u.Make == "GE");
        Assert.False(vm.WalkthroughPreview!.HasUnitNotes);
        Assert.True(vm.WalkthroughPreview.HasOtherNotes);
    }

    [AvaloniaFact]
    public async Task Make_and_model_suggestions_come_from_the_units_of_the_modality_and_the_override_layers()
    {
        var test = await TestWithTwoStepsAsync();
        var definition = new SuiteDefinition { Tests = { test } };
        definition.Overrides.Add(new OverrideLayer { Make = "Philips", Model = "Brilliance" });
        definition.Overrides.Add(new OverrideLayer { Make = "Siemens", Model = "Definition" });
        var vm = EditorFor(test, new TestEditorContext { ImageStore = _store, Modality = Modalities.CT, UnitSource = SomeUnits, Definition = definition });

        vm.Walkthrough.AddManufacturerNoteCommand.Execute(null);
        var row = vm.Walkthrough.ManufacturerNotes[^1];
        Assert.Equal(new[] { "GE", "Philips", "Siemens" }, row.MakeSuggestions.ToArray());
        Assert.Equal(new[] { ManufacturerNoteRowViewModel.AllModelsText }, row.ModelSuggestions.ToArray());

        row.Make = "Siemens";
        Assert.Equal(new[] { ManufacturerNoteRowViewModel.AllModelsText, "Definition", "Somatom" }, row.ModelSuggestions.ToArray());

        Assert.Equal(new[] { "No unit", "GE Revolution", "Philips Brilliance", "Siemens Definition", "Siemens Somatom" },
            vm.PreviewUnits.Select(u => u.Label).ToArray());
    }

    [AvaloniaFact]
    public async Task Suggestions_given_by_the_page_are_used_as_they_are()
    {
        var vm = EditorFor(await TestWithTwoStepsAsync(), new TestEditorContext
        {
            ImageStore = _store,
            KnownMakes = new[] { "Hologic" },
            ModelsForMake = make => make == "Hologic" ? new[] { "Selenia" } : Array.Empty<string>(),
            UnitSource = () => throw new InvalidOperationException("The units must not be listed when the page supplies the suggestions.")
        });

        vm.Walkthrough.AddManufacturerNoteCommand.Execute(null);
        var row = vm.Walkthrough.ManufacturerNotes[^1];
        row.Make = "Hologic";

        Assert.Equal(new[] { "Hologic" }, row.MakeSuggestions.ToArray());
        Assert.Equal(new[] { ManufacturerNoteRowViewModel.AllModelsText, "Selenia" }, row.ModelSuggestions.ToArray());
    }

    [AvaloniaFact]
    public async Task A_form_with_no_unit_source_and_no_database_still_opens_with_empty_suggestions()
    {
        var test = await TestWithTwoStepsAsync();
        var vm = new TestEditorViewModel(test, () => _edits++);

        Assert.NotNull(vm.Walkthrough);
        Assert.Equal(2, vm.Walkthrough.Steps.Count);
        Assert.NotNull(vm.WalkthroughPreview);
        Assert.Equal(new[] { WalkthroughPreviewUnit.NoUnit }, vm.PreviewUnits.ToArray());   // no modality: there are no units to list
        Assert.Empty(vm.Walkthrough.ManufacturerNotes[0].MakeSuggestions);
    }
}
