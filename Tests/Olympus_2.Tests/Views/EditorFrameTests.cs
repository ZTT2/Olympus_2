using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The editor frame (Controls/EditorFrame.cs, standards S11): header anatomy, save-state line, keys, the unsaved-changes question; the dose report editor as the worked example.</summary>
public class EditorFrameTests
{
    /// <summary>An editor frame round a stand-in editor surface (a canvas, as the report designer's page) and one text box.</summary>
    private sealed class Fixture : IDisposable
    {
        public int Saved;
        public int Back;
        public readonly TextBox Box = new();
        public readonly Canvas Surface = new() { Width = 400, Height = 300 };
        public readonly EditorFrame Frame;
        public readonly Window Window;

        public Fixture()
        {
            Frame = new EditorFrame
            {
                BackText = "Report Templates",
                Title = "Monthly CT Report",
                StateText = "Draft",
                StateTone = StatusBadgeCell.Warn,
                PrimaryText = "Save",
                PrimaryCommand = new RelayCommand(() => Saved++),
                BackCommand = new RelayCommand(() => Back++),
                Content = new StackPanel { Children = { Box, Surface, new ComboBox { ItemsSource = new[] { "A4", "Letter" } } } }
            };
            Window = new Window { Width = 1400, Height = 900, Content = Frame };
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Part<T>(string name) where T : Control => Frame.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public void Press(Control focus, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            focus.Focus();
            Dispatcher.UIThread.RunJobs();
            Window.KeyPressQwerty(key, modifiers);
            Window.KeyReleaseQwerty(key, modifiers);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose() => Window.Close();
    }

    [AvaloniaFact]
    public void The_header_shows_back_with_the_path_the_title_the_state_pill_and_one_primary_with_its_key()
    {
        using var f = new Fixture();
        Assert.Contains(f.Part<Button>("PART_BackButton").GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Report Templates");
        Assert.Equal("Back (Esc)", ToolTip.GetTip(f.Part<Button>("PART_BackButton")));
        Assert.Equal("Monthly CT Report", f.Part<TextBlock>("PART_Title").Text);
        var pill = f.Part<StatusPill>("PART_StatePill");
        Assert.True(pill.IsVisible);
        Assert.Equal("Draft", pill.Text);
        Assert.Equal(StatusBadgeCell.Warn, pill.Kind);
        Assert.Equal("Save (Ctrl+S)", ToolTip.GetTip(f.Part<Button>("PART_PrimaryButton")));
        Assert.Equal("No unsaved changes", f.Part<TextBlock>("PART_SaveState").Text);
        Assert.False(f.Part<Button>("PART_MenuButton").IsVisible);

        // The stage's primary changes its text and key; no state, no pill.
        f.Frame.PrimaryText = "Publish";
        f.Frame.PrimaryKeys = "Ctrl+P";
        f.Frame.StateText = null;
        f.Frame.MenuItems.Add(new MenuItem { Header = "Delete Template" });
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Publish (Ctrl+P)", ToolTip.GetTip(f.Part<Button>("PART_PrimaryButton")));
        Assert.False(f.Part<StatusPill>("PART_StatePill").IsVisible);
        Assert.True(f.Part<Button>("PART_MenuButton").IsVisible);
    }

    [AvaloniaFact]
    public void The_frame_wraps_the_editor_surface_without_replacing_it()
    {
        using var f = new Fixture();
        var presenter = Assert.IsType<ContentPresenter>(f.Frame.Presenter);
        Assert.Equal("PART_ContentPresenter", presenter.Name);
        Assert.Same(f.Frame.Content, presenter.Child);
        Assert.Contains(f.Surface, f.Frame.GetVisualDescendants());
        Assert.True(f.Surface.IsEffectivelyVisible);
        Assert.DoesNotContain(f.Frame.GetVisualDescendants().OfType<ScrollViewer>(), s => s.IsVisualAncestorOf(f.Surface));
    }

    [AvaloniaFact]
    public void The_save_state_line_follows_the_editor_and_a_message_takes_its_place()
    {
        using var f = new Fixture();
        f.Frame.IsDirty = true;
        f.Frame.LastSaved = DateTime.Today.AddHours(14).AddMinutes(2);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Unsaved changes, last saved 14:02", f.Part<TextBlock>("PART_SaveState").Text);

        f.Frame.Message = "Required: Name";
        Dispatcher.UIThread.RunJobs();
        Assert.True(f.Part<TextBlock>("PART_Message").IsVisible);
        Assert.False(f.Part<TextBlock>("PART_SaveState").IsVisible);
    }

    [Fact]
    public void The_save_state_text_reads_saving_unsaved_saved_or_the_clean_text()
    {
        var now = new DateTime(2026, 12, 9, 15, 0, 0);
        var today = new DateTime(2026, 12, 9, 14, 2, 0);
        var earlier = new DateTime(2026, 12, 8, 9, 30, 0);
        Assert.Equal("Saving…", EditorFrame.DescribeSaveState(true, true, today, "x", now));
        Assert.Equal("Unsaved changes, last saved 14:02", EditorFrame.DescribeSaveState(true, false, today, "x", now));
        Assert.Equal("Unsaved changes", EditorFrame.DescribeSaveState(true, false, null, "x", now));
        Assert.Equal("Saved 14:02", EditorFrame.DescribeSaveState(false, false, today, "x", now));
        Assert.StartsWith("Saved 8 ", EditorFrame.DescribeSaveState(false, false, earlier, "x", now));
        Assert.Equal("Not saved yet", EditorFrame.DescribeSaveState(false, false, null, "Not saved yet", now));
    }

    [AvaloniaFact]
    public void Ctrl_S_saves_through_the_primary_or_the_separate_save_and_never_while_saving_is_not_allowed()
    {
        using var f = new Fixture();
        f.Press(f.Box, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(1, f.Saved);

        f.Frame.IsPrimaryEnabled = false;
        f.Press(f.Box, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(1, f.Saved);

        // At the Publish stage Ctrl+S still saves the draft, through its own command.
        var drafts = 0;
        f.Frame.SaveCommand = new RelayCommand(() => drafts++);
        f.Press(f.Box, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(1, drafts);
        Assert.Equal(1, f.Saved);
    }

    [AvaloniaFact]
    public void Esc_goes_back_at_once_when_nothing_changed_unless_the_editor_keeps_Esc()
    {
        using var f = new Fixture();
        f.Press(f.Box, PhysicalKey.Escape);
        Assert.Equal(1, f.Back);

        f.Frame.BackOnEscape = false;
        Dispatcher.UIThread.RunJobs();
        f.Press(f.Box, PhysicalKey.Escape);
        Assert.Equal(1, f.Back);
        Assert.Equal("Back", ToolTip.GetTip(f.Part<Button>("PART_BackButton")));
    }

    [AvaloniaFact]
    public void Going_back_with_unsaved_changes_asks_first_Esc_keeps_editing_and_Discard_goes_back()
    {
        using var f = new Fixture();
        f.Frame.IsDirty = true;
        Dispatcher.UIThread.RunJobs();

        f.Press(f.Box, PhysicalKey.Escape);
        Assert.Equal(0, f.Back);
        Assert.True(f.Part<StackPanel>("PART_DiscardBar").IsVisible);
        Assert.False(f.Part<StackPanel>("PART_Actions").IsVisible);

        f.Press(f.Part<Button>("PART_KeepEditingButton"), PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(0, f.Saved);
        f.Press(f.Part<Button>("PART_KeepEditingButton"), PhysicalKey.Escape);
        Assert.False(f.Frame.IsConfirmingDiscard);
        Assert.Equal(0, f.Back);

        f.Part<Button>("PART_BackButton").Command!.Execute(null);
        Assert.True(f.Frame.IsConfirmingDiscard);
        f.Part<Button>("PART_DiscardButton").Command!.Execute(null);
        Assert.Equal(1, f.Back);
    }

    [AvaloniaFact]
    public void An_open_drop_down_gets_Esc_first()
    {
        using var f = new Fixture();
        var combo = f.Frame.GetVisualDescendants().OfType<ComboBox>().Single();
        combo.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        f.Press(combo, PhysicalKey.Escape);
        Assert.Equal(0, f.Back);
    }

    [Fact]
    public void The_editor_keys_are_in_the_key_map_without_a_clash()
    {
        Assert.Contains(KeyboardShortcuts.All, s => ReferenceEquals(s, KeyMap.EditorSave));
        Assert.Contains(KeyboardShortcuts.All, s => ReferenceEquals(s, KeyMap.EditorBack));
        Assert.Empty(KeyMap.Conflicts(KeyboardShortcuts.Map));
    }

    // ------------------------------------------------------------------ The dose report editor (the worked example)

    private static (Window Window, DoseReportEditorView View, DoseReportEditorViewModel Editor) ShowDoseEditor(DoseReport? existing = null)
    {
        var site = new Sites { SiteID = 1, Name = "North Clinic" };
        var editor = new DoseReportEditorViewModel(new ShadUI.DialogManager(), site, [], existing);
        var view = new DoseReportEditorView { DataContext = editor };
        var window = new Window { Width = 1600, Height = 1000, Content = view };
        window.Show();
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        return (window, view, editor);
    }

    [AvaloniaFact]
    public void The_dose_report_editor_sits_in_the_frame_and_opening_it_is_not_a_change()
    {
        var (window, view, editor) = ShowDoseEditor();
        try
        {
            var frame = Assert.Single(view.GetVisualDescendants().OfType<EditorFrame>());
            Assert.Equal("Dosimetry · North Clinic", frame.BackText);
            Assert.Equal("New Dose Report", frame.Title);
            Assert.Equal("New", frame.StateText);
            Assert.Equal("Save Report", frame.PrimaryText);
            Assert.False(editor.IsDirty);
            Assert.Equal("Not saved yet", frame.SaveStateText);

            editor.PatientMrn = "MRN-1";
            Dispatcher.UIThread.RunJobs();
            Assert.True(frame.IsDirty);
            Assert.Equal("Unsaved changes", frame.SaveStateText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_worksheet_value_is_a_change_and_an_existing_report_shows_Saved()
    {
        var existing = new DoseReport { Id = 7, SiteId = 1, PatientMrn = "MRN-7", ExamType = DoseReport.Radiography };
        var (window, view, editor) = ShowDoseEditor(existing);
        try
        {
            var frame = view.GetVisualDescendants().OfType<EditorFrame>().Single();
            Assert.Equal("Edit Dose Report", frame.Title);
            Assert.Equal("Saved", frame.StateText);
            Assert.Equal(StatusBadgeCell.Ok, frame.StateTone);
            Assert.False(editor.IsDirty);

            editor.Fields[0].Value = "12";
            Assert.True(editor.IsDirty);
        }
        finally { window.Close(); }
    }
}
