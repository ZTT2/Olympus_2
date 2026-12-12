using System;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>Where a draft suite version stands with Second-admin approval (SUI.13).</summary>
public sealed record SuiteApproval(string? RequestedBy, DateTime? RequestedDate, string? ApprovedBy, DateTime? ApprovedDate, bool ApprovalIsCurrent)
{
    public static SuiteApproval None { get; } = new(null, null, null, null, false);

    public bool IsRequested => RequestedBy is not null;

    /// <summary>Approved by another administrator, and the draft has not changed since.</summary>
    public bool IsApproved => ApprovedBy is not null && ApprovalIsCurrent;

    /// <summary>Asked for and not (or no longer) approved: another administrator approves it in the Publish sheet.</summary>
    public bool IsWaiting => IsRequested && !IsApproved;

    /// <summary>"Approved by jlee on 2026-12-12", "Asked of the other administrators by achen on …", or "Not asked for yet".</summary>
    public string Text => IsApproved
        ? $"Approved by {ApprovedBy} on {ApprovedDate?.ToLocalTime().ToIsoDay()}"
        : ApprovedBy is not null
            ? $"Approved by {ApprovedBy}, but the draft changed since: ask again"
            : IsRequested
                ? $"Waiting for another administrator: asked by {RequestedBy} on {RequestedDate?.ToLocalTime().ToIsoDay()}"
                : "Not asked for yet";
}

/// <summary>
/// Second-admin publish approval (SUI.13): when the practice setting <see cref="SettingKey"/> is on, a draft suite version is
/// published only after another administrator approved exactly its current content (the content hash of the draft when approved).
/// The draft's author asks (<see cref="Request"/>), another administrator reads the diff and impact in the Publish sheet and
/// approves (<see cref="Approve"/>), and then any administrator but the approver publishes. A change to the draft after the
/// approval makes it stale. The approval travels on the draft row (columns of <c>TestSuiteVersions</c>, synced with it) and stays
/// on the published version as its record. The gate is the app's: the sync service does not check it (D-NEW-W6L1), as any
/// administrator may turn the setting off.
/// </summary>
public static class SuiteApprovals
{
    /// <summary>The synced, administrator-only <c>AppSettings</c> key: "1" when publishing a suite needs a second administrator.</summary>
    public const string SettingKey = "SuitePublishApproval";

    internal static void EnsureColumns(SqliteConnection connection) =>
        Db.EnsureColumns(connection, "TestSuiteVersions", ("ApprovalRequestedBy", "TEXT"), ("ApprovalRequestedDate", "TEXT"),
            ("ApprovedBy", "TEXT"), ("ApprovedDate", "TEXT"), ("ApprovedHash", "TEXT"));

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

    private static SuiteApproval Read(SqliteConnection connection, SqliteTransaction? transaction, int versionId)
    {
        const string sql = "SELECT ApprovalRequestedBy, ApprovalRequestedDate, ApprovedBy, ApprovedDate, ApprovedHash, Definition FROM TestSuiteVersions WHERE ID = $id";
        static SuiteApproval Map(SqliteDataReader r) => new(r.Str(0), r.Date(1), r.Str(2), r.Date(3),
            r.Str(4) is { } hash && string.Equals(hash, SuiteManager.ComputeStoredHash(r.GetString(5)), StringComparison.OrdinalIgnoreCase));
        return (transaction is null ? Db.Query(connection, sql, Map, ("$id", versionId)) : Db.Query(transaction, sql, Map, ("$id", versionId)))
            .FirstOrDefault() ?? SuiteApproval.None;
    }

    private static string Me => GlobalConfig.currentUser?.Username ?? throw new InvalidOperationException("Sign in first.");

    /// <summary>The signed-in administrator asks the other administrators to approve the draft (clears an earlier approval).</summary>
    public static void Request(int versionId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can ask for a suite approval.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireDraft(transaction, versionId);
        Db.Execute(transaction, """
                                UPDATE TestSuiteVersions SET ApprovalRequestedBy = $by, ApprovalRequestedDate = $at, ApprovedBy = NULL, ApprovedDate = NULL,
                                    ApprovedHash = NULL WHERE ID = $id AND State = 'Draft'
                                """, ("$by", Me), ("$at", DateTime.UtcNow), ("$id", versionId));
        AuditTrail.Record(transaction, "TestSuiteVersion", versionId.ToString(CultureInfo.InvariantCulture), "Approval requested");
        transaction.Commit();
    }

    /// <summary>Why the signed-in administrator may not approve the draft now, or null.</summary>
    public static string? ApproveProblem(SuiteApproval approval, string? me) =>
        !approval.IsRequested ? "Nobody has asked for this draft to be approved yet."
        : string.Equals(approval.RequestedBy, me, StringComparison.OrdinalIgnoreCase) ? "Another administrator approves a draft you asked about."
        : approval.IsApproved ? "This draft is approved already."
        : null;

    /// <summary>Why the signed-in administrator may not publish the draft now (setting on), or null.</summary>
    public static string? PublishProblem(SuiteApproval approval, string? me) =>
        !approval.IsApproved ? "Another administrator must approve this draft first."
        : string.Equals(approval.ApprovedBy, me, StringComparison.OrdinalIgnoreCase) ? "The administrator who approved the draft does not publish it: another administrator does."
        : null;

    /// <summary>The signed-in administrator approves the draft as it is now (audited). Refused by <see cref="ApproveProblem"/>.</summary>
    public static void Approve(int versionId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can approve a suite.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireDraft(transaction, versionId);
        if (ApproveProblem(Read(connection, transaction, versionId), Me) is { } problem) throw new SuiteLifecycleException(problem);
        var definition = Db.Query(transaction, "SELECT Definition FROM TestSuiteVersions WHERE ID = $id", r => r.GetString(0), ("$id", versionId)).First();
        Db.Execute(transaction, "UPDATE TestSuiteVersions SET ApprovedBy = $by, ApprovedDate = $at, ApprovedHash = $h WHERE ID = $id AND State = 'Draft'",
            ("$by", Me), ("$at", DateTime.UtcNow), ("$h", SuiteManager.ComputeStoredHash(definition)), ("$id", versionId));
        AuditTrail.Record(transaction, "TestSuiteVersion", versionId.ToString(CultureInfo.InvariantCulture), "Approved");
        transaction.Commit();
    }

    /// <summary>In the publish transaction: refuses when the setting is on and the draft is not approved for the publisher.</summary>
    internal static void CheckPublish(SqliteConnection connection, SqliteTransaction transaction, int versionId)
    {
        if (AppSettings.Get(transaction, SettingKey) != "1") return;
        if (PublishProblem(Read(connection, transaction, versionId), GlobalConfig.currentUser?.Username) is { } problem)
            throw new SuiteLifecycleException(problem);
    }

    private static void RequireDraft(SqliteTransaction transaction, int versionId)
    {
        var state = Db.Query(transaction, "SELECT State FROM TestSuiteVersions WHERE ID = $id", r => r.GetString(0), ("$id", versionId)).FirstOrDefault()
                    ?? throw new SuiteLifecycleException("There is no such suite version.");
        if (state != SuiteStates.Draft) throw new SuiteLifecycleException("Only a draft is approved.");
    }
}
