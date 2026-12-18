using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing;

/// <summary>One amendment of a signed test session, read from the audit trail: <see cref="FromVersion"/> became <see cref="ToVersion"/>.</summary>
public sealed record SessionAmendment(int FromVersion, int ToVersion, DateTime At, string UserName, string? Reason);

/// <summary>
/// One difference between two versions of a signed test session (the amendment diff, glossary): a test (empty <see cref="TestId"/>
/// for the test session's own fields), what changed (Result, Status, a reading…), the value before and after, and the newest
/// amendment in the range that changed it.
/// </summary>
public sealed record AmendmentChange(string TestId, string TestName, string Item, string? Before, string? After, SessionAmendment ChangedIn)
{
    public bool IsSessionField => TestId.Length == 0;
    public bool IsStatus => Item is AmendmentDiff.StatusItem or AmendmentDiff.OverallItem;
}

/// <summary>
/// Rebuilds what an amendment changed from the audit trail. Every save of a test session writes, at one moment, the session's
/// changed fields (entity <c>TestSession</c>), each result's changed fields (entity <c>TestResult</c>, id <c>{session}/{test}</c>,
/// the readings as the whole <c>Inputs</c> JSON) and, for a signed test, the Amended Version and Reason entries. Grouping by that
/// moment gives each amendment's changes, so no copy of the signed results is kept. Pure.
/// </summary>
public static class AmendmentDiff
{
    public const string SessionEntity = "TestSession";
    public const string ResultEntity = "TestResult";
    public const string SessionRowName = "Test session";
    public const string StatusItem = "Status";
    public const string OverallItem = "Overall result";
    public const string TestItem = "Test";
    public const string Added = "Added";
    public const string Removed = "Removed";
    public const string Included = "Included";

