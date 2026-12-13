using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One changed field, by path (e.g. "limits.max"); values as text, null when absent.</summary>
public sealed record FieldChange(string Path, string? Old, string? New);

/// <summary>A suite test present in both versions with changes.</summary>
public sealed record TestChange(string Id, string Name, IReadOnlyList<FieldChange> FieldChanges, string? RenamedFrom = null)
{
    /// <summary>"renamed kvp → kvpAccuracy" when the test was renamed (matched by previous id); otherwise null.</summary>
    public string? RenameText => RenamedFrom is null ? null : $"renamed {RenamedFrom} → {Id}";
}

/// <summary>A suite test added or removed.</summary>
public sealed record TestRef(string Id, string Name, string Section);

/// <summary>A change to an override layer; <paramref name="Kind"/> is added, removed or changed.</summary>
public sealed record OverrideChange(string Make, string? Model, string Kind, IReadOnlyList<FieldChange> Changes);

/// <summary>The differences between two suite definitions.</summary>
public sealed record SuiteDiffResult(
    IReadOnlyList<FieldChange> HeaderChanges,
    IReadOnlyList<TestRef> Added,
    IReadOnlyList<TestRef> Removed,
    IReadOnlyList<TestChange> Changed,
    IReadOnlyList<OverrideChange> OverrideChanges,
    int FormattingOnlyCount,
    IReadOnlyList<FieldChange>? PageChanges = null)
{
    /// <summary>The summary categories, in the order they are listed: formula, limits, inputs, references, walkthrough, other.</summary>
    public static readonly IReadOnlyList<string> Categories = new[] { "formula", "limits", "inputs", "references", "walkthrough", "other" };

    /// <summary>True when nothing differs (formatting-only differences do not count).</summary>
    public bool IsEmpty =>
        (PageChanges?.Count ?? 0) == 0 && HeaderChanges.Count == 0 && Added.Count == 0 && Removed.Count == 0 && Changed.Count == 0 && OverrideChanges.Count == 0;

    /// <summary>
    /// The summary category of a changed field path: <c>formula</c>; <c>limits.*</c> is <c>limits</c>; <c>inputs...</c>
    /// is <c>inputs</c>; <c>reference</c>, <c>dependsOn</c> and <c>requirements</c> are <c>references</c>; <c>walkthrough.steps...</c> is <c>walkthrough</c>;
    /// everything else is <c>other</c>.
    /// </summary>
    public static string CategoryOf(string path)
    {
        if (path == "formula") return "formula";
        if (path.StartsWith("limits", StringComparison.Ordinal)) return "limits";
        if (path.StartsWith("inputs", StringComparison.Ordinal)) return "inputs";
        if (path == "reference" || path == "dependsOn" || path == "requirements") return "references";
        if (path.StartsWith("walkthrough.steps", StringComparison.Ordinal)) return "walkthrough";
        return "other";
    }

    /// <summary>
    /// The plain-English wording of a change to one walkthrough step: "step 3: image changed", "step 3: text changed",
    /// "step 3: caption changed", "step 3 added" or "step 3 removed" (step numbers start at 1); null when the change is not
    /// about one step (for example the list of step texts, <c>walkthrough.steps</c>).
    /// </summary>
    public static string? DescribeStepChange(FieldChange change)
    {
        var m = System.Text.RegularExpressions.Regex.Match(change.Path, @"(?:^|\.)walkthrough\.steps\[(\d+)\](?:\.(text|image|caption))?$");
        if (!m.Success) return null;
        var n = m.Groups[1].Value;
        if (m.Groups[2].Success) return $"step {n}: {m.Groups[2].Value} changed";
        return change.Old is null ? $"step {n} added" : $"step {n} removed";
    }

    public static string DescribePageChange(FieldChange c)
    {
        var path = c.Path.Replace("pages[", "page ").Replace("ops[page:", "page ").Replace("].tables[", ": table ").Replace("].columns[", ": column ").Replace("].cells[", ": cell ").Replace("].set.", ": ").Replace("].", ": ").TrimEnd(']');
        if (c.Path.EndsWith(".position", StringComparison.Ordinal)) return path + $": moved {c.Old} → {c.New}";
        if (c.Path.Contains(".items", StringComparison.Ordinal)) return path + ": " + (c.Old is null ? "item added: " + c.New : c.New is null ? "item removed: " + c.Old : "items reordered");
        if (c.Path.Contains("ops[page:", StringComparison.Ordinal))
        {
            path = System.Text.RegularExpressions.Regex.Replace(path, @"tables\.([^.:]+)", "table $1");
            path = System.Text.RegularExpressions.Regex.Replace(path, @"columns\.([^.:]+)", "column $1");
            path = System.Text.RegularExpressions.Regex.Replace(path, @"cells\.([^.:]+)", "cell $1");
        }
        if (c.Path.EndsWith("rows.labels", StringComparison.Ordinal)) return path + ": row labels replaced";
        if (c.Path.EndsWith("defaults", StringComparison.Ordinal)) return path + ": defaults replaced";
        if (c.Path.EndsWith("demo", StringComparison.Ordinal)) return path + ": demo replaced";
        return path + (c.Old is null ? " added" : c.New is null ? " removed" : " changed");
    }

    /// <summary>
    /// A one-line plain-English summary such as "2 added, 1 removed, 3 changed (formula 1, limits 2, references 1);
    /// overrides: Siemens changed". A changed test counts once in each category it has. A header change adds
    /// "header changed". An empty diff gives "No changes".
    /// </summary>
    public string Summary()
    {
        if (IsEmpty) return "No changes";
        var parts = new List<string>();
        var tests = new List<string>();
        if (Added.Count > 0) tests.Add($"{Added.Count} added");
        if (Removed.Count > 0) tests.Add($"{Removed.Count} removed");
        var renamed = Changed.Where(t => t.RenamedFrom is not null).ToList();
        if (renamed.Count > 0) tests.Add($"{renamed.Count} renamed ({string.Join(", ", renamed.Select(t => t.RenameText!.Substring("renamed ".Length)))})");
        // A rename is reported above; a test only counts as changed for what else changed.
        var modified = Changed.Where(t => t.RenamedFrom is null || t.FieldChanges.Any(f => f.Path != "id")).ToList();
        if (modified.Count > 0)
        {
            var text = $"{modified.Count} changed";
            var cats = Categories
                .Select(c => (c, n: modified.Count(t => t.FieldChanges.Any(f => f.Path != "id" && CategoryOf(f.Path) == c))))
                .Where(x => x.n > 0).Select(x => $"{x.c} {x.n}").ToList();
            if (cats.Count > 0) text += $" ({string.Join(", ", cats)})";
            tests.Add(text);
        }

        if (tests.Count > 0) parts.Add(string.Join(", ", tests));
        if (HeaderChanges.Count > 0) parts.Add("header changed");
        if (OverrideChanges.Count > 0)
            parts.Add("overrides: " + string.Join(", ", OverrideChanges.Select(o =>
                $"{(string.IsNullOrWhiteSpace(o.Model) ? o.Make : o.Make + " " + o.Model)} {o.Kind}")));
        if (PageChanges is { Count: > 0 }) parts.Add($"pages {PageChanges.Count}: " + string.Join("; ", PageChanges.Select(DescribePageChange)));
        foreach (var layer in OverrideChanges)
            foreach (var change in layer.Changes.Where(c => c.Path.Contains("page:", StringComparison.Ordinal)))
                parts.Add("layer " + layer.Make + (layer.Model is null ? "" : " / " + layer.Model) + ": " + DescribePageChange(change));
        return string.Join("; ", parts);
    }
}

