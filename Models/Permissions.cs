using System;
using System.Collections.Generic;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// What an account may open and do (ADM.16, D-NEW-W6ROLE). Each existing access check is one <see cref="Permission"/>; the
/// four access levels are the presets. Most permissions are fixed by access level; the ones with an
/// <see cref="PermissionInfo.OverrideKey"/> an administrator may change per physicist account (Administration › Permissions),
/// stored in the administrator-only synced column <c>Users.PermissionOverrides</c>. Not the capability fields of a reference model.
/// </summary>
public enum Permission
{
    ManageAccounts,
    PhysicistPages,
    EducationPages,
    EditRecords,
    TestUnits,
    EnterDailyQc,
    SignTests,
    DeleteTests,
    ReviewTests,
    ExportBilling,
    ApproveTasks,
    ReassignUnits
}

/// <summary>
/// One row of the permission catalogue: its label, what it covers, the access levels that have it by default (the presets),
/// and either the override key that makes it changeable per account or why it is fixed by access level.
/// </summary>
public sealed record PermissionInfo(Permission Permission, string Label, string Description, IReadOnlySet<int> Levels, string? OverrideKey,
    string? FixedReason)
{
    /// <summary>An administrator may change it on a physicist account.</summary>
    public bool Editable => OverrideKey is not null;

    /// <summary>True when the access level's preset includes it.</summary>
    public bool InPreset(int? level) => level is { } l && Levels.Contains(l);
}

/// <summary>
/// The permission catalogue and the one check every access decision goes through: <see cref="Has"/>. With no overrides, every
/// permission is exactly what the access level gave before ADM.16. Overrides count only on a physicist account (an administrator
/// keeps everything; nothing gives a trainee or client account staff work or staff data), and only for editable permissions.
/// </summary>
public static class Permissions
{
    private static readonly int[] Staff = [AccessLevels.Administrator, AccessLevels.Physicist];

    /// <summary>The access level whose accounts take overrides.</summary>
    public const int OverridableLevel = AccessLevels.Physicist;

    public static IReadOnlyList<PermissionInfo> All { get; } =
    [
        new(Permission.ManageAccounts, "Manage accounts and settings",
            "The Administration page: accounts, permissions, practice settings, backups and sync.",
            Set(AccessLevels.Administrator), null, "Always administrators only."),
        new(Permission.PhysicistPages, "Physicist pages",
            "Dashboard, Equipment Manager, QC, Follow-ups, Test Equipment, Shielding, Dosimetry and every site's records.",
            Set(Staff), null, "Decides which records the sync service sends to the account."),
        new(Permission.EducationPages, "Education and training pages",
            "Sim Rad, Sim Physics, Sim Med, CBT, Resources and the DICOM Viewer.",
            Set(AccessLevels.Administrator, AccessLevels.Physicist, AccessLevels.Trainee), null, "The sync service decides education writes by access level."),
        new(Permission.EditRecords, "Add and change records",
            "Sites, units, shielding designs, reports and the other practice records.",
            Set(Staff), null, "The sync service accepts these changes from administrators and physicists only."),
        new(Permission.TestUnits, "Test units",
            "Start and save Draft and Complete tests. A trainee needs a supervisor.",
            Set(AccessLevels.Administrator, AccessLevels.Physicist, AccessLevels.Trainee), null, "Set by access level and a trainee's supervisor."),
        new(Permission.EnterDailyQc, "Enter Daily QC",
            "Add Daily QC records. A client account needs \"Can enter Daily QC\" in its account.",
            Set(AccessLevels.Administrator, AccessLevels.Physicist, AccessLevels.Client), null, "Set per client account with \"Can enter Daily QC\"."),
        new(Permission.SignTests, "Sign and amend tests",
            "Sign a completed test, and amend a signed one.",
            Set(Staff), PermissionOverrides.SignTests, null),
        new(Permission.DeleteTests, "Delete tests",
            "Delete an unsigned test, and delete a unit that has tests.",
            Set(Staff), PermissionOverrides.DeleteTests, null),
        new(Permission.ReviewTests, "Approve peer reviews",
            "Approve or return another physicist's test. A supervisor always reviews its trainee's tests.",
            Set(Staff), PermissionOverrides.ReviewTests, null),
        new(Permission.ExportBilling, "Export billing",
            "Billing Export, Mileage Export and the Unbilled visits list on the Dashboard.",
            Set(Staff), PermissionOverrides.ExportBilling, null),
        new(Permission.ApproveTasks, "Approve board tasks",
            "Approve a completed task on Boards.",
            Set(AccessLevels.Administrator), PermissionOverrides.ApproveTasks, null),
        new(Permission.ReassignUnits, "Reassign units",
            "Give all of a site's units another primary physicist (Workload, Reassign).",
            Set(AccessLevels.Administrator), PermissionOverrides.ReassignUnits, null),
    ];

