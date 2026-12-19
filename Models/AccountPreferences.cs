using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// Work defaults (SET.09, Settings › Work defaults): what a staff account's new work starts with. Every value is optional
/// (null = the app's own default).
/// </summary>
public sealed record WorkDefaults
{
    /// <summary>The usual start of a working day ("08:30"): a new task or visit starts at this time instead of 09:00.</summary>
    public TimeSpan? StartTime { get; init; }

    /// <summary>The amount paid per mile driven: the Mileage Export adds an Amount column with it.</summary>
    public double? MileageRate { get; init; }

    /// <summary>The name of the favourite equipment kit: the testing dialog's Use Kit picks it first when it fits the unit.</summary>
    public string? FavouriteKit { get; init; }

    /// <summary>When true, opening an editable test session starts the session timer automatically.</summary>
    public bool AutoStartTestTimer { get; init; }

    public static WorkDefaults None { get; } = new();

    [JsonIgnore]
    public bool IsEmpty => StartTime is null && MileageRate is null && string.IsNullOrWhiteSpace(FavouriteKit) && !AutoStartTestTimer;

    /// <summary>The start of a new task on <paramref name="day"/>: the usual start time, else 09:00.</summary>
    public DateTime StartOn(DateTime day) => day.Date + (StartTime ?? TimeSpan.FromHours(9));

    /// <summary>"08:30" for a typed "8:30", "0830" or "08.30"; null for empty text; false for text that is not a time of day.</summary>
    public static bool TryParseTime(string? text, out TimeSpan? time)
    {
        time = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        var t = text.Trim().Replace('.', ':');
        if (!t.Contains(':') && t.Length is 3 or 4) t = t[..^2] + ":" + t[^2..];
        if (!TimeSpan.TryParseExact(t, ["h\\:mm", "hh\\:mm"], CultureInfo.InvariantCulture, out var parsed)
            || parsed < TimeSpan.Zero || parsed >= TimeSpan.FromDays(1)) return false;
        time = parsed;
        return true;
    }

    public static string TimeText(TimeSpan? time) => time is { } t ? t.ToString("hh\\:mm", CultureInfo.InvariantCulture) : string.Empty;
}

/// <summary>
/// An account's preferences that follow it to every computer (table <c>AccountPreferences</c>, synced, staff only, one row per
/// account): the roaming appearance (SET.17, the JSON of Settings › Appearance and the text size, present only while the account
/// chose "Follow my account") and the work defaults (SET.09, JSON). Every read and write is for the signed-in account, taken from
/// <see cref="GlobalConfig.currentUser"/>; client accounts neither read nor write it (their preferences stay per computer).
/// Preferences are not audited. The row goes with its account (<see cref="ForgetUser"/>, called by <c>UserManager.DeleteUser</c>).
/// </summary>
public static class AccountPreferences
{
    public const string Table = "AccountPreferences";

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static void CreateTables()
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS AccountPreferences (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          UserID  INTEGER NOT NULL UNIQUE,
                          Appearance  TEXT,
                          WorkDefaults  TEXT,
                          ModifiedAt  TEXT);
                      """);
    }

    /// <summary>The signed-in staff account's id, or null (nobody signed in, or a client account).</summary>
    private static int? StaffUserId =>
        GlobalConfig.currentUser is { UserId: { } id } user && !ClientAccess.IsClient(user) ? id : null;

    /// <summary>The roaming appearance JSON of the signed-in account, or null when it keeps its appearance per computer.</summary>
    public static string? Appearance() => Read("Appearance");

    /// <summary>The signed-in account's work defaults (<see cref="WorkDefaults.None"/> when it has none).</summary>
    public static WorkDefaults Work()
    {
        if (Read("WorkDefaults") is not { } json) return WorkDefaults.None;
        try
        {
            return JsonSerializer.Deserialize<WorkDefaults>(json, Json) ?? WorkDefaults.None;
        }
        catch (JsonException)
        {
            return WorkDefaults.None;   // a newer version's shape: the app's own defaults
        }
    }

    /// <summary>Sets (or with null clears) the signed-in account's roaming appearance. False when no staff account is signed in.</summary>
    public static bool SaveAppearance(string? json) => Write("Appearance", string.IsNullOrWhiteSpace(json) ? null : json);

    /// <summary>Saves the signed-in account's work defaults. False when no staff account is signed in.</summary>
    public static bool SaveWork(WorkDefaults defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        return Write("WorkDefaults", defaults.IsEmpty ? null : JsonSerializer.Serialize(defaults with
        {
            FavouriteKit = defaults.FavouriteKit.NullIfBlank()
        }, Json));
    }

    private static string? Read(string column)
    {
        if (StaffUserId is not { } userId) return null;
        try
        {
            return Db.Query($"SELECT {column} FROM AccountPreferences WHERE UserID = $u", r => r.Str(0), ("$u", userId)).FirstOrDefault();
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return null;
        }
    }

    private static bool Write(string column, string? value)
    {
        if (StaffUserId is not { } userId) return false;
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var userUid = Db.Query(tx, "SELECT Uid FROM Users WHERE ID = $u", r => r.Str(0), ("$u", userId)).FirstOrDefault();
        Db.Execute(tx, $"""
                        INSERT INTO AccountPreferences (UserID, {column}, ModifiedAt, Uid) VALUES ($u, $v, $now, $uid)
                        ON CONFLICT(UserID) DO UPDATE SET {column} = excluded.{column}, ModifiedAt = excluded.ModifiedAt
                        """,
            ("$u", userId), ("$v", value), ("$now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)),
            ("$uid", userUid is null ? null : RowUid(userUid)));
        tx.Commit();
        return true;
    }

    /// <summary>The Uid of an account's row: computed from the account's Uid, so two installations make one record per account.</summary>
    public static string RowUid(string userUid) => SyncUid.Deterministic(Table, userUid);

    /// <summary>Deletes an account's preferences, in the transaction that deletes the account.</summary>
    public static void ForgetUser(SqliteTransaction transaction, int userId)
    {
        try
        {
            Db.Execute(transaction, "DELETE FROM AccountPreferences WHERE UserID = $u", ("$u", userId));
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            // A database without the table has no preferences.
        }
    }
}
