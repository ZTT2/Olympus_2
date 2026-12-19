using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Services;

/// <summary>Model lore for the units of a visit briefing (B4.18, SWS.01): one section per make and model, reworded when a Claude key is set.</summary>
public static class ModelLoreBriefing
{
    /// <summary>
    /// The sections for the models of <paramref name="units"/> (a model once, in the order first met; none for a model without lore).
    /// Reads the database: call off the UI thread. The Claude rewording keeps the numbers or falls back to the rules' lines.
    /// </summary>
    public static async Task<IReadOnlyList<ModelLoreSection>> ForAsync(IEnumerable<Units> units, CancellationToken cancel = default)
    {
        var found = new List<(string Model, IReadOnlyList<LoreLine> Lines)>();
        var seen = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var unit in units)
        {
            var group = ModalityGroup.ForModality(unit.Modality)?.Name;
            var key = unit.ReferenceModelID is { } r ? "ref:" + r : $"{group}|{unit.Make?.Trim()}|{unit.Model?.Trim()}";
            if (group is null || !seen.Add(key)) continue;
            var lines = ModelLoreStore.For(group, unit.ReferenceModelID, unit.Make, unit.Model);
            if (lines.Count > 0) found.Add((Units.MakeModelLabel(unit), lines));
        }

        if (found.Count == 0) return [];
        var all = found.SelectMany(f => f.Lines.Select(l => l.Text)).ToList();
        var (words, reworded) = await ModelLoreReader.RewordAsync(all, cancel).ConfigureAwait(false);
        var at = 0;
        var sections = new List<ModelLoreSection>();
        foreach (var (model, lines) in found)
        {
            var mine = words.Skip(at).Take(lines.Count).ToList();
            sections.Add(new ModelLoreSection(model, mine, reworded && !mine.SequenceEqual(lines.Select(l => l.Text))));
            at += lines.Count;
        }
        return sections;
    }
}
