using System.Linq;
using Olympus_2.Models.Records;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Tag chip of a filter bar (Q70, shared block): any page whose rows belong to a site or a unit adds it with one field, calls
/// <see cref="Refresh"/> when it shows fresh rows, and asks <see cref="Keep"/> for each row. No chip while nothing has a tag.
/// </summary>
public sealed class TagFilter(FilterBarState filters)
{
    public const string Key = "Tag";

    private TagIndex _index = TagIndex.Empty;

    /// <summary>Reads the tags again and gives the chip its choices; the chosen tag stays.</summary>
    public void Refresh()
    {
        _index = TagIndex.Read();
        if (filters.Chip(Key) is { } chip ? chip.Options.SequenceEqual(_index.Names) : _index.Names.Count == 0) return;
        var kept = filters.CaptureInto(new ListViewState());
        if (filters.Chip(Key) is { } old) filters.Remove(old);
        if (_index.Names.Count > 0) filters.AddChoice(Key, "Tag", _index.Names);
        filters.ApplyFrom(kept);
    }

    /// <summary>True when the row's site or unit has the chosen tag, or no tag is chosen. Any thread.</summary>
    public bool Keep(FilterQuery query, int? siteId, int? unitId) => query.ValueOf(Key) is not { } tag || _index.Has(tag, siteId, unitId);

    public string TextOf(int? siteId, int? unitId) => string.Join(", ", _index.OfUnit(unitId, siteId));
}
