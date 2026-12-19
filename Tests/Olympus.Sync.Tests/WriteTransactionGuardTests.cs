namespace Olympus.Sync.Tests;

/// <summary>
/// Every write transaction takes the write lock at once (<c>Db.BeginWrite</c>, design §11.1, F15; D146), so the sync engine
/// can't write between a manager's read and its write. Only these read-only transactions may use <c>BeginTransaction()</c>.
/// </summary>
public sealed class WriteTransactionGuardTests
{
    private static readonly string[] ReadOnly =
    [
        "Models/Boards/TaskBoardManager.cs: GetBoards", "Models/Boards/TaskBoardManager.cs: GetBoard",
        "Models/Boards/TaskBoardManager.cs: GetDefaultBoard", "Models/Testing/InstrumentManager.cs: UsageCount",
        "Services/Sync/SyncCheckWriter.cs: Collect", "Models/Testing/TestReviews.cs: Reading", "Models/ContactReplacement.cs: Places", "Models/RecordMerges.cs: Reading",
        "Services/Sync/OfflineSyncFile.cs: Export", "Services/Sync/OfflineSyncFile.cs: PreviewAsync", "Models/Money/Invoices.cs: Read", "Models/Money/MoneyDocument.cs: IsRefused", "Models/Money/Quotes.cs: Read",
    ];

    [Fact]
    public void App_code_opens_write_transactions_with_BeginWrite()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Olympus_2.sln"))) root = root.Parent;
        Assert.NotNull(root);

        var found = new List<string>();
        foreach (var folder in new[] { "Data", "Models", "Services", "ViewModels", "Views", "Controls" })
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root!.FullName, folder), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root.FullName, file).Replace('\\', '/');
            if (relative == "Data/Db.cs") continue;
            string? method = null;
            foreach (var line in File.ReadLines(file))
            {
                var m = System.Text.RegularExpressions.Regex.Match(line, @"\b(?:public|private|internal|protected)\b[^=;(]*\s(\w+)\s*(?:<[^>]*>)?\(");
                if (m.Success) method = m.Groups[1].Value;
                if (line.Contains(".BeginTransaction(", StringComparison.Ordinal)) found.Add($"{relative}: {method}");
            }
        }

        Assert.Equal(ReadOnly.Order(), found.Order());
    }
}
