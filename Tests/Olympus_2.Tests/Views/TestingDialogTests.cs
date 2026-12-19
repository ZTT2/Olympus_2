using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The testing dialog's footer, Data menu and keys (UI redesign step 3.4): Esc closes through the question about
///     unsaved changes, the footer has one Primary button, every action is still reachable, and Enter in a reading never
///     runs the Primary action.
/// </summary>
public class TestingDialogTests
{
    private static SuiteAssignment Assignment()
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "t", Name = "Test", Section = "Section", Formula = "{x}", ResultUnit = "mGy", Decimals = 2,
                    Limits = new SuiteLimits { Min = "0", Max = "100" },
                    Inputs = { new SuiteInput { Id = "x", Label = "Output" } }
                }
            }
        };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static TestSessionEditorViewModel Open(Sites site, Units unit, TestSession session, bool readOnly = false) =>
        new(new DialogManager(), site, unit, Assignment().Resolved!, session, readOnly);

    private static TestSessionEditorViewModel OpenNew(Sites site, Units unit) =>
        Open(site, unit, TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 3, 1), "Physicist", Assignment()));

    private static TestSession Stored(Units unit, bool signed)
    {
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 3, 1), "Physicist", Assignment());
        session.Status = TestSession.Complete;
        session.Results.Clear();
        session.Results.Add(new TestResult
        {
            TestId = "t", TestName = "Test", Section = "Section", Method = "formula", ResultValue = 5,
            ResultUnit = "mGy", Decimals = 2, Status = TestStatus.Pass, Inputs = { ["x"] = "5" }
        });
        TestManager.SaveSession(session);
        if (signed) TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        return TestManager.GetSession(session.Id!.Value)!;
    }

    private static ReadingViewModel Reading(TestSessionEditorViewModel editor) => editor.Tests.Single().Inputs.Single().Readings[0];

    private static (TestSessionEditorView View, Window Window) Show(TestSessionEditorViewModel editor)
    {
        var view = new TestSessionEditorView { DataContext = editor };
        var window = TestWindows.Show(view, 1400, 1000);
        return (view, window);
    }

    private static TextBox ReadingBox(TestSessionEditorView view) =>
        view.GetVisualDescendants().OfType<TestEntryCard>().SelectMany(c => c.GetVisualDescendants().OfType<TextBox>())
            .First(t => t.Classes.Contains("Reading") && t.IsEffectivelyVisible);

    private static void Press(Window window, Control focus, PhysicalKey key)
    {
        focus.Focus();
        Dispatcher.UIThread.RunJobs();
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The visible Primary buttons of the footer row.</summary>
    private static List<Button> FooterPrimaries(TestSessionEditorView view) =>
        view.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "FooterRow")
            .GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("Primary") && b.IsEffectivelyVisible).ToList();

    private static bool HasText(Button button, string text) =>
        button.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text);

    [AvaloniaFact]
    public void Esc_with_unsaved_changes_asks_first_and_does_not_close()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var (view, window) = Show(editor);
            try
            {
                Reading(editor).Value = "5";
                Dispatcher.UIThread.RunJobs();
                Assert.True(editor.HasUnsavedChanges);

                Press(window, ReadingBox(view), PhysicalKey.Escape);

                Assert.True(editor.IsConfirmingClose);
                Assert.False(editor.IsClosed);
                Assert.Null(editor.Result);
                editor.KeepEditing();
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void Esc_without_changes_closes()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var (view, window) = Show(editor);
            try
            {
                Assert.False(editor.HasUnsavedChanges);

                Press(window, ReadingBox(view), PhysicalKey.Escape);

                Assert.True(editor.IsClosed);
                Assert.False(editor.IsConfirmingClose);
                Assert.Null(editor.Result);
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void Esc_and_the_header_close_button_run_the_Close_command()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var (view, window) = Show(editor);
            try
            {
                Assert.Same(editor.CancelCommand, DialogKeys.GetCancelCommand(view));
                var header = Assert.Single(view.GetVisualDescendants().OfType<DialogHeader>());
                Assert.Same(editor.CancelCommand, header.CloseCommand);
                var footer = Assert.Single(view.GetVisualDescendants().OfType<DialogFooter>());
                Assert.Same(editor.CancelCommand, footer.CancelCommand);
                Assert.Equal("Close", footer.CancelText);
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void The_footer_has_exactly_one_Primary_button_chosen_by_the_session_state()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            // A new or draft session: Complete.
            var draft = OpenNew(site, unit);
            var (view, window) = Show(draft);
            try
            {
                var primary = Assert.Single(FooterPrimaries(view));
                Assert.Same(draft.FinishCommand, primary.Command);
                Assert.True(HasText(primary, "Complete"));
            }
            finally { window.Close(); }

            // A signed session being amended: Save Amendment (the same command).
            var signed = Open(site, unit, Stored(unit, signed: true));
            Assert.True(signed.IsSigned);
            (view, window) = Show(signed);
            try
            {
                var primary = Assert.Single(FooterPrimaries(view));
                Assert.Same(signed.FinishCommand, primary.Command);
                Assert.True(HasText(primary, "Save Amendment"));
            }
            finally { window.Close(); }

            // A read-only view: no Primary, only Close.
            var readOnly = Open(site, unit, Stored(unit, signed: false), readOnly: true);
            (view, window) = Show(readOnly);
            try
            {
                Assert.Empty(FooterPrimaries(view));
                // The footer never has a PrimaryCommand: DialogKeys would run it on Enter.
                Assert.Null(Assert.Single(view.GetVisualDescendants().OfType<DialogFooter>()).PrimaryCommand);
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void Every_action_the_dialog_had_is_still_bound_to_a_button_the_Data_menu_or_a_key()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var (view, window) = Show(editor);
            try
            {
                var dataButton = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DataMenuButton");
                Assert.True(dataButton.IsEffectivelyVisible);
                var menu = Assert.IsType<MenuFlyout>(dataButton.Flyout);
                menu.ShowAt(dataButton);
                Dispatcher.UIThread.RunJobs();
                var items = menu.Items.OfType<MenuItem>().ToList();

                // Verb-first, self-explanatory labels (Copy previous readings sits directly on the toolbar; RDSR import is in Data ▾).
                Assert.Equal(new[]
                {
                    "Import dose report (RDSR)…", "Import meter file…", "View kV waveform…", "Live meter link", "Fill readings from phantom analysis…",
                    "Monitor Display Patterns…", "Export input pages…",
                    "Unit features…", "Show QC beside matching tests", "Add image series from DICOM files or a ZIP…", "Add image series from a folder…",
                    "Add image series from the unit library…",
                }, items.Select(m => m.Header as string));
                Assert.All(items.Where(m => m.ToggleType == MenuItemToggleType.None), m => Assert.NotNull(m.Icon)); // a toggle shows its check mark instead
                Assert.Same(dataButton, items.Single(m => ReferenceEquals(m.Command, editor.ImportMeterFileCommand)).CommandParameter);

                // (command, parameter) pairs bound anywhere in the dialog: buttons, menu items and key bindings.
                var bound = view.GetVisualDescendants().OfType<Button>().Select(b => ((object?)b.Command, b.CommandParameter))
                    .Concat(items.Select(m => ((object?)m.Command, m.CommandParameter)))
                    .Concat(view.KeyBindings.Select(k => ((object?)k.Command, (object?)k.CommandParameter)))
                    .ToList();
                bool Bound(object command, object? parameter = null) =>
                    bound.Any(b => ReferenceEquals(b.Item1, command) && (parameter is null || Equals(b.Item2, parameter)));

                // The commands the old dialog bound to its buttons, its image-series menu and its keys.
                Assert.True(Bound(editor.CancelCommand), "Close");
                Assert.True(Bound(editor.SaveDraftCommand), "Save Draft");
                Assert.True(Bound(editor.FinishCommand), "Complete");
                Assert.True(Bound(editor.ExportPdfCommand), "Export PDF");
                Assert.True(Bound(editor.FillFromPreviousCommand), "Copy Previous Readings");
                Assert.True(Bound(editor.ImportMeterFileCommand), "Import Meter File");
                Assert.True(Bound(editor.ExportInputPagesCommand), "Export Input Pages…");
                Assert.True(Bound(editor.AddImageSeriesCommand, "files"), "From DICOM files or a ZIP…");
                Assert.True(Bound(editor.AddImageSeriesCommand, "folder"), "From a folder…");
                Assert.True(Bound(editor.AddFromUnitLibraryCommand), "Add from unit library…");

                // The shortcuts are unchanged: Ctrl+S saves a draft, Ctrl+Enter completes, and Esc closes.
                Assert.Contains(view.KeyBindings, k => new KeyGesture(Key.S, KeyModifiers.Control).Equals(k.Gesture)); // through DialogKeys.SaveCommand
                Assert.Same(editor.SaveDraftCommand, DialogKeys.GetSaveCommand(view));
                Assert.Contains(view.KeyBindings, k => new KeyGesture(Key.Enter, KeyModifiers.Control).Equals(k.Gesture) && ReferenceEquals(k.Command, editor.FinishCommand));
                Assert.Contains(view.KeyBindings, k => new KeyGesture(Key.Escape).Equals(k.Gesture));
                menu.Hide();
                Dispatcher.UIThread.RunJobs();
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void Enter_in_a_reading_moves_on_and_never_completes_or_saves()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var (view, window) = Show(editor);
            try
            {
                Reading(editor).Value = "5";
                Dispatcher.UIThread.RunJobs();

                Press(window, ReadingBox(view), PhysicalKey.Enter);

                Assert.False(editor.IsClosed);
                Assert.Null(editor.Result);
                Assert.False(editor.IsConfirmingClose);

                // Enter in a box that is not a reading (the test date inside the expandable metadata strip) does not complete either.
                editor.IsMetadataExpanded = true;
                Dispatcher.UIThread.RunJobs();
                var testDate = view.GetVisualDescendants().OfType<TextBox>().First(t => t.Text == editor.TestDateText && t.IsEffectivelyVisible);
                Press(window, testDate, PhysicalKey.Enter);

                Assert.False(editor.IsClosed);
                Assert.Null(editor.Result);
            }
            finally { window.Close(); }
        }
    }

    // ------------------------------------------------------------------ the test card and the footer, as in the sample (G6)

    /// <summary>One test "kv" with two inputs that each have a target: drawn as one line per reading.</summary>
    private static SuiteAssignment MultiReadingAssignment()
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "kv", Name = "kVp accuracy", Section = "Generator", Formula = "{a}+{b}", ResultUnit = "kV", Decimals = 1,
                    Limits = new SuiteLimits { Min = "0", Max = "500" },
                    Inputs =
                    {
                        new SuiteInput { Id = "a", Label = "80 kV station", Unit = "kV", Nominal = 80 },
                        new SuiteInput { Id = "b", Label = "100 kV station", Unit = "kV", Nominal = 100 }
                    }
                }
            }
        };
        return new SuiteAssignment(
            new SuiteVersion { Id = 31, VersionNumber = 1, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "Radiographic survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static List<string?> VisibleTexts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    [AvaloniaFact]
    public void A_single_reading_test_is_one_row_with_reading_limit_previous_and_chip_and_no_result_band()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            Stored(unit, signed: false); // the previous test: 5.00 mGy
            var editor = OpenNew(site, unit);
            var (view, window) = Show(editor);
            try
            {
                var entry = editor.Tests.Single();
                Assert.True(entry.IsSingleRow);
                Assert.False(entry.HasReadingLines);
                var card = Assert.Single(view.GetVisualDescendants().OfType<TestEntryCard>());
                var row = Named<Grid>(card, "CardRow");

                // The reading box is in the row, labelled with its unit.
                var box = Assert.Single(row.GetVisualDescendants().OfType<TextBox>(), t => t.Classes.Contains("Reading") && t.IsEffectivelyVisible);
                Assert.Same(entry.Inputs.Single(), box.DataContext);
                Assert.Contains("Output", VisibleTexts(Named<ItemsControl>(card, "RowReading")));

                // Limit and Previous at the row's right, then the result and its chip.
                var limits = VisibleTexts(Named<StackPanel>(card, "RowLimits"));
                Assert.Contains(limits, t => t?.StartsWith("Limit ", StringComparison.Ordinal) == true);
                Assert.Contains("Previous 5.00 mGy", limits);
                Assert.Contains(Named<Grid>(card, "RowResult").GetVisualDescendants().OfType<Border>(),
                    b => b.Classes.Contains("StatusBadge") && b.IsEffectivelyVisible);

                // The test's actions stay on the row: Walkthrough, Add Note and a visible Not performed box.
                var actions = Named<StackPanel>(card, "RowActions");
                Assert.Contains(actions.GetVisualDescendants().OfType<Button>(), b => ReferenceEquals(b.Command, entry.ShowWalkthroughCommand) && b.IsEffectivelyVisible);
                Assert.Contains(actions.GetVisualDescendants().OfType<Button>(), b => ReferenceEquals(b.Command, entry.AddNoteCommand) && b.IsEffectivelyVisible);
                Assert.Contains(actions.GetVisualDescendants().OfType<CheckBox>(), c => Equals(c.Content, "Not performed") && c.IsEffectivelyVisible);

                // No per-input lines and no separate third "Result" band.
                Assert.False(Named<ItemsControl>(card, "ReadingLines").IsEffectivelyVisible);
                Assert.DoesNotContain("Result", VisibleTexts(card));
                Assert.DoesNotContain("Limits", VisibleTexts(card));
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void A_test_with_several_readings_shows_one_line_per_reading_under_the_header_row()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var assignment = MultiReadingAssignment();
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!,
                TestSessionFactory.NewFromSuite(unit.id!.Value, "XR", "Annual survey", new DateTime(2026, 3, 1), "Physicist", assignment));
            var (view, window) = Show(editor);
            try
            {
                var entry = editor.Tests.Single();
                Assert.False(entry.IsSingleRow);
                Assert.True(entry.HasReadingLines);
                var card = Assert.Single(view.GetVisualDescendants().OfType<TestEntryCard>());

                Assert.False(Named<ItemsControl>(card, "RowReading").IsEffectivelyVisible);
                var lines = Named<ItemsControl>(card, "ReadingLines");
                Assert.True(lines.IsEffectivelyVisible);
                Assert.Equal(2, lines.GetRealizedContainers().Count());
                foreach (var input in entry.Inputs)
                {
                    var boxes = lines.GetVisualDescendants().OfType<TextBox>().Where(t => ReferenceEquals(t.DataContext, input) && t.IsEffectivelyVisible).ToList();
                    Assert.Contains(boxes, t => t.Classes.Contains("Reading"));       // measured value
                    Assert.Contains(boxes, t => !t.Classes.Contains("Reading"));      // target
                }

                // The result and its chip sit at the right of the header row.
                Assert.Contains(Named<Grid>(card, "RowResult").GetVisualDescendants().OfType<Border>(),
                    b => b.Classes.Contains("StatusBadge") && b.IsEffectivelyVisible);
                Assert.DoesNotContain("Result", VisibleTexts(card));
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void The_footer_progress_bar_is_tests_done_of_all_tests_and_the_keys_are_in_the_footer()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var (view, window) = Show(editor);
            try
            {
                var bar = Named<ProgressBar>(view, "SessionProgress");
                Assert.Equal(0, bar.Value);
                Assert.Equal(1, bar.Maximum);

                Reading(editor).Value = "5";
                Dispatcher.UIThread.RunJobs();

                Assert.Equal(editor.Summary.DoneCount, (int)bar.Value);
                Assert.Equal(1, bar.Value);
                Assert.Equal("1 of 1 tests done", editor.Summary.ProgressText);

                var footer = Named<Grid>(view, "FooterRow");
                var keys = VisibleTexts(Named<StackPanel>(footer, "KeyHints"));
                Assert.Equal(new[] { "Enter", "next reading", KeyMap.FormatKey("Ctrl+S"), "save draft", KeyMap.FormatKey("Ctrl+Enter"), "complete", "Esc", "close" }, keys);

                // The group band under the tabs holds the Data menu.
                Assert.Contains(Named<Grid>(view, "GroupBand").GetVisualDescendants().OfType<Button>(), b => b.Name == "DataMenuButton");
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void The_tabs_are_labelled_as_in_the_sample()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var (view, window) = Show(OpenNew(site, unit));
            try
            {
                var tabs = view.GetVisualDescendants().OfType<TabControl>().First().Items.OfType<TabItem>().Select(t => t.Header as string);
                Assert.Equal(new[] { "Tests", "Walkthrough", "Summary", "Test equipment", "Images" }, tabs);
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void The_Images_tab_has_an_Add_image_series_button_with_the_three_items_of_the_Data_menu()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var (view, window) = Show(editor);
            try
            {
                Assert.True(editor.CanLinkImages);
                editor.SelectedTabIndex = TestSessionEditorViewModel.ImagesTab;
                Dispatcher.UIThread.RunJobs();

                var button = Named<Button>(view, "AddImageSeriesButton");
                Assert.True(button.IsEffectivelyVisible);
                Assert.True(HasText(button, "Add image series"));
                var menu = Assert.IsType<MenuFlyout>(button.Flyout);
                menu.ShowAt(button);
                Dispatcher.UIThread.RunJobs();
                var items = menu.Items.OfType<MenuItem>().ToList();

                Assert.Equal(new[]
                {
                    "Add image series from DICOM files or a ZIP…", "Add image series from a folder…",
                    "Add image series from the unit library…",
                }, items.Select(m => m.Header as string));
                Assert.All(items, m => Assert.True(m.IsVisible && m.Icon is not null));
                Assert.Same(editor.AddImageSeriesCommand, items[0].Command);
                Assert.Equal("files", items[0].CommandParameter);
                Assert.Same(editor.AddImageSeriesCommand, items[1].Command);
                Assert.Equal("folder", items[1].CommandParameter);
                Assert.Same(editor.AddFromUnitLibraryCommand, items[2].Command);
                Assert.DoesNotContain(VisibleTexts(view), t => t?.Contains("from the Data menu", StringComparison.Ordinal) == true);
                menu.Hide();
                Dispatcher.UIThread.RunJobs();
            }
            finally { window.Close(); }
        }
    }
}
