using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Olympus_2.Models.Testing;

/// <summary>
/// The physicist's call (glossary): the physicist's own judgement of whether the unit is safe to use, recorded on a test session when its authority
/// verdicts leave it to them: a regulatory or advisory limit not met, a result close to one, or a test held only to advisory limits. Stored as JSON in
/// <c>TestSessions.PhysicistCall</c>; signing waits for it when it is needed (<see cref="PhysicistCall.Blocker"/>).
/// </summary>
public sealed record PhysicistCall(string Call, string? Note)
{
    public const string SafeToUse = "Safe to use";
    public const string UseWithRestrictions = "Use with restrictions";
    public const string RemoveFromService = "Remove from service";

    /// <summary>The three calls, in the order the picker lists them.</summary>
    public static IReadOnlyList<string> Calls { get; } = [SafeToUse, UseWithRestrictions, RemoveFromService];

    /// <summary>"Use with restrictions: no paediatric work until the tube is replaced", or the call alone.</summary>
    public string Text => string.IsNullOrWhiteSpace(Note) ? Call : $"{Call}: {Note.Trim()}";

    /// <summary>A call other than Safe to use needs a note saying what the restriction is or why.</summary>
    public bool NeedsNote => Call != SafeToUse && string.IsNullOrWhiteSpace(Note);

    public string ToJson() => JsonSerializer.Serialize(new Dictionary<string, string?> { ["call"] = Call, ["note"] = Note.NullIfBlank() });

    /// <summary>The stored call; null when there is none or it can't be read.</summary>
    public static PhysicistCall? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string, string?>>(json);
            return values?.GetValueOrDefault("call") is { } call && Calls.Contains(call) ? new PhysicistCall(call, values.GetValueOrDefault("note")) : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// The tests whose authority verdicts ask for the physicist's call, by name: a limit not met (regulatory or advisory), a Marginal result, or only
    /// advisory limits and no regulatory one. Empty when the session needs no call.
    /// </summary>
    public static IReadOnlyList<string> TestsNeedingCall(IEnumerable<TestResult> results) =>
        results.Where(r => r.ResultValue is not null && r.Verdicts.Count > 0 &&
                           (r.Verdicts.Any(v => v.Verdict != Suites.Formulas.AuthorityVerdict.Meets) || !r.Verdicts.Any(v => v.Regulatory)))
            .Select(r => r.TestName).ToList();

    /// <summary>
    /// Why the session can't be signed without the physicist's call: "kVp accuracy needs your call: a regulatory or advisory limit is not met or is close.
    /// Choose Safe to use, Use with restrictions or Remove from service on the Summary tab first.", or null when no call is needed or one is recorded.
    /// </summary>
    public static string? Blocker(TestSession session)
    {
        var tests = TestsNeedingCall(session.CountedResults);
        if (tests.Count == 0) return null;
        if (session.PhysicistCall is { NeedsNote: true }) return $"Add a note to your call \"{session.PhysicistCall.Call}\" on the Summary tab first.";
        if (session.PhysicistCall is not null) return null;
        return $"{string.Join(", ", tests)} {(tests.Count == 1 ? "needs" : "need")} your call: a regulatory or advisory limit is not met, is close, or is only advisory. " +
               "Choose Safe to use, Use with restrictions or Remove from service on the Summary tab first.";
    }
}