/// <summary>Compares two suite definitions.</summary>
public static class SuiteDiff
{
    /// <summary>What changed from <paramref name="a"/> (older) to <paramref name="b"/> (newer); works for any two definitions.</summary>
    public static SuiteDiffResult Compare(SuiteDefinition a, SuiteDefinition b)
    {
        var formatting = 0;
        var header = new List<FieldChange>();
        CompareLists("equipment", a.Equipment, b.Equipment, header);
        CompareLists("generalNotes", a.GeneralNotes, b.GeneralNotes, header);
        CompareConstants(a, b, header);

        var aTests = Distinct(a.Tests);
        var bTests = Distinct(b.Tests);

        // Pair the tests: the same id, or a test in b whose previous ids include an id only a has (a rename).
        var pairs = new List<(string A, string B)>();
        var usedA = new HashSet<string>(StringComparer.Ordinal);
        var usedB = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in aTests.Keys.Where(bTests.ContainsKey))
        {
            pairs.Add((id, id));
            usedA.Add(id);
            usedB.Add(id);
        }

        foreach (var bt in bTests.Values.Where(t => !usedB.Contains(t.Id)).ToList())
        {
            var old = (bt.PreviousIds ?? new List<string>())
                .FirstOrDefault(p => aTests.ContainsKey(p) && !bTests.ContainsKey(p) && !usedA.Contains(p));
            if (old is null) continue;
            pairs.Add((old, bt.Id));
            usedA.Add(old);
            usedB.Add(bt.Id);
        }

