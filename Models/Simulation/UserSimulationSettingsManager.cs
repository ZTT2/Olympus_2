using System;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Models.Simulation;

/// <summary>
/// The signed-in account's simulation preferences (workspace, Preview Image on or off, last tab, whether the workspace
/// hint was seen), owner of <c>UserSimulationSettings</c>: one row per account, its own record in the sync catalogue
/// (group B, not client-pushable, D90). Every read and write is for the signed-in account, taken from
/// <see cref="GlobalConfig.currentUser"/> and never from a parameter. Writes call <see cref="ClientAccess.EnsureCanEdit"/>
/// (client accounts don't use simulation); preferences are not audited. The row is deleted with the account
/// (<see cref="ForgetUser"/>, called by <c>UserManager.DeleteUser</c>).
/// </summary>
public static class UserSimulationSettingsManager
{
    public const string Table = "UserSimulationSettings";

    /// <summary>The signed-in account's settings; <see cref="UserSimulationSettings.Default"/> when it has none or nobody is signed in.</summary>
    public static UserSimulationSettings Get()
    {
        if (GlobalConfig.currentUser?.UserId is not { } userId) return UserSimulationSettings.Default;
        try
        {
            return Db.Query("SELECT Layout, AutoPreview, LastTab, LayoutHintSeen FROM UserSimulationSettings WHERE UserID = $u",
                    r => new UserSimulationSettings(ParseLayout(r.Str(0)), r.Bool(1) ?? true, r.Str(2), r.Bool(3) ?? false), ("$u", userId))
                .FirstOrDefault() ?? UserSimulationSettings.Default;
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return UserSimulationSettings.Default;   // a database from before the simulation tables
        }
    }

    /// <summary>
    /// Saves <paramref name="settings"/> for the signed-in account (insert or update). Returns false when nobody is signed
    /// in. A new row's Uid is computed from the account's Uid, so two installations make one record per account.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    public static bool Save(UserSimulationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ClientAccess.EnsureCanEdit();
        if (GlobalConfig.currentUser?.UserId is not { } userId) return false;
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        var userUid = Db.Query(tx, "SELECT Uid FROM Users WHERE ID = $u", r => r.Str(0), ("$u", userId)).FirstOrDefault();
        Db.Execute(tx, """
                       INSERT INTO UserSimulationSettings (UserID, Layout, AutoPreview, LastTab, LayoutHintSeen, Uid)
                       VALUES ($u, $layout, $auto, $tab, $hint, $uid)
                       ON CONFLICT(UserID) DO UPDATE SET Layout = excluded.Layout, AutoPreview = excluded.AutoPreview,
                           LastTab = excluded.LastTab, LayoutHintSeen = excluded.LayoutHintSeen
                       """,
            ("$u", userId), ("$layout", settings.Layout.ToString()), ("$auto", settings.AutoPreview), ("$tab", settings.LastTab),
            ("$hint", settings.LayoutHintSeen), ("$uid", userUid is null ? null : SettingsUid(userUid)));
        tx.Commit();
        return true;
    }

    /// <summary>Changes only the workspace (the Workspace menu).</summary>
    public static bool SetLayout(SimulationLayout layout) => Save(Get() with { Layout = layout });

    /// <summary>The Uid of an account's settings row: computed from the account's Uid (design §4.5).</summary>
    public static string SettingsUid(string userUid) => SyncUid.Deterministic(Table, userUid);

    /// <summary>Deletes an account's settings, in the transaction that deletes the account (there are no foreign-key cascades).</summary>
    public static void ForgetUser(SqliteTransaction transaction, int userId)
    {
        try
        {
            Db.Execute(transaction, "DELETE FROM UserSimulationSettings WHERE UserID = $u", ("$u", userId));
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            // A database without the table has no settings.
        }
    }

    /// <summary>The stored layout name; an unknown or empty name (a newer version's workspace) is the Ribbon console.</summary>
    internal static SimulationLayout ParseLayout(string? stored) =>
        Enum.TryParse<SimulationLayout>(stored, ignoreCase: false, out var layout) && Enum.IsDefined(layout) ? layout : SimulationLayout.Ribbon;
}
