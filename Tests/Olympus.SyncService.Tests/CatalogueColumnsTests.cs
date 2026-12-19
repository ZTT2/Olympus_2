using Olympus.Sync.Contracts;
using Olympus.SyncService.Tests.TestSupport;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The catalogue against the columns of version 67 (<c>CatalogueColumns.txt</c>, one table a line): a column added later to an existing
/// table must be known to <see cref="NewerColumns"/>, or the first sync after an update empties it for everyone.
/// </summary>
public sealed class CatalogueColumnsTests
{
    private static string ListPath => Path.Combine(RepoRoot.Find(), "Tests", "Olympus.SyncService.Tests", "CatalogueColumns.txt");

    private static Dictionary<string, HashSet<string>> Stored() => File.ReadAllLines(ListPath).Where(l => l.Contains(':'))
        .ToDictionary(l => l[..l.IndexOf(':')], l => l[(l.IndexOf(':') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);

    private static string Line(TableDef table) => $"{table.Name}: {string.Join(' ', table.Columns.Select(c => c.Name))}";

    [Fact]
    public void A_new_column_of_an_existing_table_is_in_NewerColumns()
    {
        var stored = Stored();
        var newer = NewerColumns.All.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = SyncSchema.Tables.Where(t => stored.ContainsKey(t.Name))
                // a local-only column never travels, so it needs no line
            .SelectMany(t => t.Columns.Where(c => c.Kind != ColumnKind.LocalOnly && !stored[t.Name].Contains(c.Name) && !newer.Contains($"{t.Name}.{c.Name}")).Select(c => (Table: t, Column: c))).ToList();
        Assert.True(missing.Count == 0,
            "New columns that NewerColumns does not know: " + string.Join(", ", missing.Select(m => $"{m.Table.Name}.{m.Column.Name}")) + ".\n" +
            $"Add a line for each to Olympus.Sync.Contracts/NewerColumns.cs, with the version that brings it (SyncSchema.Version, now {SyncSchema.Version}): " +
            "[\"Table.Column\"] = version. An updated app then leaves out its empty value until it has pulled everything. Do not add them to CatalogueColumns.txt.\n" +
            (missing.Any(m => m.Table.Parent is not null)
                ? "A child table's rows are sent whole, so NewerColumns alone does not protect its columns: also let the service refuse an older app's data, as NewerResultValues does for TestResults.\n"
                : ""));
    }

    [Fact]
    public void A_new_table_is_added_to_the_list_once()
    {
        var stored = Stored();
        var missing = SyncSchema.Tables.Where(t => !stored.ContainsKey(t.Name)).ToList();
        Assert.True(missing.Count == 0, "New tables. Add these lines to Tests/Olympus.SyncService.Tests/CatalogueColumns.txt (their columns need no line in NewerColumns; " +
                                        "a column added to them in a later version does):\n" + string.Join("\n", missing.Select(Line)));
    }
}
