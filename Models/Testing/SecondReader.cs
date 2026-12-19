using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Models.Testing;

/// <summary>One question the second reader asks about a test session before it is signed (B3.31); <see cref="TestName"/> is null for the whole session.</summary>
public sealed record SecondReaderQuestion(string? TestName, string Question)
{
    /// <summary>"Half-value layer: Is the 80 kV reading…", or the question alone.</summary>
    public string Text => TestName is { Length: > 0 } t ? $"{t}: {Question}" : Question;
}

/// <summary>
/// The Claude second reader before signing (B3.31): what is sent (the unit's modality, make and model, the session's results with their
/// limits and review flags, and the same tests' results of up to <see cref="HistoryCount"/> earlier completed sessions) and how the answer
/// is read (questions only, at most <see cref="MaxQuestions"/>). It never decides anything: the check before signing (<see cref="SignCheck"/>)
/// stays the rules, and signing is never blocked by a question. No site, client or person is sent. The physicist's notes are left out unless
/// they tick Include notes; flags and notes have serial numbers cut out here, and every text passes the privacy scrub in
/// <see cref="ClaudeClient"/>. Pure.
/// </summary>
public static partial class SecondReader
{
    public const int HistoryCount = 3;
    public const int MaxQuestions = 8;
    private const int MaxPromptChars = 40_000;

    public const string Instructions =
        "You are a second reader for a medical physicist about to sign an equipment performance test (diagnostic imaging QA). " +
        "Look for results that are inconsistent with the unit's history or close to their limits, failures without a recommendation, " +
        "and anything a reviewer would ask about. You do not pass or fail anything. Answer with JSON only.";

    /// <summary>The user text: the unit, the session and its history.</summary>
    /// <param name="includeNotes">The physicist ticked Include notes: the session's and the results' notes go too (scrubbed).</param>
    public static string Prompt(TestSession session, IReadOnlyList<TestSession> history, string? unitText, bool includeNotes = false)
    {
        var c = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append("Ask the physicist at most ").Append(MaxQuestions.ToString(c))
            .Append(" short questions about this test before it is signed. Answer with a JSON array of objects {\"test\": test name or null, \"question\": the question}. ")
            .Append("An empty array when there is nothing to ask.\n\n");
        if (!string.IsNullOrWhiteSpace(unitText)) text.Append("Unit: ").Append(unitText).Append('\n');
        text.Append("Test: ").Append(session.TestType).Append(" on ").Append(session.TestDate.ToString("yyyy-MM-dd", c));
        if (!string.IsNullOrWhiteSpace(session.ProtocolName)) text.Append(" (protocol ").Append(session.ProtocolName).Append(')');
        text.Append(". Overall: ").Append(session.OverallResult ?? "not set").Append('\n');
        if (includeNotes && !string.IsNullOrWhiteSpace(session.Notes)) text.Append("Session note: ").Append(Scrub(session.Notes)).Append('\n');
        text.Append("\nResults:\n");
        foreach (var r in session.CountedResults.OrderBy(r => r.SortOrder))
        {
            text.Append("- ").Append(r.TestName).Append(": ").Append(r.Status);
            if (r.ResultValue is { } v) text.Append(", ").Append(Number(v, r.Decimals)).Append(Unit(r.ResultUnit));
            if (Limits(r) is { } limits) text.Append(", limits ").Append(limits);
            if (r.ReviewFlag is { } flag)
            {
                // the flag text is free text like a note, so it goes only when notes do
                text.Append(", flagged");
                if (includeNotes && !string.IsNullOrWhiteSpace(flag)) text.Append(": ").Append(Scrub(flag));
            }
            if (includeNotes && !string.IsNullOrWhiteSpace(r.Notes)) text.Append(", note: ").Append(Scrub(r.Notes));
            var earlier = history.Select(h => (h.TestDate, Row: h.CountedResults.FirstOrDefault(x => string.Equals(x.TestId, r.TestId, StringComparison.OrdinalIgnoreCase))))
                .Where(h => h.Row?.ResultValue is not null).ToList();
            if (earlier.Count > 0)
                text.Append("; earlier: ").Append(string.Join(", ", earlier.Select(h =>
                    $"{h.TestDate.ToString("yyyy-MM-dd", c)} {Number(h.Row!.ResultValue!.Value, h.Row.Decimals)}{Unit(h.Row.ResultUnit)} {h.Row.Status}")));
            text.Append('\n');
            if (text.Length > MaxPromptChars) break;
        }

        return text.Length > MaxPromptChars ? text.ToString(0, MaxPromptChars) : text.ToString();
    }

    private static string Number(double v, int decimals) => v.ToString("F" + Math.Clamp(decimals, 0, 6).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static string Unit(string? unit) => string.IsNullOrWhiteSpace(unit) ? string.Empty : " " + unit.Trim();

    // "serial no. 12345", "S/N: AB-12", "SN 998": the label stays, the number goes. The number needs a digit;
    // "SN" counts only in capitals ("Sn" is a tin filter) and "S/N 4.2 dB" (signal-to-noise) is left alone.
    [System.Text.RegularExpressions.GeneratedRegex(@"\b((?i:serial(?:\s*(?:no\.?|number|#))?|s\s*/\s*n)|SN)(?![A-Za-z])\s*[:#.]?\s*(?!\d+[.,]\d+\b)(?=[A-Za-z0-9\-/]*\d)[A-Za-z0-9][A-Za-z0-9\-/.]*",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SerialLabel();

    /// <summary>A note or flag on one line, with serial numbers cut out.</summary>
    internal static string Scrub(string text) => SerialLabel().Replace(OneLine(text), m => m.Groups[1].Value + " " + AssistantPrivacy.Removed);

    private static string OneLine(string text) => string.Join(" ", text.Split((char[])['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();

    private static string? Limits(TestResult r) => (r.LimitMin, r.LimitMax) switch
    {
        ({ } min, { } max) => $"{Number(min, r.Decimals)} to {Number(max, r.Decimals)}{Unit(r.ResultUnit)}",
        ({ } min, null) => $"at least {Number(min, r.Decimals)}{Unit(r.ResultUnit)}",
        (null, { } max) => $"at most {Number(max, r.Decimals)}{Unit(r.ResultUnit)}",
        _ => null
    };

    /// <summary>The questions in an answer's text: non-empty ones, at most <see cref="MaxQuestions"/>, a test name kept only when the session has it.</summary>
    public static List<SecondReaderQuestion> ParseText(string text, TestSession session)
    {
        var questions = new List<SecondReaderQuestion>();
        if (ClaudeClient.FirstJson(text, '[') is not JsonArray items) return questions;
        var names = session.CountedResults.Select(r => r.TestName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items.OfType<JsonObject>())
        {
            var question = item["question"]?.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(question)) continue;
            var test = item["test"]?.ToString()?.Trim();
            questions.Add(new SecondReaderQuestion(test is not null && names.Contains(test) ? names.First(n => string.Equals(n, test, StringComparison.OrdinalIgnoreCase)) : null,
                question.Length > 400 ? question[..399] + "…" : question));
            if (questions.Count == MaxQuestions) break;
        }

        return questions;
    }

    /// <summary>"Radiographic · GE Healthcare Optima XR240": what is said about the unit (no site, serial or room).</summary>
    public static string? UnitText(Units? unit) =>
        unit is null ? null : string.Join(" · ", new[] { unit.Modality, string.Join(" ", new[] { unit.Make, unit.Model }.Where(s => !string.IsNullOrWhiteSpace(s))) }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
}
