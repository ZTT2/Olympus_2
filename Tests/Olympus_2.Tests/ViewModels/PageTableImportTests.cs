using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Services;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

public class PageTableImportTests
{
    [AvaloniaFact]
    public async Task The_table_command_opens_the_registered_preview_in_the_session_and_applies_its_result()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var definition = new SuitePage { Id = "p", Name = "Page", Test = "a", Tables = new() { MeterImportFixture.Table() } };
        var suite = new ResolvedSuite { Pages = new[] { definition }, Tests = new[] { new ResolvedTest(new SuiteTest
            { Id = "a", Name = "Test", Formula = "mean({data.p.t.kvp})" }, ResolvedOrigin.Base) } };
        var session = new TestSession { UnitId = unit.id!.Value, UnitType = "CT", Results = new() { new() { TestId = "a" } } };
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, suite, session, mode: SessionMode.Trial);
        var host = new TestSessionEditorView { DataContext = editor };
        var window = new Window { Width = 1400, Height = 1100, Content = host };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var table = editor.InputPages[0].Tables[0];
            table.PickImportFile = () => Task.FromResult<string?>("memory.csv");
            table.ReadImportText = _ => Task.FromResult("kvp\n70");
            var operation = table.ImportMeterFileCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            var preview = Assert.Single(host.GetVisualDescendants().OfType<MeterImportPreviewView>());
            Assert.IsType<MeterImportPreviewViewModel>(preview.DataContext).ApplyCommand.Execute(null);
            await operation;
            Assert.Equal("70", editor.InputPages[0].ToKeys()["@p.t.kvp#1"]);
            Assert.Equal(70, editor.Tests[0].Evaluation.Value);
            Assert.Null(editor.Result);
        }
        finally { window.Close(); }
    }
    private static InputPageViewModel Page(bool open = false) => new(new SuitePage { Id = "p", Name = "Page", Test = "a", Tables = new() { MeterImportFixture.Table(open) } });
    private static void Supply(PageTableViewModel table, string text, bool selectAll = false, bool cancel = false)
    {
        table.PickImportFile = () => Task.FromResult<string?>("memory.csv");
        table.ReadImportText = _ => Task.FromResult(text);
        table.ShowImportPreview = preview =>
        {
            if (cancel) { preview.CancelCommand.Execute(null); return Task.FromResult(false); }
            if (selectAll) preview.SelectAllCommand.Execute(null);
            preview.ApplyCommand.Execute(null); return Task.FromResult(true);
        };
    }
    [AvaloniaFact]
    public async Task Import_is_one_operation_and_undo_restores_the_table()
    {
        var page = Page(); var table = page.Tables[0];
        table.Rows[0].Cells[0].Text = "65";
        var changes = 0; page.Changed += () => changes++;
        Supply(table, "Technique;kvp;exposure\nT1;70;1,5\nT2;80;2,5");
        await table.ImportMeterFileCommand.ExecuteAsync(null);
        Assert.Equal(1, changes);
        Assert.Equal("65", page.ToKeys()["@p.t.kvp#1"]);
        Assert.Equal("80", page.ToKeys()["@p.t.kvp#2"]);
        Assert.Equal("1.5", page.ToKeys()["@p.t.exposure#1"]);
        Assert.Contains("1 left unchanged", table.ImportNotice);
        Assert.True(table.RowUsed(2));
        page.Undo();
        Assert.Equal(new KeyValuePair<string, string?>("@p.t.kvp#1", "65"), Assert.Single(page.ToKeys()));
        Supply(table, "kvp\n70", selectAll: true);
        await table.ImportMeterFileCommand.ExecuteAsync(null);
        Assert.Equal("70", page.ToKeys()["@p.t.kvp#1"]);
    }
    [AvaloniaFact]
    public async Task Choice_and_text_imports_display_rows_without_making_them_used()
    {
        var page = Page(true); var table = page.Tables[0];
        Supply(table, "filter;note\nCopper;comment\nNone;second\nCopper;third");
        await table.ImportMeterFileCommand.ExecuteAsync(null);
        Assert.Equal(4, table.RowCount);
        Assert.Equal(3, table.HighestStoredRow);
        Assert.False(table.RowUsed(1));
        Supply(table, "kvp\n80\n90\n100");
        await table.ImportMeterFileCommand.ExecuteAsync(null);
        Assert.Equal("80", page.ToKeys()["@p.t.kvp#4"]);
        Assert.True(table.RowUsed(4)); Assert.Equal(5, table.RowCount);
        Assert.Contains("1 rows were dropped", table.ImportNotice);
    }
    [AvaloniaFact]
    public async Task Calculated_cells_recompute_once_after_the_import()
    {
        var page = Page(); var table = page.Tables[0]; var calculations = 0;
        page.Changed += () =>
        {
            calculations++;
            var slots = PageSlots.From(page.Definition, page.Entries());
            PageEvaluator.Evaluate(slots, new[] { new SuiteTest { Id = "a", Formula = "{data.p.t.calc.1}" } });
            page.Show(slots);
        };
        Supply(table, "kvp\n70\n80");
        await table.ImportMeterFileCommand.ExecuteAsync(null);
        Assert.Equal(1, calculations);
        Assert.Equal("140.00", table.Rows[0].Cells[4].Text);
        Assert.Equal("160.00", table.Rows[1].Cells[4].Text);
        Assert.DoesNotContain(page.ToKeys().Keys, k => k.Contains("calc"));
    }
    [AvaloniaFact]
    public async Task Cancel_in_either_picker_or_preview_keeps_values_and_the_previous_undo()
    {
        var page = Page(); var table = page.Tables[0];
        table.PasteText("65", 1, 1);
        Supply(table, "kvp\n70", cancel: true);
        await table.ImportMeterFileCommand.ExecuteAsync(null);
        Assert.Equal("65", page.ToKeys()["@p.t.kvp#1"]);
        table.PickImportFile = () => Task.FromResult<string?>(null);
        await table.ImportMeterFileCommand.ExecuteAsync(null);
        page.Undo(); Assert.Empty(page.ToKeys());
    }
    [AvaloniaFact]
    public async Task File_read_errors_show_a_message_and_read_only_import_refuses_all_calls()
    {
        var page = Page(); var table = page.Tables[0];
        Supply(table, "kvp\n70");
        table.ReadImportText = _ => throw new IOException("File is unavailable.");
        await table.ImportMeterFileCommand.ExecuteAsync(null);
        Assert.NotEmpty(table.ImportNotice); Assert.Empty(page.ToKeys());
        var calls = 0;
        table.PickImportFile = () => { calls++; return Task.FromResult<string?>("memory.csv"); };
        page.IsReadOnly = true;
        Assert.False(table.ImportMeterFileCommand.CanExecute(null));
        await table.ImportMeterFileCommand.ExecuteAsync(null);
        Assert.Equal(0, calls);
    }
    [AvaloniaFact]
    public void Import_button_is_hidden_in_a_read_only_view()
    {
        var page = Page(); page.IsReadOnly = true;
        var view = new InputPageEntryView { DataContext = page };
        var window = new Window { Width = 1200, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var button = Assert.Single(view.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "Import Meter File…"));
            Assert.False(button.IsEffectivelyVisible);
            page.IsReadOnly = false; Dispatcher.UIThread.RunJobs();
            Assert.True(button.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }
}