        var added = bTests.Values.Where(t => !usedB.Contains(t.Id)).Select(t => new TestRef(t.Id, t.Name, t.Section)).ToList();
        var removed = aTests.Values.Where(t => !usedA.Contains(t.Id)).Select(t => new TestRef(t.Id, t.Name, t.Section)).ToList();

        var aOrder = aTests.Keys.Select((k, i) => (k, i)).ToDictionary(x => x.k, x => x.i);
        pairs = pairs.OrderBy(p => aOrder[p.A]).ToList();
        var renameMap = pairs.Where(p => p.A != p.B).ToDictionary(p => p.A, p => p.B, StringComparer.Ordinal);
        var moved = MovedIds(bTests.Keys.ToList(), pairs.Select(p => p.B).ToList());
        var aGraph = SuiteDependencyGraph.Build(a.Tests);
        var bGraph = SuiteDependencyGraph.Build(b.Tests);
        var aPos = aTests.Keys.Select((k, i) => (k, i)).ToDictionary(x => x.k, x => x.i + 1);
        var bPos = bTests.Keys.Select((k, i) => (k, i)).ToDictionary(x => x.k, x => x.i + 1);

        var changed = new List<TestChange>();
        foreach (var (aId, bId) in pairs)
        {
            var changes = new List<FieldChange>();
            if (aId != bId) changes.Add(new FieldChange("id", aId, bId));
            CompareTest(aTests[aId], bTests[bId], "", changes, ref formatting);
            if (aId == bId)
                Plain("previousIds", PrevText(aTests[aId]), PrevText(bTests[bId]), changes);
            if (moved.Contains(bId)) changes.Add(new FieldChange("position", Num(aPos[aId]), Num(bPos[bId])));
            var da = ListText(aGraph.DependsOn(aId).Select(d => renameMap.TryGetValue(d, out var nd) ? nd : d));
            var db = ListText(bGraph.DependsOn(bId));
            if (da != db) changes.Add(new FieldChange("dependsOn", da, db));
            if (changes.Count > 0) changed.Add(new TestChange(bId, bTests[bId].Name, changes, aId != bId ? aId : null));
        }

