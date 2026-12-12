using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// Second-admin approval of a test suite version (SUI.13), shared by the desktop and the sync service. When the synced
/// administrator-only setting <see cref="SettingKey"/> is "1", a draft becomes Published only when another administrator approved
/// exactly its definition: <see cref="ApprovedHashColumn"/> is <see cref="DefinitionHash"/> of the definition text, and the approver is
/// not the publisher, not the account that asked and not the draft's author. Accounts are compared by their links (local UserID,
/// Uid on the wire), never by name: a rename does not get round it. The names are for display only.
/// </summary>
public static class SuiteApprovalRules
{
    public const string Table = "TestSuiteVersions";
    public const string SettingKey = "SuitePublishApproval";
    public const string AuthorColumn = "CreatedByUserID";
    public const string RequesterColumn = "ApprovalRequestedByUserID";
    public const string ApproverColumn = "ApprovedByUserID";
    public const string ApprovedHashColumn = "ApprovedHash";
    public const string DefinitionColumn = "Definition";
    public const string StateColumn = "State";

    /// <summary>The hash an approval holds: SHA-256 of the stored definition text, lower-case hex (the service can work it out too).</summary>
    public static string DefinitionHash(string definition) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(definition)));

    /// <summary>True when this write publishes a version: Published now, and new or a Draft before.</summary>
    public static bool Publishes(JsonObject row, JsonObject? before) =>
        Text(row, StateColumn) == "Published" && (before is null || Text(before, StateColumn) == "Draft");

    /// <summary>
    /// Why publishing <paramref name="row"/> is refused while the setting is on, or null. Accounts are given as they are compared
    /// (local IDs on the desktop, Uids on the service): <paramref name="publisher"/> publishes; the others are read by the caller.
    /// </summary>
    public static string? PublishProblem(string? definition, string? approvedHash, string? publisher, string? requester, string? approver, string? author)
    {
        if (approver is null || approvedHash is null) return "Another administrator must approve this draft first.";
        if (definition is null || !string.Equals(approvedHash, DefinitionHash(definition), StringComparison.OrdinalIgnoreCase))
            return "The draft changed after its approval: ask for a new one.";
        if (approver == publisher) return "The administrator who approved the draft does not publish it: another administrator does.";
        if (approver == requester || approver == author) return "The approval must come from an administrator other than the author and the one who asked.";
        return null;
    }

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
