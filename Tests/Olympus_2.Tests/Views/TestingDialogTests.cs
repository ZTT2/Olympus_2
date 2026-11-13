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

    private static (TestDatabase Db, Sites Site, Units Unit) Setup()
    {
        var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        return (db, site, unit);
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
        var window = new Window { Width = 1400, Height = 1000, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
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
                Assert.Same(draft.CompleteCommand, primary.Command);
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
                Assert.Same(signed.CompleteCommand, primary.Command);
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

                // Verb-first, self-explanatory labels (no "From a folder…" fragments), each with an icon.
                Assert.Equal(new[]
                {
                    "Copy previous readings", "Import meter file…", "Export input pages…",
                    "Add image series from DICOM files or a ZIP…", "Add image series from a folder…",
                    "Add image series from the unit library…",
                }, items.Select(m => m.Header as string));
                Assert.All(items, m => Assert.NotNull(m.Icon));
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
                Assert.True(Bound(editor.CompleteCommand), "Complete");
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
                Assert.Contains(view.KeyBindings, k => new KeyGesture(Key.Enter, KeyModifiers.Control).Equals(k.Gesture) && ReferenceEquals(k.Command, editor.CompleteCommand));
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

                // Enter in a box that is not a reading (the test date) does not complete either.
                var testDate = view.GetVisualDescendants().OfType<TextBox>().First(t => t.Text == editor.TestDateText && t.IsEffectivelyVisible);
                Press(window, testDate, PhysicalKey.Enter);

                Assert.False(editor.IsClosed);
                Assert.Null(editor.Result);
            }
            finally { window.Close(); }
        }
    }
}
