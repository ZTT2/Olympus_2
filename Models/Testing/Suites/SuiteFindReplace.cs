using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>What Find And Replace looks for (SUI.08).</summary>
/// <param name="Text">The text to find; blank finds nothing.</param>
/// <param name="MatchCase">True to tell capitals from small letters.</param>
/// <param name="WholeWord">True to find the text only as a whole word (letters, digits and _ around it do not count).</param>
public sealed record SuiteFindQuery(string Text, bool MatchCase = false, bool WholeWord = false)
{
    /// <summary>The pattern, or null for a blank query.</summary>
    internal Regex? Pattern()
    {
        if (string.IsNullOrEmpty(Text)) return null;
        var body = Regex.Escape(Text);
        if (WholeWord) body = $@"(?<![\w]){body}(?![\w])";
        return new Regex(body, (MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase) | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }
}

/// <summary>One field of a suite definition that holds the text (SUI.08).</summary>
/// <param name="Where">"Test 'CT dose' (ctdi) · Formula" or "Constant 'kv_tol' · Label".</param>
/// <param name="TestId">The test's id, or null for a suite-level field.</param>
/// <param name="Text">The field's whole text now.</param>
/// <param name="Count">How many times the text occurs in it.</param>
public sealed record SuiteFindHit(string Where, string? TestId, string Text, int Count)
{
    internal Func<string?>? Get { get; init; }
    internal Action<string?>? Set { get; init; }
}

/// <summary>
/// Find And Replace across suite drafts (SUI.08): finds a text in formulas, limits, labels, units, criteria and walkthrough text of a
/// definition and replaces it in chosen fields. Pure: works on the definition object; the caller saves the draft.
/// </summary>
public static class SuiteFindReplace
{
    /// <summary>Every field of <paramref name="definition"/> that holds the query's text, in suite order.</summary>
    public static IReadOnlyList<SuiteFindHit> Find(SuiteDefinition definition, SuiteFindQuery query)
    {
        var pattern = query.Pattern();
        if (pattern is null) return Array.Empty<SuiteFindHit>();
        var hits = new List<SuiteFindHit>();
        foreach (var (where, testId, get, set) in Fields(definition))
        {
            var text = get();
            if (string.IsNullOrEmpty(text)) continue;
            var count = pattern.Matches(text).Count;
            if (count > 0) hits.Add(new SuiteFindHit(where, testId, text, count) { Get = get, Set = set });
        }
        return hits;
    }

    /// <summary>Replaces the query's text in <paramref name="hits"/> (found in the same definition); returns how many were replaced.</summary>
    public static int Replace(IEnumerable<SuiteFindHit> hits, SuiteFindQuery query, string replacement)
    {
        var pattern = query.Pattern();
        if (pattern is null) return 0;
        var total = 0;
        foreach (var hit in hits)
        {
            if (hit.Get?.Invoke() is not { Length: > 0 } text || hit.Set is null) continue;
            var count = pattern.Matches(text).Count;
            if (count == 0) continue;
            hit.Set(pattern.Replace(text, replacement.Replace("$", "$$", StringComparison.Ordinal)));
            total += count;
        }
        return total;
    }

    /// <summary>The text fields Find And Replace searches, with how to read and write each.</summary>
    private static IEnumerable<(string Where, string? TestId, Func<string?> Get, Action<string?> Set)> Fields(SuiteDefinition d)
    {
        for (var i = 0; i < d.Equipment.Count; i++)
        {
            var at = i;
            yield return ("Suite equipment", null, () => d.Equipment[at], v => d.Equipment[at] = v ?? string.Empty);
        }
        for (var i = 0; i < d.GeneralNotes.Count; i++)
        {
            var at = i;
            yield return ("Suite general notes", null, () => d.GeneralNotes[at], v => d.GeneralNotes[at] = v ?? string.Empty);
        }
        foreach (var c in d.Constants)
        {
            yield return ($"Constant '{c.Id}' · Label", null, () => c.Label, v => c.Label = v);
            yield return ($"Constant '{c.Id}' · Unit", null, () => c.Unit, v => c.Unit = v);
        }
        foreach (var t in d.Tests)
        {
            var name = $"Test '{t.Name}' ({t.Id})";
            yield return ($"{name} · Name", t.Id, () => t.Name, v => t.Name = v ?? string.Empty);
            yield return ($"{name} · Criteria", t.Id, () => t.Criteria, v => t.Criteria = v);
            yield return ($"{name} · Formula", t.Id, () => t.Formula, v => t.Formula = v);
            yield return ($"{name} · Result unit", t.Id, () => t.ResultUnit, v => t.ResultUnit = v);
            yield return ($"{name} · Applies when", t.Id, () => t.When, v => t.When = v);
            if (t.Limits is { } limits)
            {
                yield return ($"{name} · Limit: minimum", t.Id, () => limits.Min, v => limits.Min = v);
                yield return ($"{name} · Limit: maximum", t.Id, () => limits.Max, v => limits.Max = v);
                yield return ($"{name} · Limit: pass condition", t.Id, () => limits.Pass, v => limits.Pass = v);
            }
            foreach (var input in t.Inputs)
            {
                yield return ($"{name} · Input '{input.Id}' label", t.Id, () => input.Label, v => input.Label = v ?? string.Empty);
                yield return ($"{name} · Input '{input.Id}' unit", t.Id, () => input.Unit, v => input.Unit = v);
            }
            var w = t.Walkthrough;
            yield return ($"{name} · Purpose", t.Id, () => w.Purpose, v => w.Purpose = v);
            for (var i = 0; i < w.Steps.Count; i++)
            {
                var step = w.Steps[i];
                var n = i + 1;
                yield return ($"{name} · Step {n}", t.Id, () => step.Text, v => step.Text = v);
                yield return ($"{name} · Step {n} caption", t.Id, () => step.Caption, v => step.Caption = v);
            }
            for (var i = 0; i < w.Equipment.Count; i++)
            {
                var at = i;
                yield return ($"{name} · Equipment", t.Id, () => w.Equipment[at], v => w.Equipment[at] = v ?? string.Empty);
            }
            for (var i = 0; i < w.Notes.Count; i++)
            {
                var at = i;
                yield return ($"{name} · Note", t.Id, () => w.Notes[at], v => w.Notes[at] = v ?? string.Empty);
            }
        }
    }
}
