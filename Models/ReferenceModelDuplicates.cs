using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// Duplicate reference models (RES.08): models of one modality group whose make is the same brand (<see cref="MakeNames.Brand"/>:
/// "GE HealthCare" and "GE Medical Systems") and whose model names differ only by case, spaces or punctuation ("Revolution EVO",
/// "Revolution-Evo"). Pure: finding the groups, the suggested entry to keep and the merged values.
/// </summary>
public static class ReferenceModelDuplicates
{
    /// <summary>The key two duplicates share: modality group, brand, and the model name's letters and digits.</summary>
    public static string Key(ReferenceModel model) =>
        $"{model.Modality.Norm()}|{MakeNames.Brand(model.Make).Norm()}|{Letters(model.Model)}";

    private static string Letters(string? text) => new((text ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>The groups of two or more models that share a key, largest first, each kept entry first (<see cref="SuggestKept"/>).</summary>
    public static List<List<ReferenceModel>> Find(IEnumerable<ReferenceModel> models, Func<ReferenceModel, int>? unitsOf = null) =>
        models.Where(m => !string.IsNullOrWhiteSpace(m.Make) && !string.IsNullOrWhiteSpace(m.Model) && Letters(m.Model).Length > 0)
            .GroupBy(Key)
            .Where(g => g.Count() > 1)
            .Select(g =>
            {
                var kept = SuggestKept(g.ToList(), unitsOf);
                return new[] { kept }.Concat(g.Where(m => !ReferenceEquals(m, kept))).ToList();
            })
            .OrderByDescending(g => g.Count).ThenBy(g => g[0].DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>The entry to keep: the one most units use, then the one with most values filled, then the oldest.</summary>
    public static ReferenceModel SuggestKept(IReadOnlyList<ReferenceModel> group, Func<ReferenceModel, int>? unitsOf = null) =>
        group.OrderByDescending(m => unitsOf?.Invoke(m) ?? 0)
            .ThenByDescending(m => m.Values.Count(v => !string.IsNullOrWhiteSpace(v.Value)))
            .ThenBy(m => m.Id ?? int.MaxValue)
            .First();

    /// <summary>
    /// The kept model after the merge: its own values stay; each field it has empty takes the first merged model's value with that
    /// value's source; the merged models' notes are added under its notes. Unit type, make and model name stay the kept entry's.
    /// </summary>
    public static ReferenceModel MergeInto(ReferenceModel kept, IEnumerable<ReferenceModel> merged)
    {
        var result = kept.Clone();
        var notes = new List<string>();
        if (!string.IsNullOrWhiteSpace(kept.Notes)) notes.Add(kept.Notes.Trim());
        foreach (var other in merged)
        {
            foreach (var (key, value) in other.Values)
            {
                if (string.IsNullOrWhiteSpace(value) || !string.IsNullOrWhiteSpace(result[key])) continue;
                result[key] = value;
                if (other.Sources.CurrentFor(key, value) is { } source) result.Sources.Set(key, source);
                else result.Sources.Remove(key);
            }
            if (!string.IsNullOrWhiteSpace(other.Notes) && !notes.Contains(other.Notes.Trim(), StringComparer.Ordinal))
                notes.Add(other.Notes.Trim());
        }
        result.Notes = notes.Count == 0 ? null : string.Join(Environment.NewLine + Environment.NewLine, notes);
        return result;
    }
}
