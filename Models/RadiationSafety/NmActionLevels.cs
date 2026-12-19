using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.RadiationSafety;

/// <summary>A nuclide's wipe-test action levels in dpm/100 cm²: in a restricted area and in an unrestricted area.</summary>
public sealed record NmActionLevel(string Nuclide, double Restricted, double Unrestricted);

/// <summary>
/// The practice's suggested wipe-test action levels per nuclide (B3.16): a synced, administrator-only setting (<c>AppSettings['NmWipeActionLevels']</c>,
/// JSON). A survey with no action level typed takes the nuclide's level from here. They are suggestions: the licence conditions decide, and an
/// administrator changes or adds them on the NM Surveys tab.
/// <para>
/// The shipped start: Tc-99m 20,000 and I-131 2,000 dpm/100 cm² in a restricted area, a tenth of that in an unrestricted area; the two levels of the
/// model survey procedure in NUREG-1556 Vol. 9 (see its App. R for which nuclides take which level). Other nuclides start with none: type the licence's.
/// </para>
/// </summary>
public static class NmActionLevels
{
    public const string Key = "NmWipeActionLevels";

    public const string Note = "Suggested; check your licence conditions (see NUREG-1556 Vol. 9, App. R).";

    public static IReadOnlyList<NmActionLevel> Defaults { get; } = [new("Tc-99m", 20_000, 2_000), new("I-131", 2_000, 200)];

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The practice's levels, the defaults when none are set or the setting is not sound.</summary>
    public static IReadOnlyList<NmActionLevel> Current() => Parse(AppSettings.Get(Key));

    public static IReadOnlyList<NmActionLevel> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Defaults;
        try
        {
            var read = JsonSerializer.Deserialize<List<NmActionLevel>>(json, Options);
            return read is not null && read.All(l => Problem(l) is null) ? read : Defaults;
        }
        catch (JsonException)
        {
            return Defaults;
        }
    }

    /// <summary>The level for a nuclide in a restricted or unrestricted area (pure over <paramref name="levels"/>), or null when the practice has none.</summary>
    public static double? For(IReadOnlyList<NmActionLevel> levels, string? nuclide, bool restricted) =>
        string.IsNullOrWhiteSpace(nuclide) ? null
        : levels.FirstOrDefault(l => string.Equals(l.Nuclide, nuclide.Trim(), StringComparison.OrdinalIgnoreCase)) is { } level ? restricted ? level.Restricted : level.Unrestricted
        : null;

    public static string? Problem(NmActionLevel level) =>
        string.IsNullOrWhiteSpace(level.Nuclide) ? "Name the nuclide."
        : !(level.Restricted > 0) || !(level.Unrestricted > 0) || level.Restricted > 1e7 || level.Unrestricted > 1e7 ? "Each level is a number of dpm/100 cm² above zero."
        : null;

    /// <summary>Adds or replaces a nuclide's levels (administrators only).</summary>
    public static void Set(NmActionLevel level) =>
        Save(Current().Where(l => !string.Equals(l.Nuclide, level.Nuclide.Trim(), StringComparison.OrdinalIgnoreCase)).Append(level with { Nuclide = level.Nuclide.Trim() })
            .OrderBy(l => l.Nuclide, StringComparer.OrdinalIgnoreCase).ToList(), level);

    /// <summary>Takes a nuclide's levels off (administrators only).</summary>
    public static void Remove(string nuclide) =>
        Save(Current().Where(l => !string.Equals(l.Nuclide, nuclide, StringComparison.OrdinalIgnoreCase)).ToList(), null);

    private static void Save(IReadOnlyList<NmActionLevel> levels, NmActionLevel? check)
    {
        ClientAccess.EnsureAdministrator("Only an administrator changes the practice's suggested action levels.");
        if (check is not null && Problem(check) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = AppSettings.Get(transaction, Key);
        var text = JsonSerializer.Serialize(levels);
        if (before == text) return;
        AppSettings.Set(transaction, Key, text);
        AuditTrail.Record(transaction, "Setting", Key, AuditTrail.Changed, Key, before is null ? "(default)" : "(changed)", "(changed)");
        transaction.Commit();
    }
}
