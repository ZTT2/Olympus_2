using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// An account's permission overrides (ADM.16, D-NEW-W6ROLE; Zack, 2026-12-11: "editable capabilities, the four access levels
/// kept as presets"): the administrator-only <c>Users</c> column <see cref="Column"/> lists each changed permission as
/// <c>+Key</c> (allowed) or <c>-Key</c> (not allowed), separated by spaces, on top of the account's access level. Only the keys of
/// <see cref="Editable"/> count, and only on a physicist account (<see cref="AppliesTo"/>): an administrator always has every
/// permission, and a trainee or client account never gets staff work or staff data from an override. The desktop reads the column
/// in <c>Permissions.Has</c>; the sync service reads the pushing account's synced column for the keys it enforces
/// (<see cref="ServiceEnforced"/>).
/// </summary>
public static class PermissionOverrides
{
    /// <summary>The <c>Users</c> column (administrator-only, synced).</summary>
    public const string Column = "PermissionOverrides";

    public const string SignTests = "SignTests";
    public const string DeleteTests = "DeleteTests";
    public const string ReviewTests = "ReviewTests";
    public const string ExportBilling = "ExportBilling";
    public const string ApproveTasks = "ApproveTasks";
    public const string ReassignUnits = "ReassignUnits";

    /// <summary>The permissions an administrator may change per account; every other permission is fixed by access level.</summary>
    public static IReadOnlyList<string> Editable { get; } = [SignTests, DeleteTests, ReviewTests, ExportBilling, ApproveTasks, ReassignUnits];

    /// <summary>The overridden permissions the sync service checks again on push (the rest decide nothing on the service).</summary>
    public static IReadOnlyList<string> ServiceEnforced { get; } = [SignTests, DeleteTests, ReviewTests];

    /// <summary>The access level, by the service's name, whose accounts take overrides: Physicist.</summary>
    public const string AppliesTo = "Physicist";

    /// <summary>The overrides a stored text names: key → allowed. Unknown keys, blanks and repeats (the last wins) are dropped.</summary>
    public static IReadOnlyDictionary<string, bool> Parse(string? text)
    {
        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text)) return result;
        foreach (var part in text.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Length < 2 || part[0] is not ('+' or '-')) continue;
            var key = part[1..];
            if (Editable.Contains(key, StringComparer.Ordinal)) result[key] = part[0] == '+';
        }
        return result;
    }

    /// <summary>The stored text of a set of overrides, in the order of <see cref="Editable"/>; null when there are none.</summary>
    public static string? Format(IReadOnlyDictionary<string, bool> overrides)
    {
        var parts = Editable.Where(overrides.ContainsKey).Select(k => (overrides[k] ? "+" : "-") + k).ToArray();
        return parts.Length == 0 ? null : string.Join(' ', parts);
    }

    /// <summary>True when the stored text takes <paramref name="key"/> away (<c>-Key</c>).</summary>
    public static bool Denies(string? text, string key) => Parse(text).TryGetValue(key, out var allowed) && !allowed;

    /// <summary>True when a synced <c>Users</c> row takes <paramref name="key"/> away (the column read as text; missing reads as none).</summary>
    public static bool Denies(JsonObject userRow, string key) =>
        userRow[Column] is JsonValue value && value.TryGetValue<string>(out var text) && Denies(text, key);
}
