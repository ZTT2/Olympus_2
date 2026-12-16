using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The register's Tag chip (Q70), Site group chip (Q31) and their two optional columns.</summary>
public sealed partial class EquipmentRegisterViewModel
{
    /// <summary>The Tag chip (Q70).</summary>
    private TagFilter TagChip => field ??= new TagFilter(Filters);

    /// <summary>The Site group chip (Q31).</summary>
    private SiteGroupFilter GroupChip => field ??= new SiteGroupFilter(Filters);

    /// <summary>Reads the tags and the site groups of the rows just shown, and gives both chips their choices.</summary>
    private void ReadTagsAndSystems()
    {
        TagChip.Refresh();
        var tree = HealthSystemTree.Empty;
        try
        {
            GroupChip.Refresh();
            tree = HealthSystemTree.Read();
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not read the site groups", e);   // the register shows without them
        }

        foreach (var row in _all)
        {
            row.TagsText = TagChip.TextOf(row.SiteId, row.UnitId);
            row.HealthSystem = tree.GroupOf(row.SiteId)?.Path ?? string.Empty;
        }
    }
}
