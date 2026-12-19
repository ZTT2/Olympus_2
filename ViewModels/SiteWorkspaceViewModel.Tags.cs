using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Records;

namespace Olympus_2.ViewModels;

/// <summary>Tags in the Site Workspace (Q70): Tags… in the ⋯ menu, the pills beside the record's state, and the tree's tag drop-down.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    public const string AllTags = "All tags";

    private TagIndex _tags = TagIndex.Empty;

    /// <summary>"All tags" and every tag a site or unit has; the drop-down shows once there is one.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasTagOptions))]
    private IReadOnlyList<string> _tagOptions = [AllTags];

    public bool HasTagOptions => TagOptions.Count > 1;

    [ObservableProperty] private string _tagChoice = AllTags;

    private bool IsTagFiltered => TagChoice != AllTags;

    partial void OnTagChoiceChanged(string value)
    {
        if (string.IsNullOrEmpty(value)) { TagChoice = AllTags; return; }
        OnPropertyChanged(nameof(HasSecondaryFilters));
        OnPropertyChanged(nameof(ShowTreeFiltersPanel));
        RebuildTree();
    }

    /// <summary>Takes the tags the tree was read with; a chosen tag that nothing has any more clears the filter.</summary>
    private void UseTags(TagIndex tags)
    {
        _tags = tags;
        IReadOnlyList<string> options = [AllTags, .. tags.Names];
        if (options.SequenceEqual(TagOptions)) return;
        var chosen = TagChoice;
        TagOptions = options;
        TagChoice = options.Contains(chosen) ? chosen : AllTags;
    }

    private bool PassesTag(int? siteId, int? unitId) => !IsTagFiltered || _tags.Has(TagChoice, siteId, unitId);

    /// <summary>The site group the site is in (Q31) beside its state.</summary>
    private static IEnumerable<WorkspaceBadge> SystemBadge(WorkspaceRecordData record) =>
        record is { Unit: null, HealthSystemName: { } name } ? [WorkspaceBadge.Of(StatusBadgeCell.Neutral, "Part of " + name)] : [];

    private static IEnumerable<WorkspaceBadge> TagBadges(WorkspaceRecordData record) => record.Tags.Select(t => WorkspaceBadge.Of(t.Tone, t.Name) with { IsTag = true });

    private void EditTags(Sites site, Units? unit) => Try("Tags", () =>
    {
        var id = unit is null ? site.SiteID : unit.id;
        if (id is not { } key) return;
        var siteTags = unit is null || site.SiteID is not { } siteId ? null : RecordTags.Get(SiteUnitTags.SiteEntity, siteId);
        EditTagsViewModel.Open(Dialog, unit is null ? SiteUnitTags.SiteEntity : SiteUnitTags.UnitEntity, key, unit is null ? site.Name ?? "this site" : Units.MakeModelLabel(unit), siteTags, () =>
        {
            NotifyUser("Tags", "Tags saved");
            ReloadRecord();
        });
    }, failure: "Could not read the tags.");
}
