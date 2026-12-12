using System;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>Where a draft suite version stands with Second-admin approval (SUI.13). The IDs are the accounts; the names are for display.</summary>
public sealed record SuiteApproval(string? RequestedBy, int? RequestedById, DateTime? RequestedDate, string? ApprovedBy, int? ApprovedById,
    DateTime? ApprovedDate, int? AuthorId, bool ApprovalIsCurrent)
{
    public static SuiteApproval None { get; } = new(null, null, null, null, null, null, null, false);

    public bool IsRequested => RequestedById is not null;

    /// <summary>Approved by another administrator, and the draft has not changed since.</summary>
    public bool IsApproved => ApprovedById is not null && ApprovalIsCurrent;

    /// <summary>Asked for and not (or no longer) approved: another administrator approves it in the Publish sheet.</summary>
    public bool IsWaiting => IsRequested && !IsApproved;

    /// <summary>"Approved by jlee on 2026-12-12", "Waiting for another administrator: asked by …", or "Not asked for yet".</summary>
    public string Text => IsApproved
        ? $"Approved by {ApprovedBy} on {ApprovedDate?.ToLocalTime().ToIsoDay()}"
        : ApprovedById is not null
            ? $"Approved by {ApprovedBy}, but the draft changed since: ask again"
            : IsRequested
                ? $"Waiting for another administrator: asked by {RequestedBy} on {RequestedDate?.ToLocalTime().ToIsoDay()}"
                : "Not asked for yet";
}

/// <summary>
/// Second-admin publish approval (SUI.13): when the practice setting <see cref="SettingKey"/> is on, a draft suite version is
/// published only after another administrator approved exactly its current definition (<see cref="SuiteApprovalRules"/>). The
/// draft's author asks (<see cref="Request"/>), another administrator, not the author, reads the diff and impact in the Publish
/// sheet and approves (<see cref="Approve"/>), and then an administrator other than the approver publishes. A change to the draft
/// after the approval makes it stale. Accounts are compared by UserID, never by name. The approval travels on the draft row and
/// stays on the published version as its record; the sync service applies the same rules to a pushed publish.
/// </summary>
public static class SuiteApprovals
{
    /// <summary>The synced, administrator-only <c>AppSettings</c> key: "1" when publishing a suite needs a second administrator.</summary>
    public const string SettingKey = SuiteApprovalRules.SettingKey;

    internal static void EnsureColumns(SqliteConnection connection) =>
        Db.EnsureColumns(connection, "TestSuiteVersions", (SuiteApprovalRules.AuthorColumn, "INTEGER"), ("ApprovalRequestedBy", "TEXT"),
            (SuiteApprovalRules.RequesterColumn, "INTEGER"), ("ApprovalRequestedDate", "TEXT"), ("ApprovedBy", "TEXT"),
            (SuiteApprovalRules.ApproverColumn, "INTEGER"), ("ApprovedDate", "TEXT"), ("ApprovedHash", "TEXT"));

    /// <summary>True when publishing a suite needs another administrator's approval (off while <c>AppSettings</c> does not exist).</summary>
    public static bool IsRequired()
    {
        try
        {
            return AppSettings.Get(SettingKey) == "1";
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return false;
        }
    }