    private static IReadOnlySet<int> Set(params int[] levels) => levels.ToHashSet();

    public static PermissionInfo Info(Permission permission) => All.First(p => p.Permission == permission);

    /// <summary>
    /// True when the account has the permission: its access level's preset, a client's "Can enter Daily QC" and a trainee's supervisor
    /// as before, then, on a physicist account, its override of an editable permission. Nobody (null) has nothing.
    /// </summary>
    public static bool Has(User? user, Permission permission)
    {
        if (user is null) return false;
        var level = user.AccessLevel;
        var preset = permission switch
        {
            Permission.TestUnits => AccessLevels.CanUsePhysicistApplications(level) || (level == AccessLevels.Trainee && user.SupervisorId is not null),
            Permission.EnterDailyQc => AccessLevels.CanUsePhysicistApplications(level) || (level == AccessLevels.Client && user.CanEnterDailyQc),
            _ => Info(permission).InPreset(level)
        };
        if (level != OverridableLevel || Info(permission).OverrideKey is not { } key) return preset;
        return PermissionOverrides.Parse(user.PermissionOverrides).TryGetValue(key, out var allowed) ? allowed : preset;
    }

    /// <summary>
    /// The signed-in account has the permission. Nobody signed in (start-up, the test suite) is allowed, like
    /// <see cref="ClientAccess.EnsureCanEdit()"/>.
    /// </summary>
    public static bool Allows(Permission permission) => GlobalConfig.currentUser is not { } user || Has(user, permission);

    /// <summary>Throws when the signed-in account lacks the permission (nobody signed in may).</summary>
    public static void Ensure(Permission permission, string message)
    {
        if (!Allows(permission)) throw new UnauthorizedAccessException(message);
    }

    /// <summary>The account's overrides by permission (allowed or not), for the editable permissions it changes.</summary>
    public static IReadOnlyDictionary<Permission, bool> OverridesOf(User user)
    {
        var stored = PermissionOverrides.Parse(user.PermissionOverrides);
        return All.Where(p => p.OverrideKey is { } k && stored.ContainsKey(k)).ToDictionary(p => p.Permission, p => stored[p.OverrideKey!]);
    }

    /// <summary>The stored text of overrides (null for none); values equal to the account's preset are dropped.</summary>
    public static string? Format(int? level, IReadOnlyDictionary<Permission, bool> overrides)
    {
        var keys = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var (permission, allowed) in overrides)
            if (Info(permission) is { OverrideKey: { } key } info && info.InPreset(level) != allowed) keys[key] = allowed;
        return PermissionOverrides.Format(keys);
    }

    /// <summary>The audit text of stored overrides: "Sign and amend tests: No; Approve board tasks: Yes", or null for none.</summary>
    public static string? Describe(string? stored)
    {
        var parsed = PermissionOverrides.Parse(stored);
        var parts = All.Where(p => p.OverrideKey is { } k && parsed.ContainsKey(k))
            .Select(p => $"{p.Label}: {(parsed[p.OverrideKey!] ? "Yes" : "No")}").ToArray();
        return parts.Length == 0 ? null : string.Join("; ", parts);
    }

    public const string SignRefusal = "Your account can't sign or amend tests. Ask an administrator to change your permissions.";
    public const string DeleteRefusal = "Your account can't delete tests. Ask an administrator to change your permissions.";
    public const string ReviewRefusal = "Your account can't approve peer reviews. Ask an administrator to change your permissions.";
}
