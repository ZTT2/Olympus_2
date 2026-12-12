using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>One phase on the phase map (SMD.09): its place in the grid (column = steps from the first phase) and what is wrong with it.</summary>
public sealed record PhaseMapNode(int Phase, string Name, int Column, int Row, bool IsReachable, bool IsEnd);

/// <summary>One trigger on the phase map: from a phase to another, its label ("60 s", "adrenaline") and whether it is timed.</summary>
public sealed record PhaseMapEdge(int From, int To, string Label, bool IsTimed);

/// <summary>
/// A scenario's phases as a flow chart (SMD.09, pure): each phase a box, each trigger an arrow, laid out left to right by how
/// many steps it is from the first phase. It names what authors miss: phases no trigger reaches, and phases with no way on
/// that are not meant as an end.
/// </summary>
public sealed record PhaseMap(IReadOnlyList<PhaseMapNode> Nodes, IReadOnlyList<PhaseMapEdge> Edges)
{
    public int Columns => Nodes.Count == 0 ? 0 : Nodes.Max(n => n.Column) + 1;
    public int Rows => Nodes.Count == 0 ? 0 : Nodes.Max(n => n.Row) + 1;

    public static readonly PhaseMap Empty = new([], []);

    public static PhaseMap Of(Scenario scenario)
    {
        var phases = scenario.Phases;
        if (phases.Count == 0) return Empty;
        var depth = new int?[phases.Count];
        depth[0] = 0;
        var queue = new Queue<int>([0]);
        while (queue.Count > 0)
        {
            var i = queue.Dequeue();
            foreach (var t in phases[i].Triggers.Where(t => t.GoTo >= 0 && t.GoTo < phases.Count && depth[t.GoTo] is null))
            {
                depth[t.GoTo] = depth[i] + 1;
                queue.Enqueue(t.GoTo);
            }
        }

        // Phases no trigger reaches go in a column of their own after the rest.
        var lastColumn = depth.Max(d => d ?? 0) + 1;
        var rows = new Dictionary<int, int>();
        var nodes = new List<PhaseMapNode>();
        for (var i = 0; i < phases.Count; i++)
        {
            var column = depth[i] ?? lastColumn;
            var row = rows.GetValueOrDefault(column);
            rows[column] = row + 1;
            nodes.Add(new PhaseMapNode(i, phases[i].Name, column, row, depth[i] is not null, phases[i].Triggers.Count == 0));
        }

        var edges = phases.SelectMany((p, i) => p.Triggers.Where(t => t.GoTo >= 0 && t.GoTo < phases.Count)
            .Select(t => new PhaseMapEdge(i, t.GoTo, Label(t), t.Kind == PhaseTriggerKind.AfterSeconds))).ToList();
        return new PhaseMap(nodes, edges);
    }

    /// <summary>"60 s", "3 min" or the action's name.</summary>
    public static string Label(PhaseTrigger t) => t.Kind == PhaseTriggerKind.AfterSeconds
        ? t.Seconds >= 120 && t.Seconds % 60 == 0 ? $"{t.Seconds / 60:0} min" : $"{t.Seconds:0} s"
        : SimActions.Name(t.ActionKey ?? string.Empty);

    /// <summary>What an author should look at: phases nothing reaches, and how many phases end the scenario.</summary>
    public IReadOnlyList<string> Warnings()
    {
        var w = Nodes.Where(n => !n.IsReachable).Select(n => $"No trigger reaches phase {n.Phase + 1} ({n.Name}).").ToList();
        var ends = Nodes.Count(n => n.IsEnd && n.IsReachable);
        if (Nodes.Count > 0 && ends == 0) w.Add("Every phase moves on: the scenario has no end phase.");
        return w;
    }
}
