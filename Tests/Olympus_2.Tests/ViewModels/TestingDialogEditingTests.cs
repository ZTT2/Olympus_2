using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The testing dialog's text field menu (item 29), report preview zoom (item 22) and voice entry into page cells (item 24).</summary>
public class TestingDialogEditingTests
{
    [AvaloniaFact]
    public void The_text_field_menu_has_undo_redo_and_the_clipboard_actions_enabled_as_they_apply()
    {
        var box = new TextBox { Text = "11\" x 10\" Cu" };
        var undo = new RelayCommand(() => { }, () => true);
        var redo = new RelayCommand(() => { }, () => false);
        var items = TextFieldContextMenu.Build(box, new(undo, redo)).Items.OfType<MenuItem>().ToDictionary(i => (string)i.Header!, i => i.IsEnabled);
        Assert.Equal(new[] { "Undo", "Redo", "Cut", "Copy", "Paste", "Select All" }, items.Keys);
        Assert.True(items["Undo"]);
        Assert.False(items["Redo"]);
        Assert.True(items["Paste"]);
        Assert.True(items["Select All"]);

        box.IsReadOnly = true;
        var readOnly = TextFieldContextMenu.Build(box, null).Items.OfType<MenuItem>().ToDictionary(i => (string)i.Header!, i => i.IsEnabled);
        Assert.False(readOnly.ContainsKey("Undo"));
        Assert.False(readOnly["Paste"]);
        Assert.False(readOnly["Cut"]);
    }

    [Fact]
    public void Report_preview_zoom_steps_within_its_limits_and_fits_the_width()
    {
        var preview = new SessionReportPreviewViewModel(() => "", () => new TestSession(),
            (_, _) => Task.FromResult<IReadOnlyList<Bitmap>>(Array.Empty<Bitmap>()));
        Assert.True(preview.IsFitWidth);
        Assert.False(preview.FitWidthCommand.CanExecute(null));
        preview.ZoomInCommand.Execute(null);
        Assert.Equal(1.25, preview.Zoom, 3);
        Assert.False(preview.IsFitWidth);
        for (var i = 0; i < 20; i++) preview.ZoomInCommand.Execute(null);
        Assert.Equal(SessionReportPreviewViewModel.MaxZoom, preview.Zoom);
        Assert.False(preview.ZoomInCommand.CanExecute(null));
        preview.FitWidthCommand.Execute(null);
        Assert.Equal(1, preview.Zoom);
        for (var i = 0; i < 20; i++) preview.ZoomOutCommand.Execute(null);
        Assert.Equal(SessionReportPreviewViewModel.MinZoom, preview.Zoom);
    }

    [AvaloniaFact]
    public void Voice_entry_fills_a_reading_cell_with_the_number_and_a_text_cell_with_the_words()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = TestSessionEditorPagesTests.Open(site, unit, TestSessionEditorPagesTests.Suite(), TestSessionEditorPagesTests.Session());
        var page = editor.InputPages[0];

        var reading = VoiceField.ForPageCell(page.Cells[0])!;
        reading.Fill("twelve point five.");
        Assert.Equal(12.5, double.Parse(page.Cells[0].Text!, System.Globalization.CultureInfo.CurrentCulture));
        var refused = reading.Fill("hello");
        Assert.Contains("unchanged", refused, StringComparison.Ordinal);

        var textCell = page.Tables[0].Rows[0].Cells.Single(c => c.IsText);
        VoiceField.ForPageCell(textCell)!.Fill("eleven by ten copper.");
        Assert.Equal("eleven by ten copper", textCell.Text);

        Assert.Null(VoiceField.ForPageCell(page.Tables[0].Rows[0].Cells.Single(c => c.IsCalculated)));
    }
}
