using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Export CSV command of a table and the Export Input Pages command of a session (P5b, E§5.7).</summary>
public sealed class PageCsvExportTests : IDisposable
{
    // Each test writes into its own folder under the system temp path; Dispose removes it.
    private readonly string folder = Path.Combine(Path.GetTempPath(), "pagecsv-export-" + Guid.NewGuid().ToString("N"));

    public PageCsvExportTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private sealed class Seams
    {
        public int AskedFolder, AskedChoice;
        public IReadOnlyList<string>? AskedNames;
        public ExistingFileChoice Choice = ExistingFileChoice.Cancel;
    }

    private TestSessionEditorViewModel Open(TestDatabase db, Seams seams, bool shared = false, bool readOnly = false,
        Action<SuitePage>? change = null, string? folderPath = null)
    {
        var (site, unit) = db.AddSiteAndUnit();
        var suite = TestSessionEditorPagesTests.Suite(shared);
        change?.Invoke(suite.Pages[0]);
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, suite, TestSessionEditorPagesTests.Session(), readOnly);
        editor.FolderPicker = () => { seams.AskedFolder++; return Task.FromResult<string?>(folderPath ?? folder); };
        editor.ExistingFilesChooser = names => { seams.AskedChoice++; seams.AskedNames = names; return Task.FromResult(seams.Choice); };
        return editor;
    }

    private string[] Files() => Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

    [AvaloniaFact]
    public async Task One_table_one_file_with_the_suggested_name()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = Open(db, new Seams());
        var table = editor.InputPages[0].Tables[0];
        string? suggested = null;
        var target = Path.Combine(folder, "chosen.csv");
        table.SavePathPicker = name => { suggested = name; return Task.FromResult<string?>(target); };

        await table.ExportCsvCommand.ExecuteAsync(null);

        Assert.Equal("a-p-t.csv", suggested);
        Assert.True(File.Exists(target));
        Assert.Equal("Saved " + target, table.ExportNotice);
    }

    [AvaloniaFact]
    public async Task Cancel_writes_nothing()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = Open(db, new Seams());
        var table = editor.InputPages[0].Tables[0];
        table.SavePathPicker = _ => Task.FromResult<string?>(null);

        await table.ExportCsvCommand.ExecuteAsync(null);

        Assert.Empty(Files());
        Assert.Equal(string.Empty, table.ExportNotice);
    }

    [AvaloniaFact]
    public async Task Session_export_writes_one_file_per_table_of_every_page()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = Open(db, new Seams(), change: p =>
        {
            p.Cells.Clear();
            p.Tables.Add(new() { Id = "u", Rows = new() { Mode = PageRows.Open, Start = 3, MaxRows = 5 }, Columns = new() { new() { Id = "r" } } });
        });

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.Equal(new[] { "a-p-t.csv", "a-p-u.csv" }, Files());
        Assert.Equal("2 files saved", editor.InfoMessage);
    }

    [AvaloniaFact]
    public async Task Session_export_writes_the_page_cells_file()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = Open(db, new Seams());

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.Equal(new[] { "a-p-cells.csv", "a-p-t.csv" }, Files());
        Assert.Contains("Cell", File.ReadAllText(Path.Combine(folder, "a-p-cells.csv")));
    }

    [AvaloniaFact]
    public async Task A_shared_page_is_exported_once()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = Open(db, new Seams(), shared: true);

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        // Both tests read the page; it is written once, under the first test in suite order.
        Assert.Equal(new[] { "a-p-cells.csv", "a-p-t.csv" }, Files());
    }

    [AvaloniaFact]
    public async Task Two_tables_with_the_same_file_name_get_a_suffix()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = Open(db, new Seams(), change: p =>
        {
            p.Cells.Clear();
            p.Tables.Add(new() { Id = "T", Rows = new() { Mode = PageRows.Open, Start = 3, MaxRows = 5 }, Columns = new() { new() { Id = "r" } } });
        });

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.Equal(new[] { "a-p-T-2.csv", "a-p-t.csv" }, Files());
    }

    [AvaloniaFact]
    public async Task A_page_with_no_page_cells_writes_no_cells_file()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = Open(db, new Seams(), change: p => p.Cells.Clear());

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.Equal(new[] { "a-p-t.csv" }, Files());
    }

    [AvaloniaFact]
    public async Task The_exported_file_starts_with_the_BOM_and_a_text_cell_starting_with_equals_has_an_apostrophe()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = Open(db, new Seams());
        var table = editor.InputPages[0].Tables[0];
        table.Rows[0].Cells[3].Text = "=SUM(A1)";

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        var bytes = File.ReadAllBytes(Path.Combine(folder, "a-p-t.csv"));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        Assert.Contains("'=SUM(A1)", System.Text.Encoding.UTF8.GetString(bytes));
    }

    [AvaloniaFact]
    public async Task Folder_export_with_no_existing_file_asks_nothing()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var seams = new Seams();
        var editor = Open(db, seams);

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.Equal(1, seams.AskedFolder);
        Assert.Equal(0, seams.AskedChoice);
        Assert.Equal(2, Files().Length);
    }

    [AvaloniaFact]
    public async Task Folder_export_with_existing_files_asks_once_with_the_list_of_names()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        File.WriteAllText(Path.Combine(folder, "a-p-t.csv"), "old");
        File.WriteAllText(Path.Combine(folder, "a-p-cells.csv"), "old");
        var seams = new Seams();
        var editor = Open(db, seams);

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.Equal(1, seams.AskedChoice);
        Assert.Equal(new[] { "a-p-cells.csv", "a-p-t.csv" }, seams.AskedNames!.Order(StringComparer.Ordinal).ToArray());
    }

    [AvaloniaFact]
    public async Task Replace_All_overwrites_the_existing_files()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        File.WriteAllText(Path.Combine(folder, "a-p-t.csv"), "old");
        var seams = new Seams { Choice = ExistingFileChoice.ReplaceAll };
        var editor = Open(db, seams);

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.NotEqual("old", File.ReadAllText(Path.Combine(folder, "a-p-t.csv")));
        Assert.Equal(new[] { "a-p-cells.csv", "a-p-t.csv" }, Files());
        Assert.Equal("2 files saved", editor.InfoMessage);
    }

    [AvaloniaFact]
    public async Task Keep_Both_writes_numbered_copies_and_leaves_the_old_files()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        File.WriteAllText(Path.Combine(folder, "a-p-t.csv"), "old");
        var seams = new Seams { Choice = ExistingFileChoice.KeepBoth };
        var editor = Open(db, seams);

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.Equal("old", File.ReadAllText(Path.Combine(folder, "a-p-t.csv")));
        Assert.Equal(new[] { "a-p-cells.csv", "a-p-t-2.csv", "a-p-t.csv" }, Files());
    }

    [AvaloniaFact]
    public async Task Cancel_on_the_existing_files_ask_writes_no_file()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        File.WriteAllText(Path.Combine(folder, "a-p-t.csv"), "old");
        var seams = new Seams { Choice = ExistingFileChoice.Cancel };
        var editor = Open(db, seams);

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.Equal(new[] { "a-p-t.csv" }, Files());
        Assert.Equal("old", File.ReadAllText(Path.Combine(folder, "a-p-t.csv")));
        Assert.True(string.IsNullOrEmpty(editor.InfoMessage));
    }

    [AvaloniaFact]
    public async Task A_failed_write_shows_a_message_and_names_the_files_written()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        // The table file is written first; the cells file (second) cannot be written: a folder has its name.
        Directory.CreateDirectory(Path.Combine(folder, "a-p-cells.csv"));
        var editor = Open(db, new Seams());

        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.True(editor.HasInfoMessage);
        Assert.Contains("before the error", editor.InfoMessage);
        Assert.Contains("a-p-t.csv", editor.InfoMessage);
        Assert.DoesNotContain("2 files saved", editor.InfoMessage);
    }

    [AvaloniaFact]
    public async Task Export_works_in_a_read_only_session()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = Open(db, new Seams(), readOnly: true);
        var table = editor.InputPages[0].Tables[0];
        var target = Path.Combine(folder, "one.csv");
        table.SavePathPicker = _ => Task.FromResult<string?>(target);

        Assert.True(editor.IsReadOnly);
        Assert.True(editor.ExportInputPagesCommand.CanExecute(null));
        Assert.True(table.ExportCsvCommand.CanExecute(null));
        await table.ExportCsvCommand.ExecuteAsync(null);
        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.True(File.Exists(target));
        Assert.Contains("a-p-t.csv", Files());
    }

    [AvaloniaFact]
    public async Task Export_writes_no_audit_row()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = Open(db, new Seams());
        var table = editor.InputPages[0].Tables[0];
        table.SavePathPicker = _ => Task.FromResult<string?>(Path.Combine(folder, "one.csv"));
        var before = DeleteChecks.Count(db, "SELECT COUNT(*) FROM AuditLog");

        await table.ExportCsvCommand.ExecuteAsync(null);
        await editor.ExportInputPagesCommand.ExecuteAsync(null);

        Assert.Equal(before, DeleteChecks.Count(db, "SELECT COUNT(*) FROM AuditLog"));
    }
}
