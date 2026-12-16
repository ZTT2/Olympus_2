using Microsoft.Data.Sqlite;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Accounts;

public sealed class AccountStore
{
    private const string Columns = "AccountUid, Username, PasswordHash, AccessLevel, PasswordChangeRequired, Disabled, UserUid, ScopeResetRequired, ActiveUntil";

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

    /// <summary>The account of a synced <c>Users</c> record.</summary>
    public Account? FindByUserUid(string userUid) => Find("UserUid = $v", userUid);

    /// <summary>An administrator's temporary password (D147): stored, and the account must choose a new one at its next sign-in.</summary>
    public void SetTemporaryPassword(string accountUid, string passwordHash)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Accounts SET PasswordHash = $hash, PasswordChangeRequired = 1 WHERE AccountUid = $uid; " + EndFeed;
        command.Parameters.AddWithValue("$hash", passwordHash);
        command.Parameters.AddWithValue("$uid", accountUid);
        command.ExecuteNonQuery();
    }

    /// <summary>Clears the scope-reset flag once the client account has started pulling its whole scope (§6.5).</summary>
    public void ClearScopeReset(string accountUid)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Accounts SET ScopeResetRequired = 0 WHERE AccountUid = $uid";
        command.Parameters.AddWithValue("$uid", accountUid);
        command.ExecuteNonQuery();
    }

    /// <summary>True until the computer has read the last page of the pull from the start that its scope reset asks for (<see cref="DeviceScope"/>).</summary>
    public bool NeedsScopeReset(string deviceUid)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT ScopeState FROM Devices WHERE DeviceUid = $d";
        command.Parameters.AddWithValue("$d", deviceUid);
        return command.ExecuteScalar() is long state && state != DeviceScope.Done;
    }

    /// <summary>The computer pulls from the start.</summary>
    public void BeginScopeReset(string deviceUid) => MoveScopeState(deviceUid, DeviceScope.Required, DeviceScope.Begun);

    /// <summary>It read the last page. A reset asked for meanwhile stays asked for.</summary>
    public void EndScopeReset(string deviceUid) => MoveScopeState(deviceUid, DeviceScope.Begun, DeviceScope.Done);

    private void MoveScopeState(string deviceUid, int from, int to)
    {
        using var connection = _db.Open();
        using (var read = connection.CreateCommand())
        {
            // Read first: the update takes the write lock also when it changes nothing, and nearly every pull has nothing to change.
            read.CommandText = "SELECT ScopeState FROM Devices WHERE DeviceUid = $d";
            read.Parameters.AddWithValue("$d", deviceUid);
            if (read.ExecuteScalar() is not long state || state != from) return;
        }

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Devices SET ScopeState = $to WHERE DeviceUid = $d AND ScopeState = $from";
        command.Parameters.AddWithValue("$d", deviceUid);
        command.Parameters.AddWithValue("$from", from);
        command.Parameters.AddWithValue("$to", to);
        command.ExecuteNonQuery();
    }

    /// <summary>Stores a new hash and clears the password-change flag.</summary>
    public void SetPassword(string accountUid, string passwordHash)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Accounts SET PasswordHash = $hash, PasswordChangeRequired = 0 WHERE AccountUid = $uid; " + EndFeed;
        command.Parameters.AddWithValue("$hash", passwordHash);
        command.Parameters.AddWithValue("$uid", accountUid);
        command.ExecuteNonQuery();
    }

    public void SetDisabled(string accountUid, bool disabled)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Accounts SET Disabled = $d WHERE AccountUid = $uid;" + (disabled ? " " + EndFeed : "");
        command.Parameters.AddWithValue("$d", disabled ? 1 : 0);
        command.Parameters.AddWithValue("$uid", accountUid);
        command.ExecuteNonQuery();
    }

    /// <summary>A new password or a disabled account ends the account's calendar feed address (BRD.19): a taken-over account's feed stops.</summary>
    private const string EndFeed = "DELETE FROM CalendarFeeds WHERE AccountUid = $uid;";

    /// <summary>How user names compare (without case or surrounding spaces).</summary>
    internal static string Key(string username) => username.Trim().ToLowerInvariant();

    private Account? Find(string where, string value)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM Accounts WHERE {where}";
        command.Parameters.AddWithValue("$v", value);
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new Account(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetInt32(4) != 0, reader.GetInt32(5) != 0, reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetInt32(7) != 0,
                reader.IsDBNull(8) ? null : Account.ParseDay(reader.GetString(8)))
            : null;
    }
}
