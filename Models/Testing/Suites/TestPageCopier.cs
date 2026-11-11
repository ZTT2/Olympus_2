using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Models.Testing.Suites;
public static class TestPageCopier
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Json), Json)!;
    public static string Unique(string id, IEnumerable<string> existing)
    {
        var ids = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidate = id;
        for (var n = 2; ids.Contains(candidate); n++) candidate = id + "_" + n;
        return candidate;
    }
    /// <summary>Copies a test with its owned pages. A shared page the test reads (directly or through page formulas) becomes an independent owned copy of the new test; the originals are never changed.</summary>
    public static LibraryCopy Copy(SuiteTest test, IReadOnlyList<SuitePage> owned, SuiteDefinition target, IReadOnlyList<SuitePage>? sharedRead = null)
    {
        var copy = Clone(test); copy.Id = Unique(string.IsNullOrWhiteSpace(test.Id) ? "test" : test.Id, target.Tests.Select(t => t.Id));
        copy.PreviousIds = null;
        var source = owned.ToList();
        if (sharedRead is { Count: > 0 })
        {
            var ownedIds = owned.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
            var candidates = sharedRead.Where(p => !ownedIds.Contains(p.Id)).GroupBy(p => p.Id, StringComparer.Ordinal).Select(g => g.First()).ToList();
            var used = PageReadAnalysis.Analyze(owned.Concat(candidates).ToList(), new[] { test }).PagesByTest.GetValueOrDefault(test.Id);
            if (used is not null) source.AddRange(candidates.Where(p => used.Contains(p.Id)));
        }
        var pages = source.Select(Clone).ToList();
        var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
        var taken = target.Pages.Select(p => p.Id).Concat(target.Overrides.SelectMany(l => l.Ops).Where(o => o.Op == OverrideOp.AddPage && o.Page is not null).Select(o => o.Page!.Id)).ToList();
        foreach (var page in pages)
        {
            var id = Unique(page.Id, taken); taken.Add(id); mapping["data." + page.Id] = "data." + id;
            page.Id = id; page.Test = copy.Id;
        }
        Rewrite(copy, pages, mapping);
        return new(copy, pages);
    }
    public static void Rewrite(SuiteTest test, IEnumerable<SuitePage> pages, IReadOnlyDictionary<string, string> mapping)
    {
        test.Formula = RewriteFormula(test.Formula, mapping);
        test.Applies = RewriteFormula(test.Applies, mapping);
        if (test.Limits is { } limits)
        { limits.Min = RewriteFormula(limits.Min, mapping); limits.Max = RewriteFormula(limits.Max, mapping); limits.Pass = RewriteFormula(limits.Pass, mapping); }
        foreach (var page in pages)
        {
            foreach (var cell in page.Cells) cell.Formula = RewriteFormula(cell.Formula, mapping);
            foreach (var column in page.Tables.SelectMany(t => t.Columns)) column.Formula = RewriteFormula(column.Formula, mapping, true);
        }
    }
    public static string? RewriteFormula(string? text, IReadOnlyDictionary<string, string> mapping, bool rowVariables = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        var parsed = FormulaParser.Parse(text, false, rowVariables);
        if (parsed.Root is null) return text;
        var changes = new List<(int Start, int Length, string Text)>();
        FormulaWalker.Walk(parsed.Root, node =>
        {
            if (node is not VariableExpr variable) return;
            foreach (var pair in mapping.OrderByDescending(p => p.Key.Length))
                if (variable.Raw == pair.Key || variable.Raw.StartsWith(pair.Key + ".", StringComparison.Ordinal))
                { changes.Add((variable.Start, variable.Length, "{" + pair.Value + variable.Raw[pair.Key.Length..] + "}")); break; }
        });
        foreach (var change in changes.OrderByDescending(c => c.Start)) text = text.Remove(change.Start, change.Length).Insert(change.Start, change.Text);
        return text;
    }
}
