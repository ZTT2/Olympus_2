using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// Custom window/level presets of the DICOM Viewer (glossary: custom window/level preset), owner of the
/// <c>WindowLevelPresets</c> table. Each account has its own list per modality, offered after the built-in presets.
/// <para>
/// A preset is the account's own display preference, not practice data: any signed-in account, client accounts
/// included, saves and deletes its own presets, so writes do not call <see cref="ClientAccess.EnsureCanEdit"/>, and
/// they are not audited (like saved measurements). Every query is filtered by the signed-in account's id, taken from
/// <see cref="GlobalConfig.currentUser"/> and never from a parameter, so no account reads or changes another's rows.
/// </para>
/// <para>
/// The signed-in account's rows are read once and cached by modality: <c>Presets</c> is read on every binding refresh
/// and every 1–6 key press. Save, Delete and <see cref="Reload"/> refresh the cache; a read for another account or
/// another database reloads it.
/// </para>
/// </summary>
public static class WindowPresetManager
{
    public const string Table = "WindowLevelPresets";
    public const int MaxNameLength = 40;
    public const string SignInMessage = "Sign in to save a preset.";
    public const string EmptyNameMessage = "Enter a name.";
    public const string LongNameMessage = "The name can be at most 40 characters.";
    public const string DuplicateMessage = "A preset with this name already exists.";
    public const string InvalidWindowMessage = "The window centre and width must be numbers.";
    public const string NotSavedMessage = "The preset could not be saved.";

    private static readonly object Gate = new();
    private static Dictionary<string, List<WindowPreset>> _cache = new(StringComparer.Ordinal);
    private static (int? UserId, string Database)? _cachedFor;

    /// <summary>Raised after this account's presets changed (saved or deleted).</summary>
    public static event EventHandler? Changed;