    /// <summary>Turns the practice setting on or off (administrators only, audited).</summary>
    public static void SetRequired(bool required)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change who approves a suite.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        AppSettings.Set(transaction, SettingKey, required ? "1" : null);
        AuditTrail.Record(transaction, "AppSetting", SettingKey, "Changed", newValue: required ? "Second administrator approves" : "Off");
        transaction.Commit();
    }

    /// <summary>The approval state of a suite version (None for an unknown one).</summary>
    public static SuiteApproval Of(int versionId)
    {
        using var connection = Db.Open();
        return Read(connection, null, versionId);
    }

    private const string ReadSql =
        "SELECT ApprovalRequestedBy, ApprovalRequestedByUserID, ApprovalRequestedDate, ApprovedBy, ApprovedByUserID, ApprovedDate, CreatedByUserID, " +
        "ApprovedHash, Definition FROM TestSuiteVersions WHERE ID = $id";

    private static SuiteApproval Map(SqliteDataReader r) => new(r.Str(0), r.Int(1), r.Date(2), r.Str(3), r.Int(4), r.Date(5), r.Int(6),
        r.Str(7) is { } hash && string.Equals(hash, SuiteApprovalRules.DefinitionHash(r.GetString(8)), StringComparison.OrdinalIgnoreCase));

    private static SuiteApproval Read(SqliteConnection connection, SqliteTransaction? transaction, int versionId) =>
        (transaction is null ? Db.Query(connection, ReadSql, Map, ("$id", versionId)) : Db.Query(transaction, ReadSql, Map, ("$id", versionId)))
        .FirstOrDefault() ?? SuiteApproval.None;

    /// <summary>The signed-in account's UserID (a stored account; an unsaved one can't take part).</summary>
    public static int? MyId => GlobalConfig.currentUser?.UserId;

    private static int Me => MyId ?? throw new SuiteLifecycleException("Sign in with a saved administrator account first.");

    /// <summary>The signed-in administrator asks the other administrators to approve the draft (clears an earlier approval).</summary>
    public static void Request(int versionId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can ask for a suite approval.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireDraft(transaction, versionId);
        Db.Execute(transaction, """
                                UPDATE TestSuiteVersions SET ApprovalRequestedBy = $by, ApprovalRequestedByUserID = $byId, ApprovalRequestedDate = $at,
                                    ApprovedBy = NULL, ApprovedByUserID = NULL, ApprovedDate = NULL, ApprovedHash = NULL WHERE ID = $id AND State = 'Draft'
                                """, ("$by", AuditTrail.CurrentUserName), ("$byId", Me), ("$at", DateTime.UtcNow), ("$id", versionId));
        AuditTrail.Record(transaction, "TestSuiteVersion", versionId.ToString(CultureInfo.InvariantCulture), "Approval requested");
        transaction.Commit();
    }

    /// <summary>Why the account <paramref name="me"/> may not approve the draft now, or null.</summary>
    public static string? ApproveProblem(SuiteApproval approval, int? me) =>
        !approval.IsRequested ? "Nobody has asked for this draft to be approved yet."
        : me is null ? "Sign in with a saved administrator account first."
        : approval.RequestedById == me ? "Another administrator approves a draft you asked about."
        : approval.AuthorId == me ? "Another administrator approves a draft you wrote."
        : approval.IsApproved ? "This draft is approved already."
        : null;

    /// <summary>Why the account <paramref name="me"/> may not publish the draft now (setting on), or null.</summary>
    public static string? PublishProblem(SuiteApproval approval, int? me) =>
        !approval.IsApproved ? "Another administrator must approve this draft first."
        : approval.ApprovedById == me ? "The administrator who approved the draft does not publish it: another administrator does."
        : null;

    /// <summary>The signed-in administrator approves the draft as it is now (audited). Refused by <see cref="ApproveProblem"/>.</summary>
    public static void Approve(int versionId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can approve a suite.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireDraft(transaction, versionId);
        if (ApproveProblem(Read(connection, transaction, versionId), MyId) is { } problem) throw new SuiteLifecycleException(problem);
        var definition = Db.Query(transaction, "SELECT Definition FROM TestSuiteVersions WHERE ID = $id", r => r.GetString(0), ("$id", versionId)).First();
        Db.Execute(transaction, """
                                UPDATE TestSuiteVersions SET ApprovedBy = $by, ApprovedByUserID = $byId, ApprovedDate = $at, ApprovedHash = $h
                                WHERE ID = $id AND State = 'Draft'
                                """, ("$by", AuditTrail.CurrentUserName), ("$byId", Me), ("$at", DateTime.UtcNow),
            ("$h", SuiteApprovalRules.DefinitionHash(definition)), ("$id", versionId));
        AuditTrail.Record(transaction, "TestSuiteVersion", versionId.ToString(CultureInfo.InvariantCulture), "Approved");
        transaction.Commit();
    }

    /// <summary>In the publish transaction: refuses when the setting is on and the draft is not approved for the publisher.</summary>
    internal static void CheckPublish(SqliteConnection connection, SqliteTransaction transaction, int versionId)
    {
        if (AppSettings.Get(transaction, SettingKey) != "1") return;
        var a = Read(connection, transaction, versionId);
        if (PublishProblem(a, MyId) is { } problem) throw new SuiteLifecycleException(problem);
        if (a.ApprovedById == a.RequestedById || a.ApprovedById == a.AuthorId)
            throw new SuiteLifecycleException("The approval must come from an administrator other than the author and the one who asked.");
    }

    private static void RequireDraft(SqliteTransaction transaction, int versionId)
    {
        var state = Db.Query(transaction, "SELECT State FROM TestSuiteVersions WHERE ID = $id", r => r.GetString(0), ("$id", versionId)).FirstOrDefault()
                    ?? throw new SuiteLifecycleException("There is no such suite version.");
        if (state != SuiteStates.Draft) throw new SuiteLifecycleException("Only a draft is approved.");
    }
}
