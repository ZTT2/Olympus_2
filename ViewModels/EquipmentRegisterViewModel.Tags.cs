using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The register's Tag chip (Q70), Health system chip (Q31) and their two optional columns.</summary>
public sealed partial class EquipmentRegisterViewModel
{
    public const string HealthSystemKey = "HealthSystem";

    /// <summary>The Tag chip (Q70).</summary>
    private TagFilter TagChip => field ??= new TagFilter(Filters);

    /// <summary>Reads the tags and the health systems of the rows just shown, and gives both chips their choices.</summary>
    private void ReadTagsAndSystems()
    {
        TagChip.Refresh();
        var systems = new Dictionary<int, string>();
        try
        {
            systems = HealthSystems.All().ToDictionary(s => s.Id, s => s.Name);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not read the health systems", e);   // the register shows without them
        }

        var ofSite = _sites.Where(s => s.SiteID is not null && s.HealthSystemID is { } id && systems.ContainsKey(id)).ToDictionary(s => s.SiteID!.Value, s => systems[s.HealthSystemID!.Value]);
        foreach (var row in _all)
        {
            row.TagsText = TagChip.TextOf(row.SiteId, row.UnitId);
            row.HealthSystem = ofSite.GetValueOrDefault(row.SiteId) ?? string.Empty;
        }

        var names = ofSite.Values.Distinct().Order(System.StringComparer.CurrentCultureIgnoreCase).ToList();
        if (Filters.Chip(HealthSystemKey) is { } chip ? chip.Options.SequenceEqual(names) : names.Count == 0) return;
        var kept = Filters.CaptureInto(new ListViewState());
        if (Filters.Chip(HealthSystemKey) is { } old) Filters.Remove(old);
        if (names.Count > 0) Filters.AddChoice(HealthSystemKey, "Health system", names);
        Filters.ApplyFrom(kept);
    }
}
