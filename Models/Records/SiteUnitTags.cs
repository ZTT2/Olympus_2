using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Records;

/// <summary>
/// Free coloured tags on sites and units (Q70), on the shared <see cref="RecordTags"/> and <see cref="TagPalette"/>. The tag names and
/// colours are one practice list in the settings (staff only, like the tags). A unit also has its site's tags: a filter for
/// "Rural" finds the units of a rural site.
/// </summary>
public static class SiteUnitTags
{
    public const string SiteEntity = "Site", UnitEntity = "Unit";

    /// <summary>The setting with the tag names and colours. It syncs to staff; it is not on <c>AppSettingScope.ClientKeys</c>, so it never goes to a client account.</summary>
    public const string SettingKey = "SiteUnitTagPalette";

    private static readonly TagDefinition[] Starter = [new("Rural", "Info"), new("After hours", "Warn"), new("Mobile", "Ok")];

    /// <summary>The practice's tags, with any tag a record has that is not in the list (grey).</summary>
    public static List<TagDefinition> Palette()
    {
        var defined = TagPalette.Parse(AppSettings.Get(SettingKey), Starter);
        var used = RecordTags.AllOf(SiteEntity).Values.Concat(RecordTags.AllOf(UnitEntity).Values).SelectMany(t => t).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Where(t => !defined.Any(d => Same(d.Name, t))).Order(StringComparer.CurrentCultureIgnoreCase);
        return [.. defined, .. used.Select(t => new TagDefinition(t, "Neutral"))];
    }

    /// <summary>
    /// Saves the tags of one site or unit, and adds its new tags and changed colours to the practice's list, in one transaction with
    /// the history. Physicists and administrators.
    /// </summary>
    public static void Save(string entity, int id, IReadOnlyList<TagDefinition> tags)
    {
        ClientAccess.EnsureCanEdit();
        if (entity is not (SiteEntity or UnitEntity)) throw new ArgumentException("Only sites and units have these tags.", nameof(entity));
        if (TagPalette.Validate(tags) is { } problem) throw new ArgumentException(problem.Replace("label", "tag", StringComparison.Ordinal));
        if (tags.Count > RecordTags.MaxTags) throw new ArgumentException($"A record can have at most {RecordTags.MaxTags} tags.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var key = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var before = RecordTags.Get(transaction, entity, id);
        if (RecordTags.Set(transaction, entity, id, tags.Select(t => t.Name)))
            AuditTrail.Record(transaction, entity, key, AuditTrail.Changed, "Tags", RecordTags.FormatInput(before), RecordTags.FormatInput(RecordTags.Get(transaction, entity, id)));

        // The newest list of the database, not the one the dialog read: another tag added meanwhile stays.
        var stored = AppSettings.Get(transaction, SettingKey);
        var palette = TagPalette.Parse(stored, Starter);
        foreach (var tag in RecordTags.Clean(tags.Select(t => t.Name)).Select(n => tags.First(t => Same(t.Name.Replace(";", ",").Trim(), n)) with { Name = n }))
        {
            var at = palette.FindIndex(p => Same(p.Name, tag.Name));
            if (at < 0) palette.Add(tag);
            else palette[at] = palette[at] with { Tone = tag.Tone };
        }

        if (TagPalette.Format(palette) is var text && text != (stored ?? TagPalette.Format(Starter)))
        {
            AppSettings.Set(transaction, SettingKey, text);
            AuditTrail.Record(transaction, "Setting", SettingKey, AuditTrail.Changed, SettingKey, stored, text);
        }

        transaction.Commit();
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);
}

/// <summary>The tags of every site and unit, read once: what the Tag filter chip and the search use.</summary>
public sealed class TagIndex
{
    private readonly IReadOnlyDictionary<int, List<string>> _sites, _units;

    private TagIndex(IReadOnlyDictionary<int, List<string>> sites, IReadOnlyDictionary<int, List<string>> units)
    {
        _sites = sites;
        _units = units;
        Names = sites.Values.Concat(units.Values).SelectMany(t => t).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static TagIndex Empty { get; } = new(new Dictionary<int, List<string>>(), new Dictionary<int, List<string>>());

    /// <summary>Empty for a client or a trainee, whose account never sees tags.</summary>
    public static TagIndex Read()
    {
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser)) return Empty;
        try
        {
            return new TagIndex(RecordTags.AllOf(SiteUnitTags.SiteEntity), RecordTags.AllOf(SiteUnitTags.UnitEntity));
        }
        catch (SqliteException e)
        {
            Services.LogService.Warn("Could not read the tags", e);   // the page shows without the Tag chip
            return Empty;
        }
    }

    /// <summary>Every tag a site or unit has.</summary>
    public IReadOnlyList<string> Names { get; }

    public IReadOnlyList<string> OfSite(int? siteId) => siteId is { } id && _sites.TryGetValue(id, out var tags) ? tags : [];

    /// <summary>The unit's own tags, then its site's.</summary>
    public IReadOnlyList<string> OfUnit(int? unitId, int? siteId) =>
        (unitId is { } id && _units.TryGetValue(id, out var own) ? own : []).Concat(OfSite(siteId)).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();

    public bool Has(string tag, int? siteId, int? unitId) => OfUnit(unitId, siteId).Contains(tag, StringComparer.CurrentCultureIgnoreCase);
}
