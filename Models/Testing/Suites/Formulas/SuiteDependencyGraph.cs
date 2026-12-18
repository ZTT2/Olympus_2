using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>
/// Which tests of a resolved suite read which other tests' results (spec §4.8). There is an edge A → B when a
/// formula or limit of A contains <c>{test.B.result}</c>. Built from the formula text alone (formulas that don't
/// parse add no edges). Pure and total: cycles are found, never followed.
/// </summary>
public sealed class SuiteDependencyGraph
{
    private readonly List<string> _ids = new();
    private readonly List<List<int>> _deps = new();
    private readonly List<List<int>> _dependants = new();

    private SuiteDependencyGraph()
    {
        Order = Array.Empty<string>();
        Unordered = Array.Empty<string>();
        Cycles = Array.Empty<IReadOnlyList<string>>();
        CyclicTests = new HashSet<string>(StringComparer.Ordinal);
    }

    /// <summary>
    /// A topological order: every test comes after the tests it reads. Ties are broken by suite position
    /// (Kahn's algorithm), so the order is deterministic. Leaves out the tests in <see cref="Unordered"/>.
    /// </summary>
    public IReadOnlyList<string> Order { get; private set; }

    /// <summary>Tests that can't be ordered: those on a cycle, and those that (indirectly) read a test on a cycle.</summary>
    public IReadOnlyList<string> Unordered { get; private set; }

    /// <summary>
    /// Circular references as closed paths that follow the edges and repeat the first id at the end
    /// (<c>hvl, kvpAccuracy, hvl</c>; <c>a, a</c> for a self-reference). Each starts at its test that comes first
    /// in the suite. Every test on a cycle is in at least one.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> Cycles { get; private set; }

    /// <summary>The tests that lie on at least one cycle.</summary>
    public ISet<string> CyclicTests { get; private set; }

    public IReadOnlyList<string> TestIds => _ids;

    public static SuiteDependencyGraph Build(IReadOnlyList<SuiteTest> tests)
    {
        var graph = new SuiteDependencyGraph();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var t in tests)
        {
            if (index.ContainsKey(t.Id)) continue;
            index[t.Id] = graph._ids.Count;
            graph._ids.Add(t.Id);
            graph._deps.Add(new List<int>());
            graph._dependants.Add(new List<int>());
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in tests)
        {
            if (!seen.Add(t.Id) || t.IsChecklist) continue;
            var source = index[t.Id];
            var found = new SortedSet<int>();
            foreach (var text in new[] { t.Formula, t.Limits?.Min, t.Limits?.Max, t.Limits?.Pass, t.When }.Concat(t.AuthorityLimitFormulas))
            {
                if (string.IsNullOrWhiteSpace(text)) continue;
                var parsed = FormulaParser.Parse(text);
                if (parsed.Root is null) continue;
                foreach (var id in FormulaWalker.TestIds(parsed.Root))
                    if (index.TryGetValue(id, out var to)) found.Add(to);
            }

            foreach (var to in found)
            {
                graph._deps[source].Add(to);
                graph._dependants[to].Add(source);
            }
        }