    public static void CreateTables()
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS WindowLevelPresets (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          UserID  INTEGER NOT NULL REFERENCES Users(ID),
                          Modality  TEXT NOT NULL,
                          Name  TEXT NOT NULL,
                          Centre  REAL NOT NULL,
                          Width  REAL NOT NULL,
                          CreatedAt  TEXT NOT NULL);
                      """);
        // The same name in another case is refused by the database too, not only by Save.
        Db.Execute(c, "CREATE UNIQUE INDEX IF NOT EXISTS UX_WindowLevelPresets_User_Modality_Name ON WindowLevelPresets (UserID, Modality, Name COLLATE NOCASE)");
    }

    /// <summary>The built-in presets of <paramref name="modality"/>, then the signed-in account's custom presets in the order saved.</summary>
    public static IReadOnlyList<WindowPreset> All(string modality)
    {
        var builtIn = WindowPresets.For(modality);
        var custom = Custom(modality);
        if (custom.Count == 0) return builtIn;
        var all = new List<WindowPreset>(builtIn.Count + custom.Count);
        all.AddRange(builtIn);
        all.AddRange(custom);
        return all;
    }

    /// <summary>The signed-in account's custom presets of <paramref name="modality"/> (none when nobody is signed in).</summary>
    public static IReadOnlyList<WindowPreset> Custom(string modality) =>
        Cache().TryGetValue(Key(modality), out var list) ? list : Array.Empty<WindowPreset>();

    /// <summary>
    /// Saves <paramref name="value"/> as a custom preset of the signed-in account. Returns null, or why it was refused:
    /// nobody signed in, an empty or too long name, or a name already used by a built-in preset or one of this account's
    /// presets of the same modality (any case, trimmed).
    /// </summary>
    public static string? Save(string modality, string? name, WindowLevel value)
    {
        if (CurrentUserId is not { } userId) return SignInMessage;
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0) return EmptyNameMessage;
        if (trimmed.Length > MaxNameLength) return LongNameMessage;
        var key = Key(modality);
        if (All(key).Any(p => string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase))) return DuplicateMessage;
        if (!double.IsFinite(value.Centre) || !double.IsFinite(value.Width)) return InvalidWindowMessage;   // stored as NULL, which the table refuses
        try
        {
            using var c = Db.Open();
            using var transaction = Db.BeginWrite(c);
            // The authoritative duplicate check, under the write lock (the cached list above may be stale).
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM WindowLevelPresets WHERE UserID = $user AND Modality = $modality AND Name = $name COLLATE NOCASE",
                    ("$user", userId), ("$modality", key), ("$name", trimmed)) > 0)
                return DuplicateMessage;
            Db.Execute(transaction, """
                                    INSERT INTO WindowLevelPresets (UserID, Modality, Name, Centre, Width, CreatedAt)
                                    VALUES ($user, $modality, $name, $centre, $width, $now)
                                    """,
                ("$user", userId), ("$modality", key), ("$name", trimmed), ("$centre", value.Centre), ("$width", value.Width),
                ("$now", DateTime.UtcNow));
            transaction.Commit();
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 19)   // SQLITE_CONSTRAINT: saved meanwhile elsewhere, or another constraint
        {
            Reload();
            return All(key).Any(p => string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase)) ? DuplicateMessage : NotSavedMessage;
        }
        Reload();
        Changed?.Invoke(null, EventArgs.Empty);
        return null;
    }

    /// <summary>Deletes the signed-in account's preset <paramref name="name"/>; a built-in or unknown name is ignored.</summary>
    public static void Delete(string modality, string? name)
    {
        if (CurrentUserId is not { } userId || string.IsNullOrWhiteSpace(name)) return;
        int removed;
        using (var c = Db.Open())
        {
            using var transaction = Db.BeginWrite(c);
            removed = Db.Execute(transaction,
                "DELETE FROM WindowLevelPresets WHERE UserID = $user AND Modality = $modality AND Name = $name COLLATE NOCASE",
                ("$user", userId), ("$modality", Key(modality)), ("$name", name.Trim()));
            transaction.Commit();
        }
        if (removed == 0) return;
        Reload();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Deletes an account's presets, in the transaction that deletes the account (there are no foreign-key cascades).</summary>
    public static void ForgetUser(SqliteTransaction transaction, int userId)
    {
        try
        {
            Db.Execute(transaction, "DELETE FROM WindowLevelPresets WHERE UserID = $user", ("$user", userId));
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            // A database without the table has no presets.
        }
    }

    /// <summary>Reads the signed-in account's presets again on the next use (after sign-in, a restore or a sync).</summary>
    public static void Reload()
    {
        lock (Gate) _cachedFor = null;
    }

    private static int? CurrentUserId => GlobalConfig.currentUser?.UserId;

    /// <summary>DICOM modality codes are stored upper-case ("CT", "MR").</summary>
    private static string Key(string? modality) => (modality ?? string.Empty).Trim().ToUpperInvariant();

    private static Dictionary<string, List<WindowPreset>> Cache()
    {
        var owner = (CurrentUserId, GlobalConfig.ConnectionString);
        lock (Gate)
        {
            if (_cachedFor == owner) return _cache;
            _cache = owner.CurrentUserId is { } userId ? Load(userId) : new Dictionary<string, List<WindowPreset>>(StringComparer.Ordinal);
            _cachedFor = owner;
            return _cache;
        }
    }

    private static Dictionary<string, List<WindowPreset>> Load(int userId)
    {
        var byModality = new Dictionary<string, List<WindowPreset>>(StringComparer.Ordinal);
        try
        {
            using var c = Db.Open();
            var rows = Db.Query(c, "SELECT Modality, Name, Centre, Width FROM WindowLevelPresets WHERE UserID = $user ORDER BY ID",
                r => (Modality: r.Str(0) ?? string.Empty, Preset: new WindowPreset(r.Str(1) ?? string.Empty,
                    new WindowLevel(r.Real(2) ?? 0, r.Real(3) ?? 1), IsCustom: true)),
                ("$user", userId));
            foreach (var (modality, preset) in rows)
            {
                if (!byModality.TryGetValue(modality, out var list)) byModality[modality] = list = new List<WindowPreset>();
                list.Add(preset);
            }
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            // A database from before this table answers "no custom presets".
        }
        return byModality;
    }
}