        var pageChanges = ComparePages(a.Pages, b.Pages, ref formatting);
        var overrides = CompareOverrides(a, b, ref formatting);
        return new SuiteDiffResult(header, added, removed, changed, overrides, formatting, pageChanges);
    }

    private static string? PrevText(SuiteTest t) => t.PreviousIds is { Count: > 0 } p ? ListText(p) : null;

    private static Dictionary<string, SuiteTest> Distinct(IEnumerable<SuiteTest> tests)
    {
        var map = new Dictionary<string, SuiteTest>(StringComparer.Ordinal);
        foreach (var t in tests) map.TryAdd(t.Id, t);
        return map;
    }

    /// <summary>The common ids that are not on the longest run that keeps its relative order (the moved ones).</summary>
    private static HashSet<string> MovedIds(List<string> bOrder, List<string> common)
    {
        var bIndex = bOrder.Select((k, i) => (k, i)).ToDictionary(x => x.k, x => x.i);
        var seq = common.Select(c => bIndex[c]).ToList();
        var inRun = LongestRun.Mark(seq);
        var moved = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < seq.Count; i++) if (!inRun[i]) moved.Add(common[i]);
        return moved;
    }

    private static string Num(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    private static string ListText(IEnumerable<string> items) => "[" + string.Join(", ", items) + "]";
    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>A strict-limit flag as diff text: "strict" when set, null (no value) otherwise.</summary>
    private static string? Strict(bool? flag) => flag == true ? "strict" : null;

    private static void CompareLists(string path, List<string> a, List<string> b, List<FieldChange> into)
    {
        if (a.SequenceEqual(b, StringComparer.Ordinal)) return;
        into.Add(new FieldChange(path, ListText(a), ListText(b)));
    }

    private static void CompareConstants(SuiteDefinition a, SuiteDefinition b, List<FieldChange> into)
    {
        var ac = a.Constants.GroupBy(c => c.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var bc = b.Constants.GroupBy(c => c.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var (id, c) in bc.Where(x => !ac.ContainsKey(x.Key)))
            into.Add(new FieldChange($"constants[{id}]", null, Num(c.Value)));
        foreach (var (id, c) in ac.Where(x => !bc.ContainsKey(x.Key)))
            into.Add(new FieldChange($"constants[{id}]", Num(c.Value), null));
        foreach (var (id, x) in ac.Where(x => bc.ContainsKey(x.Key)))
        {
            var y = bc[id];
            Plain($"constants[{id}].value", Num(x.Value), Num(y.Value), into);
            Plain($"constants[{id}].unit", Blank(x.Unit), Blank(y.Unit), into);
            Plain($"constants[{id}].label", Blank(x.Label), Blank(y.Label), into);
            Plain($"constants[{id}].symbol", Blank(x.Symbol), Blank(y.Symbol), into);
        }
    }

    private static void Plain(string path, string? o, string? n, List<FieldChange> into)
    {
        if (!string.Equals(o, n, StringComparison.Ordinal)) into.Add(new FieldChange(path, o, n));
    }

    /// <summary>Compares formula text on token streams; a whitespace-only difference counts as formatting only.</summary>
    private static void Formula(string path, string? o, string? n, List<FieldChange> into, ref int formatting)
    {
        o = Blank(o);
        n = Blank(n);
        if (string.Equals(o, n, StringComparison.Ordinal)) return;
        if (o is not null && n is not null)
        {
            var lo = FormulaLexer.Tokenize(o);
            var ln = FormulaLexer.Tokenize(n);
            if (lo.Errors.Count == 0 && ln.Errors.Count == 0 && TokenKey(lo) == TokenKey(ln))
            {
                formatting++;
                return;
            }
        }

        into.Add(new FieldChange(path, o, n));
    }

    private static string TokenKey(LexResult r) =>
        string.Join("\u001f", r.Tokens.Where(t => t.Kind != TokenKind.End).Select(t =>
            t.Kind == TokenKind.Number ? "N" + t.Number.ToString("R", CultureInfo.InvariantCulture) : (int)t.Kind + ":" + t.Text));

    /// <summary>The saved test cases of a test as one comparable text (names, values and expected results); null when none.</summary>
    private static string? TestCaseText(SuiteTest t) =>
        t.TestCases is not { Count: > 0 } s ? null
        : string.Join("; ", s.Select(x => x.Name + " → " + x.Expect + " {" +
            string.Join(", ", x.Values.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => v.Key + "=" + (v.Value ?? "∅"))) + "}"));

    /// <summary>The accreditation requirements a test covers (SUI.04) as one sorted text; null when none.</summary>
    private static string? RequirementText(SuiteTest t) =>
        t.Requirements is not { Count: > 0 } r ? null : string.Join(", ", r.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

    private static void CompareTest(SuiteTest a, SuiteTest b, string prefix, List<FieldChange> into, ref int formatting)
    {
        Plain(prefix + "name", a.Name, b.Name, into);
        Plain(prefix + "section", a.Section, b.Section, into);
        Plain(prefix + "kind", a.Kind, b.Kind, into);
        Plain(prefix + "forEach", a.ForEach, b.ForEach, into);
        Plain(prefix + "reference", Blank(a.Reference), Blank(b.Reference), into);
        Plain(prefix + "criteria", Blank(a.Criteria), Blank(b.Criteria), into);
        Plain(prefix + "resultUnit", Blank(a.ResultUnit), Blank(b.ResultUnit), into);
        Plain(prefix + "decimals", Num(a.Decimals), Num(b.Decimals), into);
        Plain(prefix + "changeFlagPercent", a.ChangeFlagPercent is { } fa ? Num(fa) : null,
            b.ChangeFlagPercent is { } fb ? Num(fb) : null, into);
        Plain(prefix + "minutes", a.Minutes is { } ma ? Num(ma) : null, b.Minutes is { } mb ? Num(mb) : null, into);
        Plain(prefix + "testCases", TestCaseText(a), TestCaseText(b), into);
        Plain(prefix + "requirements", RequirementText(a), RequirementText(b), into);
        Formula(prefix + "formula", a.Formula, b.Formula, into, ref formatting);
        Formula(prefix + "when", a.When, b.When, into, ref formatting);
        Formula(prefix + "applies", a.Applies, b.Applies, into, ref formatting);
        Formula(prefix + "limits.min", a.Limits?.Min, b.Limits?.Min, into, ref formatting);
        Formula(prefix + "limits.max", a.Limits?.Max, b.Limits?.Max, into, ref formatting);
        Formula(prefix + "limits.pass", a.Limits?.Pass, b.Limits?.Pass, into, ref formatting);
        Plain(prefix + "limits.minExclusive", Strict(a.Limits?.MinExclusive), Strict(b.Limits?.MinExclusive), into);
        Plain(prefix + "limits.maxExclusive", Strict(a.Limits?.MaxExclusive), Strict(b.Limits?.MaxExclusive), into);
        CompareInputs(a, b, prefix, into);
        var wa = a.Walkthrough ?? new TestWalkthrough();
        var wb = b.Walkthrough ?? new TestWalkthrough();
        Plain(prefix + "walkthrough.purpose", Blank(wa.Purpose), Blank(wb.Purpose), into);
        CompareLists(prefix + "walkthrough.equipment", wa.Equipment, wb.Equipment, into);
        CompareSteps(prefix + "walkthrough.steps", wa.Steps, wb.Steps, into);
        CompareLists(prefix + "walkthrough.notes", wa.Notes, wb.Notes, into);
        CompareLists(prefix + "manufacturerNotes",
            wa.ManufacturerNotes.Select(NoteText).ToList(), wb.ManufacturerNotes.Select(NoteText).ToList(), into);
        var sa = a.Sample;
        var sb = b.Sample;
        Plain(prefix + "sample.spread", sa is null ? null : Num(sa.Spread), sb is null ? null : Num(sb.Spread), into);
        Plain(prefix + "sample.bias", sa is null ? null : Num(sa.Bias), sb is null ? null : Num(sb.Bias), into);
        Plain(prefix + "sample.absolute", sa?.Absolute.ToString(), sb?.Absolute.ToString(), into);
        Plain(prefix + "sample.scale", sa is null ? null : Num(sa.Scale), sb is null ? null : Num(sb.Scale), into);
        Plain(prefix + "sample.style", Blank(sa?.Style), Blank(sb?.Style), into);
    }

    /// <summary>The changes between two walkthroughs' steps under <c>walkthrough.steps</c>, as <see cref="CompareSteps(string, List{WalkthroughStep}, List{WalkthroughStep}, List{FieldChange})"/> reports them (the scope comparison's step lines).</summary>
    internal static List<FieldChange> CompareSteps(List<WalkthroughStep> a, List<WalkthroughStep> b)
    {
        var changes = new List<FieldChange>();
        CompareSteps("walkthrough.steps", a, b, changes);
        return changes;
    }

    /// <summary>
    /// Walkthrough steps compared by position (numbers start at 1). A step in both versions reports its text, step image and caption
    /// separately as <c>walkthrough.steps[3].text</c>, <c>.image</c> and <c>.caption</c>. A step that exists in only one version is
    /// reported as <c>walkthrough.steps[3]</c> (added: old is null; removed: new is null), and when the number of steps differs the
    /// list of step texts is also reported as <c>walkthrough.steps</c>, as it always was.
    /// </summary>
    private static void CompareSteps(string path, List<WalkthroughStep> a, List<WalkthroughStep> b, List<FieldChange> into)
    {
        if (a.Count != b.Count)
            CompareLists(path, a.Select(s => s.Text ?? string.Empty).ToList(), b.Select(s => s.Text ?? string.Empty).ToList(), into);

        var common = Math.Min(a.Count, b.Count);
        for (var i = 0; i < common; i++)
        {
            var p = $"{path}[{i + 1}]";
            Plain(p + ".text", Blank(a[i].Text), Blank(b[i].Text), into);
            Plain(p + ".image", Blank(a[i].Image), Blank(b[i].Image), into);
            Plain(p + ".caption", Blank(a[i].Caption), Blank(b[i].Caption), into);
        }

        for (var i = common; i < b.Count; i++) into.Add(new FieldChange($"{path}[{i + 1}]", null, StepText(b[i])));
        for (var i = common; i < a.Count; i++) into.Add(new FieldChange($"{path}[{i + 1}]", StepText(a[i]), null));
    }

    /// <summary>A step as one line: its text, or the picture's file name when it has no text.</summary>
    private static string StepText(WalkthroughStep s)
    {
        if (!string.IsNullOrWhiteSpace(s.Text)) return s.Text;
        var image = s.Image ?? string.Empty;
        var cut = image.LastIndexOfAny(new[] { '/', '\\' });
        return cut < 0 ? image : image[(cut + 1)..];
    }

    private static string NoteText(ManufacturerNote n) =>
        (string.IsNullOrWhiteSpace(n.Model) ? n.Make : n.Make + " " + n.Model) + ": " + n.Note;

    private static void CompareInputs(SuiteTest a, SuiteTest b, string prefix, List<FieldChange> into)
    {
        var ai = a.Inputs.GroupBy(i => i.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var bi = b.Inputs.GroupBy(i => i.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var (id, i) in bi.Where(x => !ai.ContainsKey(x.Key)))
            into.Add(new FieldChange($"{prefix}inputs[{id}]", null, i.Label));
        foreach (var (id, i) in ai.Where(x => !bi.ContainsKey(x.Key)))
            into.Add(new FieldChange($"{prefix}inputs[{id}]", i.Label, null));
        foreach (var (id, x) in ai.Where(x => bi.ContainsKey(x.Key)))
        {
            var y = bi[id];
            Plain($"{prefix}inputs[{id}].label", x.Label, y.Label, into);
            Plain($"{prefix}inputs[{id}].unit", Blank(x.Unit), Blank(y.Unit), into);
            Plain($"{prefix}inputs[{id}].nominal", x.Nominal is { } nx ? Num(nx) : null, y.Nominal is { } ny ? Num(ny) : null, into);
            Plain($"{prefix}inputs[{id}].readings", x.ReadingRule, y.ReadingRule, into);
            Plain($"{prefix}inputs[{id}].symbol", Blank(x.Symbol), Blank(y.Symbol), into);
            Plain($"{prefix}inputs[{id}].dicom", x.Dicom?.ToJsonString(), y.Dicom?.ToJsonString(), into);
        }

        var oa = a.Inputs.Select(i => i.Id).Distinct(StringComparer.Ordinal).Where(bi.ContainsKey).ToList();
        var ob = b.Inputs.Select(i => i.Id).Distinct(StringComparer.Ordinal).Where(ai.ContainsKey).ToList();
        if (!oa.SequenceEqual(ob, StringComparer.Ordinal)) into.Add(new FieldChange(prefix + "inputs.order", ListText(oa), ListText(ob)));
    }

    private static List<OverrideChange> CompareOverrides(SuiteDefinition a, SuiteDefinition b, ref int formatting)
    {
        static string Key(OverrideLayer l) => l.Make.Trim().ToLowerInvariant() + "\u001f" + (l.Model ?? "").Trim().ToLowerInvariant();
        var al = a.Overrides.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        var bl = b.Overrides.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        var result = new List<OverrideChange>();
        foreach (var (_, l) in bl.Where(x => !al.ContainsKey(x.Key)))
            result.Add(new OverrideChange(l.Make, l.Model, "added", l.Ops.Any(IsPageOp) ? l.Ops.Where(IsPageOp).Select(o => new FieldChange("ops[page:" + (o.Id ?? o.Page?.Id) + "]", null, o.Op)).ToList() : Array.Empty<FieldChange>()));
        foreach (var (_, l) in al.Where(x => !bl.ContainsKey(x.Key)))
            result.Add(new OverrideChange(l.Make, l.Model, "removed", l.Ops.Any(IsPageOp) ? l.Ops.Where(IsPageOp).Select(o => new FieldChange("ops[page:" + (o.Id ?? o.Page?.Id) + "]", o.Op, null)).ToList() : Array.Empty<FieldChange>()));
        foreach (var (k, x) in al.Where(x => bl.ContainsKey(x.Key)))
        {
            var y = bl[k];
            var changes = new List<FieldChange>();
            Plain("note", Blank(x.Note), Blank(y.Note), changes);
            CompareOps(x, y, changes, ref formatting);
            if (changes.Count > 0) result.Add(new OverrideChange(y.Make, y.Model, "changed", changes));
        }

        return result.OrderBy(o => o.Make, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.Model ?? "", StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool IsPageOp(OverrideOp o) => o.Op is OverrideOp.AddPage or OverrideOp.PatchPage or OverrideOp.RemovePage;

    private static void CompareOps(OverrideLayer a, OverrideLayer b, List<FieldChange> into, ref int formatting)
    {
        static string? Target(OverrideOp o) => o.Op is OverrideOp.AddPage or OverrideOp.PatchPage or OverrideOp.RemovePage ? "page:" + (o.Id ?? o.Page?.Id) : o.Id ?? o.Test?.Id;
        var ao = a.Ops.Where(o => Target(o) is not null).GroupBy(Target).ToDictionary(g => g.Key!, g => g.First(), StringComparer.Ordinal);
        var bo = b.Ops.Where(o => Target(o) is not null).GroupBy(Target).ToDictionary(g => g.Key!, g => g.First(), StringComparer.Ordinal);
        foreach (var (id, o) in bo.Where(x => !ao.ContainsKey(x.Key))) into.Add(new FieldChange($"ops[{id}]", null, o.Op));
        foreach (var (id, o) in ao.Where(x => !bo.ContainsKey(x.Key))) into.Add(new FieldChange($"ops[{id}]", o.Op, null));
        foreach (var (id, x) in ao.Where(x => bo.ContainsKey(x.Key)))
        {
            var y = bo[id];
            var p = $"ops[{id}].";
            Plain(p + "op", x.Op, y.Op, into);
            Plain(p + "after", Blank(x.After), Blank(y.After), into);
            if (IsPageOp(x) || IsPageOp(y)) ComparePageNodes(x.Set, y.Set, p + "set", into, ref formatting);
            else
            {
                var fa = Flatten(x.Set);
                var fb = Flatten(y.Set);
                foreach (var k in fa.Keys.Union(fb.Keys).OrderBy(k => k, StringComparer.Ordinal))
                {
                    fa.TryGetValue(k, out var va);
                    fb.TryGetValue(k, out var vb);
                    if (k.StartsWith("limits.", StringComparison.Ordinal) || k is "formula" or "when" or "applies") Formula(p + "set." + k, va, vb, into, ref formatting);
                    else Plain(p + "set." + k, va, vb, into);
                }
            }

            if (x.Page is not null || y.Page is not null)
                ComparePageNodes(x.Page is null ? null : SuiteJson.PageNode(x.Page), y.Page is null ? null : SuiteJson.PageNode(y.Page), p + "page", into, ref formatting);
            if (x.Test is not null || y.Test is not null)
            {
                if (x.Test is null) into.Add(new FieldChange(p + "test", null, y.Test!.Name));
                else if (y.Test is null) into.Add(new FieldChange(p + "test", x.Test.Name, null));
                else CompareTest(x.Test, y.Test, p + "test.", into, ref formatting);
            }
        }
    }

    private static Dictionary<string, string?> Flatten(JsonObject? node)
    {
        var map = new Dictionary<string, string?>(StringComparer.Ordinal);

        void Walk(string path, JsonNode? n)
        {
            if (n is JsonObject o)
                foreach (var kv in o) Walk(path.Length == 0 ? kv.Key : path + "." + kv.Key, kv.Value);
            else
                map[path] = n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n?.ToJsonString();
        }

        if (node is not null) Walk("", node);
        return map;
    }

    private static IReadOnlyList<FieldChange> ComparePages(IReadOnlyList<SuitePage> a, IReadOnlyList<SuitePage> b, ref int formatting)
    {
        var into = new List<FieldChange>();
        ComparePageNodes(new JsonArray(a.Select(p => (JsonNode?)SuiteJson.PageNode(p)).ToArray()), new JsonArray(b.Select(p => (JsonNode?)SuiteJson.PageNode(p)).ToArray()), "pages", into, ref formatting);
        return into;
    }

    private static string? PageText(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n?.ToJsonString();

    private static void ComparePageNodes(JsonNode? a, JsonNode? b, string path, List<FieldChange> into, ref int formatting)
    {
        if (JsonNode.DeepEquals(a, b)) return;
        if (a is JsonObject ao && b is JsonObject bo)
        {
            foreach (var k in ao.Select(p => p.Key).Union(bo.Select(p => p.Key), StringComparer.Ordinal))
                ComparePageNodes(ao[k], bo[k], path + "." + k, into, ref formatting);
            return;
        }
        if (a is JsonArray aa && b is JsonArray ba)
        {
            if (path == "pages" || path.EndsWith(".tables", StringComparison.Ordinal) || path.EndsWith(".columns", StringComparison.Ordinal) || path.EndsWith(".cells", StringComparison.Ordinal))
            {
                var ad = aa.OfType<JsonObject>().GroupBy(o => o["id"]!.GetValue<string>()).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
                var bd = ba.OfType<JsonObject>().GroupBy(o => o["id"]!.GetValue<string>()).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
                foreach (var id in ad.Keys.Union(bd.Keys, StringComparer.Ordinal))
                {
                    ad.TryGetValue(id, out var av); bd.TryGetValue(id, out var bv);
                    ComparePageNodes(av, bv, path + "[" + id + "]", into, ref formatting);
                    if (path.EndsWith(".columns", StringComparison.Ordinal) && av is not null && bv is not null && aa.IndexOf(av) != ba.IndexOf(bv))
                        into.Add(new FieldChange(path + "[" + id + "].position", (aa.IndexOf(av) + 1).ToString(CultureInfo.InvariantCulture), (ba.IndexOf(bv) + 1).ToString(CultureInfo.InvariantCulture)));
                }
                return;
            }
            if (path.EndsWith(".items", StringComparison.Ordinal) || path.EndsWith(".statColumns", StringComparison.Ordinal) || path.Contains(".import.columns.", StringComparison.Ordinal))
            {
                var av = aa.Select(PageText).ToList(); var bv = ba.Select(PageText).ToList();
                foreach (var item in av.Where(v => !bv.Any(n => n.Norm() == v.Norm()))) into.Add(new FieldChange(path + "[" + item + "]", item, null));
                foreach (var item in bv.Where(v => !av.Any(n => n.Norm() == v.Norm()))) into.Add(new FieldChange(path + "[" + item + "]", null, item));
                if (av.Count == bv.Count && av.All(v => bv.Any(n => n.Norm() == v.Norm())) && !av.Select(TextTools.Norm).SequenceEqual(bv.Select(TextTools.Norm)) && path.EndsWith(".items", StringComparison.Ordinal)) Plain(path, PageText(a), PageText(b), into);
                return;
            }
            // Row labels, defaults and demo are positional arrays, replaced as a whole.
        }
        if (path.EndsWith(".formula", StringComparison.Ordinal)) Formula(path, PageText(a), PageText(b), into, ref formatting);
        else Plain(path, PageText(a), PageText(b), into);
    }
}