        graph.FindCycles();
        graph.ComputeOrder();
        return graph;
    }

    private readonly Dictionary<string, IReadOnlyList<string>> _pagesRead = new(StringComparer.Ordinal);
    public SuiteDependencyGraph? PageGraph { get; private set; }
    public IReadOnlyList<string> PagesReadBy(string testId) => _pagesRead.GetValueOrDefault(testId) ?? Array.Empty<string>();
    public static SuiteDependencyGraph Build(IReadOnlyList<SuiteTest> tests, IReadOnlyList<SuitePage> pages)
    {
        var graph = Build(tests); var nodes = new List<(string Id, string? Formula, string Page, PageTable? Table)>();
        foreach (var page in pages)
        {
            foreach (var table in page.Tables)
                foreach (var c in table.Columns.Where(c => c.Kind == PageColumn.Calculated)) nodes.Add((page.Id+"."+table.Id+"."+c.Id,c.Formula,page.Id,table));
            foreach (var c in page.Cells.Where(c => c.Kind == PageColumn.Calculated)) nodes.Add((page.Id+"."+c.Id,c.Formula,page.Id,null));
        }
        var pg = new SuiteDependencyGraph(); var index = new Dictionary<string,int>(StringComparer.Ordinal);
        foreach (var node in nodes)
            if (index.TryAdd(node.Id,pg._ids.Count)) { pg._ids.Add(node.Id); pg._deps.Add(new()); pg._dependants.Add(new()); }
        foreach (var node in nodes)
        {
            var root = FormulaParser.Parse(node.Formula,false,node.Table is not null).Root; if (root is null) continue;
            var deps = FormulaWalker.DataReferences(root).Where(r => !r.RowReference).Select(r => r.NodeId).ToList();
            if (node.Table is not null)
                deps.AddRange(FormulaWalker.InputIds(root).Select(id => node.Page+"."+node.Table.Id+"."+id));
            var from = index[node.Id];
            foreach (var dep in deps.Distinct(StringComparer.Ordinal))
                if (index.TryGetValue(dep,out var to)) { pg._deps[from].Add(to); pg._dependants[to].Add(from); }
        }
        pg.FindCycles(); pg.ComputeOrder(); graph.PageGraph = pg;
        var analysis = PageReadAnalysis.Analyze(pages,tests);
        foreach (var test in tests)
            graph._pagesRead[test.Id] = pages.Where(p => analysis.PagesByTest.GetValueOrDefault(test.Id)?.Contains(p.Id) == true).Select(p => p.Id).Distinct(StringComparer.Ordinal).ToList();
        return graph;
    }

    /// <summary>The ids the test reads, in suite order. Empty for an unknown id.</summary>
    public IReadOnlyList<string> DependsOn(string id) =>
        IndexOf(id) is { } i ? _deps[i].Select(j => _ids[j]).ToList() : PageGraph?.DependsOn(id) ?? Array.Empty<string>();

    /// <summary>The ids that read this test directly, in suite order.</summary>
    public IReadOnlyList<string> DirectDependants(string id) =>
        IndexOf(id) is { } i ? _dependants[i].OrderBy(j => j).Select(j => _ids[j]).ToList() : Array.Empty<string>();

    /// <summary>
    /// The tests to re-evaluate after the reading of <paramref name="id"/> changed: the test itself, then its
    /// transitive dependants, in evaluation order.
    /// </summary>
    public IReadOnlyList<string> AffectedBy(string id)
    {
        if (IndexOf(id) is not { } start) return Array.Empty<string>();
        var seen = new HashSet<int> { start };
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var next in _dependants[current])
                if (seen.Add(next)) queue.Enqueue(next);
        }

        var result = new List<string>();
        if (Order.Contains(id, StringComparer.Ordinal) || Unordered.Contains(id, StringComparer.Ordinal)) result.Add(id);
        result.AddRange(Order.Where(o => !string.Equals(o, id, StringComparison.Ordinal) && seen.Contains(_ids.IndexOf(o))));
        return result;
    }

    private int? IndexOf(string id)
    {
        var i = _ids.IndexOf(id);
        return i < 0 ? null : i;
    }

    private void ComputeOrder()
    {
        var remaining = _deps.Select(d => d.Count).ToArray();
        var done = new bool[_ids.Count];
        var order = new List<string>();
        while (true)
        {
            var next = -1;
            for (var i = 0; i < _ids.Count; i++)
            {
                if (done[i] || remaining[i] != 0) continue;
                next = i;
                break;
            }

            if (next < 0) break;
            done[next] = true;
            order.Add(_ids[next]);
            foreach (var d in _dependants[next]) remaining[d]--;
        }

        Order = order;
        Unordered = Enumerable.Range(0, _ids.Count).Where(i => !done[i]).Select(i => _ids[i]).ToList();
    }

    private void FindCycles()
    {
        var n = _ids.Count;
        var component = new int[n];
        Array.Fill(component, -1);
        var members = new List<List<int>>();

        // Tarjan's strongly connected components.
        var indexOf = new int[n];
        var lowLink = new int[n];
        var onStack = new bool[n];
        Array.Fill(indexOf, -1);
        var stack = new Stack<int>();
        var counter = 0;

        for (var v = 0; v < n; v++)
            if (indexOf[v] < 0) Connect(v);

        void Connect(int v)
        {
            indexOf[v] = lowLink[v] = counter++;
            stack.Push(v);
            onStack[v] = true;
            foreach (var w in _deps[v])
            {
                if (indexOf[w] < 0)
                {
                    Connect(w);
                    lowLink[v] = Math.Min(lowLink[v], lowLink[w]);
                }
                else if (onStack[w])
                {
                    lowLink[v] = Math.Min(lowLink[v], indexOf[w]);
                }
            }

            if (lowLink[v] != indexOf[v]) return;
            var group = new List<int>();
            int x;
            do
            {
                x = stack.Pop();
                onStack[x] = false;
                component[x] = members.Count;
                group.Add(x);
            } while (x != v);

            group.Sort();
            members.Add(group);
        }

        var cyclic = new HashSet<string>(StringComparer.Ordinal);
        var cycles = new List<IReadOnlyList<string>>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in members.OrderBy(g => g[0]))
        {
            if (group.Count == 1 && !_deps[group[0]].Contains(group[0])) continue;
            var covered = new HashSet<int>();
            foreach (var start in group)
            {
                if (covered.Contains(start)) continue;
                var path = ShortestCycleThrough(start, component);
                foreach (var node in path) covered.Add(node);
                var rotated = Rotate(path);
                var key = string.Join(",", rotated);
                if (keys.Add(key)) cycles.Add(rotated.Select(i => _ids[i]).ToList());
            }

            foreach (var node in group) cyclic.Add(_ids[node]);
        }

        Cycles = cycles;
        CyclicTests = cyclic;
    }

    /// <summary>The nodes of a shortest cycle through <paramref name="start"/>, inside its component (no repeat at the end).</summary>
    private List<int> ShortestCycleThrough(int start, int[] component)
    {
        var parent = new Dictionary<int, int> { [start] = -1 };
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var next in _deps[current])
            {
                if (component[next] != component[start]) continue;
                if (next == start)
                {
                    var path = new List<int>();
                    for (var at = current; at != -1; at = parent[at]) path.Add(at);
                    path.Reverse();
                    return path;
                }

                if (parent.TryAdd(next, current)) queue.Enqueue(next);
            }
        }

        return new List<int> { start };
    }

    /// <summary>Starts the cycle at its smallest suite position and closes it by repeating that node.</summary>
    private static List<int> Rotate(List<int> path)
    {
        var first = path.IndexOf(path.Min());
        var rotated = path.Skip(first).Concat(path.Take(first)).ToList();
        rotated.Add(rotated[0]);
        return rotated;
    }
}
