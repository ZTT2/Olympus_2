using Olympus.SyncService.Links;

namespace Olympus.SyncService.Data;

// The expiring links (Q87, Q91): read beside the rows, written in the same transaction as their audit entry and answer.
public sealed partial class SqliteRowStore
{
    public ExpiringLinkRow? FindLinkByHash(string tokenHash)
    {
        using var connection = _db.Open();
        return ExpiringLinkTable.Read(connection, null, "TokenHash = $a", tokenHash).FirstOrDefault();
    }

    public IReadOnlyList<ExpiringLinkRow> LinksEndingAfter(DateTimeOffset at)
    {
        using var connection = _db.Open();
        return ExpiringLinkTable.Read(connection, null, "ExpiresAt > $a", SqliteDatabase.ToText(at));
    }

    private sealed partial class Writer
    {
        public ExpiringLinkRow? FindLink(string uid) => ExpiringLinkTable.Read(_connection, _transaction, "Uid = $a", uid).FirstOrDefault();

        public IReadOnlyList<ExpiringLinkRow> LinksEndingAfter(DateTimeOffset at) =>
            ExpiringLinkTable.Read(_connection, _transaction, "ExpiresAt > $a", SqliteDatabase.ToText(at));

        public bool IsFileNamed(string sha256) =>
            Convert.ToInt64(Scalar("SELECT EXISTS (SELECT 1 FROM RowFiles f JOIN Rows r ON r.Uid = f.Uid WHERE f.Sha256 = $a AND r.Deleted = 0)", sha256),
                System.Globalization.CultureInfo.InvariantCulture) != 0;

        public void PutLink(ExpiringLinkRow link) => ExpiringLinkTable.Put(_connection, _transaction, link);

        public (int Count, long Bytes) WaitingLinkAnswers() => ExpiringLinkTable.Waiting(_connection, _transaction);
    }
}
