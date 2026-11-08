using Microsoft.Data.Sqlite;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Accounts;

public sealed class AccountStore
{
    private const string Columns = "AccountUid, Username, PasswordHash, AccessLevel, PasswordChangeRequired, Disabled";

    private readonly SqliteDatabase _db;
    private readonly TimeProvider _time;

    public AccountStore(SqliteDatabase db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public bool Any()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Accounts";
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>Adds an account. Returns null when the user name is taken (names compare without case).</summary>
    public Account? Create(string username, string passwordHash, string accessLevel, bool passwordChangeRequired) =>
        Insert(username, passwordHash, accessLevel, passwordChangeRequired, onlyIfEmpty: false);

    /// <summary>
    /// Adds an account only when there is none yet. The check and the insert are one statement, so two requests at the
    /// same time cannot both succeed. Returns null when an account exists.
    /// </summary>
    public Account? CreateFirst(string username, string passwordHash, string accessLevel) =>
        Insert(username, passwordHash, accessLevel, false, onlyIfEmpty: true);

    private Account? Insert(string username, string passwordHash, string accessLevel, bool passwordChangeRequired, bool onlyIfEmpty)
    {
        var account = new Account(Guid.NewGuid().ToString("D"), username, passwordHash, accessLevel, passwordChangeRequired, false);
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Accounts (AccountUid, UsernameKey, Username, PasswordHash, AccessLevel, PasswordChangeRequired, Disabled, CreatedAt)
            SELECT $uid, $key, $name, $hash, $level, $change, 0, $now
            WHERE $checkEmpty = 0 OR NOT EXISTS (SELECT 1 FROM Accounts)
            """;
        command.Parameters.AddWithValue("$checkEmpty", onlyIfEmpty ? 1 : 0);
        command.Parameters.AddWithValue("$uid", account.AccountUid);
        command.Parameters.AddWithValue("$key", Key(username));
        command.Parameters.AddWithValue("$name", username);
        command.Parameters.AddWithValue("$hash", passwordHash);
        command.Parameters.AddWithValue("$level", accessLevel);
        command.Parameters.AddWithValue("$change", passwordChangeRequired ? 1 : 0);
        command.Parameters.AddWithValue("$now", SqliteDatabase.ToText(_time.GetUtcNow()));
        try
        {
            return command.ExecuteNonQuery() == 1 ? account : null;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            return null;
        }
    }

    public Account? FindByUsername(string username) => Find("UsernameKey = $v", Key(username));

    public Account? FindByUid(string accountUid) => Find("AccountUid = $v", accountUid);

    /// <summary>Stores a new hash and clears the password-change flag.</summary>
    public void SetPassword(string accountUid, string passwordHash)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Accounts SET PasswordHash = $hash, PasswordChangeRequired = 0 WHERE AccountUid = $uid";
        command.Parameters.AddWithValue("$hash", passwordHash);
        command.Parameters.AddWithValue("$uid", accountUid);
        command.ExecuteNonQuery();
    }

    public void SetDisabled(string accountUid, bool disabled)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Accounts SET Disabled = $d WHERE AccountUid = $uid";
        command.Parameters.AddWithValue("$d", disabled ? 1 : 0);
        command.Parameters.AddWithValue("$uid", accountUid);
        command.ExecuteNonQuery();
    }

    private static string Key(string username) => username.Trim().ToLowerInvariant();

    private Account? Find(string where, string value)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM Accounts WHERE {where}";
        command.Parameters.AddWithValue("$v", value);
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new Account(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetInt32(4) != 0, reader.GetInt32(5) != 0)
            : null;
    }
}