    private static readonly IReadOnlyDictionary<string, string> ResultFields = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ResultValue"] = "Result", ["Status"] = StatusItem, ["LimitMin"] = "Lower limit", ["LimitMax"] = "Upper limit", ["Notes"] = "Notes",
    };

    private static readonly IReadOnlyDictionary<string, string> SessionFields = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["TestDate"] = "Test date", ["TestType"] = "Test type", ["Physicist"] = "Physicist", ["ProtocolName"] = "Protocol",
        ["ProtocolVersion"] = "Protocol version", ["Status"] = "Test status", ["OverallResult"] = OverallItem, ["Notes"] = "Test notes",
        ["Instruments"] = "Test equipment", ["FormulaRules"] = "Formula rules",
    };

    /// <summary>The session's amendments, oldest first.</summary>
    public static IReadOnlyList<SessionAmendment> Amendments(IEnumerable<AuditEntry> entries)
    {
        var list = entries.ToList();
        var result = new List<SessionAmendment>();
        foreach (var v in list.Where(e => IsAmended(e, "Version")))
        {
            if (!int.TryParse(v.OldValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var from) ||
                !int.TryParse(v.NewValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var to)) continue;
            var reason = list.FirstOrDefault(e => IsAmended(e, "Reason") && e.At == v.At)?.NewValue;
            result.Add(new SessionAmendment(from, to, v.At, v.UserName, reason));
        }

        return result.OrderBy(a => a.ToVersion).ThenBy(a => a.At).ToList();
    }

    /// <summary>The amendments that made the versions after <paramref name="fromVersion"/> up to <paramref name="toVersion"/>.</summary>
    public static IReadOnlyList<SessionAmendment> AmendmentsBetween(IEnumerable<AuditEntry> entries, int fromVersion, int toVersion)
    {
        var (low, high) = fromVersion <= toVersion ? (fromVersion, toVersion) : (toVersion, fromVersion);
        return Amendments(entries).Where(a => a.ToVersion > low && a.ToVersion <= high).ToList();
    }

    /// <summary>
    /// Every difference between version <paramref name="fromVersion"/> and <paramref name="toVersion"/> (either order; the older is
    /// "before"): the test session's fields first, then the tests in <paramref name="currentTests"/>' order (the session as it is now),
    /// then tests no longer in it. A value changed and changed back shows nothing; a test added and removed again shows nothing.
    /// </summary>
    public static IReadOnlyList<AmendmentChange> Between(IEnumerable<AuditEntry> entries, int fromVersion, int toVersion,
        IReadOnlyList<(string TestId, string TestName)>? currentTests = null)
    {
        var list = entries.ToList();
        var amendments = AmendmentsBetween(list, fromVersion, toVersion)
            .GroupBy(a => a.At).ToDictionary(g => g.Key, g => g.Last());
        var tracks = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, name) in currentTests ?? Array.Empty<(string, string)>())
        {
            names.TryAdd(id, name);
            order.TryAdd(id, order.Count);
        }

        foreach (var e in list.Where(e => e.Action != AuditTrail.Amended && amendments.ContainsKey(e.At)).OrderBy(e => e.At).ThenBy(e => e.Id))
        {
            var amendment = amendments[e.At];
            string testId;
            if (e.Entity == SessionEntity) testId = string.Empty;
            else if (e.Entity == ResultEntity && e.EntityId.IndexOf('/') is var slash and > 0) testId = e.EntityId[(slash + 1)..];
            else continue;

            if (!tracks.TryGetValue(testId, out var track)) tracks[testId] = track = new Track();
            if (e.Action == AuditTrail.Created)
            {
                track.ExistedBefore ??= false;
                track.ExistsAfter = true;
                track.Membership = amendment;
                if (e.NewValue is { } n) names.TryAdd(testId, n);
            }
            else if (e.Action == AuditTrail.Deleted)
            {
                track.ExistedBefore ??= true;
                track.ExistsAfter = false;
                track.Membership = amendment;
                if (e.OldValue is { } o) names.TryAdd(testId, o);
            }
            else if (e.Action == AuditTrail.Changed && e.Field is { } field)
            {
                track.ExistedBefore ??= true;
                track.ExistsAfter = true;
                if (!track.Fields.TryGetValue(field, out var f)) track.Fields[field] = f = new FieldTrack(e.OldValue);
                f.Last = e.NewValue;
                f.ChangedIn = amendment;
            }
        }

        var changes = new List<AmendmentChange>();
        foreach (var (testId, track) in tracks.OrderBy(t => t.Key.Length == 0 ? -1 : order.GetValueOrDefault(t.Key, int.MaxValue))
                     .ThenBy(t => names.GetValueOrDefault(t.Key, t.Key), StringComparer.CurrentCultureIgnoreCase))
        {
            var name = testId.Length == 0 ? SessionRowName : names.GetValueOrDefault(testId, testId);
            if (track.ExistedBefore == false && track.ExistsAfter) changes.Add(new(testId, name, TestItem, null, Added, track.Membership!));
            else if (track.ExistedBefore == true && !track.ExistsAfter) changes.Add(new(testId, name, TestItem, Included, Removed, track.Membership!));
            else if (track.ExistedBefore == true) changes.AddRange(FieldChanges(testId, name, track));
        }

        return changes;
    }

    private static IEnumerable<AmendmentChange> FieldChanges(string testId, string name, Track track)
    {
        var labels = testId.Length == 0 ? SessionFields : ResultFields;
        foreach (var (field, f) in track.Fields)
        {
            if (field == "Inputs" && testId.Length > 0)
            {
                var before = TestResult.InputsFromJson(f.First);
                var after = TestResult.InputsFromJson(f.Last);
                foreach (var key in before.Keys.Concat(after.Keys.Where(k => !before.ContainsKey(k))))
                {
                    var (old, now) = (before.GetValueOrDefault(key), after.GetValueOrDefault(key));
                    if (!Same(old, now)) yield return new AmendmentChange(testId, name, ReadingLabel(key), Blank(old), Blank(now), f.ChangedIn!);
                }

                continue;
            }

            if (Same(f.First, f.Last)) continue;
            yield return new AmendmentChange(testId, name, labels.GetValueOrDefault(field, field), Blank(f.First), Blank(f.Last), f.ChangedIn!);
        }
    }

    /// <summary>How a reading's stored key reads: "Reading kvp #2" for the second reading of kvp, "Input kvp" for a single one.</summary>
    public static string ReadingLabel(string key)
    {
        if (key == ":markedNotPerformed") return "Marked not performed";
        if (key == TestResult.LeftOutByRulesKey) return "Left out by the formula rules";
        if (key == TestResult.StrictLimitsKey) return "Strict limits";
        if (key == TestResult.ReviewFlagKey) return "Review flag";
        if (key == TestResult.MissingFeatureKey) return "Not applicable because";
        if (key == TestResult.UncertaintyKey) return "Measurement uncertainty";
        if (key == TestResult.AttemptsKey) return "Earlier attempts";
        if (key == TestResult.VerdictsKey) return "Authority verdicts";
        if (key.StartsWith(':')) return key[1..];
        var hash = key.LastIndexOf('#');
        return hash > 0 && int.TryParse(key[(hash + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            ? $"Reading {key[..hash]} #{n.ToString(CultureInfo.CurrentCulture)}"
            : "Input " + key;
    }

    private static bool IsAmended(AuditEntry e, string field) =>
        e.Entity == SessionEntity && e.Action == AuditTrail.Amended && e.Field == field;

    private static bool Same(string? a, string? b) =>
        string.IsNullOrEmpty(a) ? string.IsNullOrEmpty(b) : string.Equals(a, b, StringComparison.Ordinal);

    private static string? Blank(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private sealed class Track
    {
        public bool? ExistedBefore { get; set; }
        public bool ExistsAfter { get; set; }
        public SessionAmendment? Membership { get; set; }
        public Dictionary<string, FieldTrack> Fields { get; } = new(StringComparer.Ordinal);
    }

    private sealed class FieldTrack(string? first)
    {
        public string? First { get; } = first;
        public string? Last { get; set; }
        public SessionAmendment? ChangedIn { get; set; }
    }
}
