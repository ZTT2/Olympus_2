using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>What a Resources entry is: a reference model, a catalogue entry or a resource.</summary>
public enum ResourceEntryKind
{
    ReferenceModel,
    Component,
    Resource
}

/// <summary>
/// A status pill of an entry (S5): unit type, completeness, how many units use it. Tone is one of the five pill tones
/// (<see cref="Controls.StatusBadgeCell"/> Ok, Warn, Bad, Info, Neutral).
/// </summary>
public sealed record EntryChip(string Label, string Tone)
{
    public bool IsOk => Tone == Controls.StatusBadgeCell.Ok;
    public bool IsWarn => Tone == Controls.StatusBadgeCell.Warn;
    public bool IsBad => Tone == Controls.StatusBadgeCell.Bad;
    public bool IsInfo => Tone == Controls.StatusBadgeCell.Info;
    public bool IsNeutral => !IsOk && !IsWarn && !IsBad && !IsInfo;
}

/// <summary>A link line of an entry: a linked unit (opens the Site Workspace) or another entry.</summary>
public sealed record EntryLink(string Title, string Subtitle, IRelayCommand? Open)
{
    public bool CanOpen => Open is not null;

    /// <summary>The unit's state as an S5 pill ("Retired"); null when there is nothing to say.</summary>
    public EntryChip? Pill { get; init; }
}

/// <summary>
/// One site of a model's Linked units (RES-09): the site's name and unit count, its units (each opens in the Site Workspace),
/// and the site itself opens in the Site Workspace (S9).
/// </summary>
public sealed record LinkedSiteGroup(string SiteName, string CountText, IRelayCommand? Open, IReadOnlyList<EntryLink> Units)
{
    public bool CanOpen => Open is not null;
}

/// <summary>
/// The selected Resources entry as both views show it: the Library's reading view (spec sheet, completeness, linked units,
/// notes, record) and the Simple view's detail pane (the detail-pane rule). Built when the selection changes; read-only.
/// </summary>
public sealed class ResourceArticleViewModel
{
    public const string NotFilled = "Not filled";

    private ResourceArticleViewModel(ResourceEntryKind kind, object item, string modality)
    {
        Kind = kind;
        Item = item;
        Modality = modality;
    }

    public ResourceEntryKind Kind { get; }

    /// <summary>The <see cref="ReferenceModel"/>, <see cref="ReferenceComponent"/> or <see cref="ResourceItem"/>.</summary>
    public object Item { get; }

    /// <summary>The resource tab the entry is filed under (a modality group or General).</summary>
    public string Modality { get; }

    public bool IsModel => Kind == ResourceEntryKind.ReferenceModel;
    public bool IsComponent => Kind == ResourceEntryKind.Component;
    public bool IsResource => Kind == ResourceEntryKind.Resource;

    /// <summary>"Reference model", "X-ray detector", or the resource's subtype ("NCRP Report").</summary>
    public string KindLabel { get; private init; } = string.Empty;

    /// <summary>The category the entry sits in, as the Library's tree names it: "Reference models", "Components", "Documents".</summary>
    public string GroupLabel => GroupName(Kind);

    public string Title { get; private init; } = string.Empty;

    /// <summary>One line under the title in the detail pane: "X-Ray reference model · X-Ray (Room)".</summary>
    public string Subtitle { get; private init; } = string.Empty;

    /// <summary>The reading view's opening paragraph.</summary>
    public string Lede { get; private init; } = string.Empty;

    public IReadOnlyList<EntryChip> Chips { get; private init; } = Array.Empty<EntryChip>();

    // ------------------------------------------------------------- completeness (Core fields)

    public int Filled { get; private init; }
    public int Total { get; private init; }
    public bool HasCompleteness => Total > 0;
    public double CompletenessPercent => Total == 0 ? 0 : Math.Round(100.0 * Filled / Total);
    public string CompletenessText => $"{Filled} of {Total} · {CompletenessPercent:0} %";

    public string CompletenessNote => Filled >= Total
        ? "Every core field is filled."
        : Filled == 0
            ? $"No core field is filled yet. Empty fields show as “{NotFilled}” below."
            : $"{(Total - Filled).Plural("core field")} {(Total - Filled == 1 ? "is" : "are")} empty. Empty fields show as “{NotFilled}” below.";

    /// <summary>Some core field is empty: the main action is "Fill Missing Fields" instead of "Edit".</summary>
    public bool IsIncomplete => HasCompleteness && Filled < Total;

    /// <summary>The main edit action's label.</summary>
    public string EditLabel => IsIncomplete ? (IsModel ? "Fill Missing Fields" : "Fill Fields") : "Edit";

    // ------------------------------------------------------------- body

    /// <summary>The specification (or a resource's details), grouped by section.</summary>
    public IReadOnlyList<DetailSection> Sections { get; private init; } = Array.Empty<DetailSection>();

    public IReadOnlyList<EntryLink> LinkedUnits { get; private init; } = Array.Empty<EntryLink>();
    public bool HasLinkedUnits => LinkedUnits.Count > 0;

    /// <summary>The linked units grouped by site, sites by name (RES-09).</summary>
    public IReadOnlyList<LinkedSiteGroup> LinkedSites { get; private init; } = Array.Empty<LinkedSiteGroup>();

    /// <summary>How many units the Linked units tab lists (its count).</summary>
    public int LinkedUnitCount => LinkedUnits.Count;

    // ------------------------------------------------------------- a model's S6 tabs (RES-10), the same in both views

    public const string SpecificationsTabName = "Specifications";
    public const string PerformanceTabName = "Performance averages";
    public const string ProtocolsTabName = "Protocols";
    public const string LinkedUnitsTabName = "Linked units";
    public const string SoftwareTabName = "Software versions";

    /// <summary>A model's tabs in order; Protocols only for CT.</summary>
    public IReadOnlyList<string> ModelTabs => IsModel
        ? string.Equals(Modality, ModalityGroup.CT, StringComparison.OrdinalIgnoreCase)
            ? new[] { SpecificationsTabName, PerformanceTabName, ProtocolsTabName, LinkedUnitsTabName, SoftwareTabName }
            : new[] { SpecificationsTabName, PerformanceTabName, LinkedUnitsTabName, SoftwareTabName }
        : Array.Empty<string>();

    /// <summary>The tab index (<see cref="ModalityResourcesViewModel.DetailsTabIndex"/>) of a tab name; -1 for another heading.</summary>
    public static int TabIndexOf(string name) => name switch
    {
        SpecificationsTabName => ModalityResourcesViewModel.BasicDetailsTab,
        PerformanceTabName => ModalityResourcesViewModel.PerformanceTab,
        ProtocolsTabName => ModalityResourcesViewModel.ProtocolsTab,
        LinkedUnitsTabName => ModalityResourcesViewModel.LinkedUnitsTab,
        SoftwareTabName => ModalityResourcesViewModel.SoftwareTab,
        _ => -1
    };

    /// <summary>Shown under "Linked units" when the list is empty.</summary>
    public string NoLinkedUnitsText => "No unit uses this model yet.";

    /// <summary>"Notes" or, for a resource, "Description".</summary>
    public string NotesLabel => IsResource ? "Description" : "Notes";

    /// <summary>The section heading of <see cref="NotesLabel"/>, in capitals like the other headings.</summary>
    public string NotesHeader => NotesLabel.ToUpperInvariant();

    /// <summary>The reading view shows the notes as a section; a document's description is already its opening paragraph.</summary>
    public bool ShowNotesSection => !IsResource;
    public string Notes { get; private init; } = string.Empty;
    public bool HasNotes => Notes.Length > 0;
    public string NotesOrPlaceholder => HasNotes ? Notes : IsResource ? "No description." : "No notes recorded.";

    /// <summary>The reading view's "Record" box.</summary>
    public IReadOnlyList<DetailRow> Record { get; private init; } = Array.Empty<DetailRow>();

    /// <summary>The headings of the reading view, in order, for its "On this page" list.</summary>
    public IReadOnlyList<string> Outline
    {
        get
        {
            var outline = new List<string>();
            if (HasCompleteness) outline.Add("Completeness");
            if (IsModel) return outline.Concat(ModelTabs).ToList();   // a model's sections are its tabs (RES-10)
            outline.AddRange(Sections.Select(s => s.Name));
            if (IsModel) outline.Add("Linked units");
            if (ShowNotesSection) outline.Add(NotesLabel);
            return outline;
        }
    }

    // ------------------------------------------------------------- builders

    /// <summary>The Library's name for a category of entries.</summary>
    public static string GroupName(ResourceEntryKind kind) => kind switch
    {
        ResourceEntryKind.ReferenceModel => "Reference models",
        ResourceEntryKind.Component => "Components",
        _ => "Documents"
    };

    /// <summary>The pill that says how complete an entry is: "Complete", "Partly filled 6/18" or "Specs empty"; null with no core fields.</summary>
    public static EntryChip? FillChip(int filled, int total) => ModelSpecStatus.Fill(filled, total);

    /// <summary>The number of core fields of a reference model's field list.</summary>
    public static int CoreTotal(ReferenceModel model) => ReferenceModelSchema.FieldsFor(model.Modality, model.UnitType).Count(f => f.IsCore);

    /// <summary>Filled and total core fields of a catalogue entry.</summary>
    public static (int Filled, int Total) CoreCounts(ReferenceComponent component)
    {
        var core = component.Fields.Where(f => f.IsCore).ToList();
        return (core.Count(f => !string.IsNullOrWhiteSpace(component[f.Key])), core.Count);
    }

    public static ResourceArticleViewModel ForModel(ReferenceModel model, IReadOnlyList<LinkedUnitRef> units, bool showSources = false)
    {
        var total = CoreTotal(model);
        var filled = model.FilledCount;
        var type = string.IsNullOrWhiteSpace(model.UnitType) ? model.Modality : model.UnitType.Trim();
        var chips = new List<EntryChip> { new(type, "Info") };
        if (FillChip(filled, total) is { } fill) chips.Add(fill);
        if (ModelSpecStatus.IsNameUnconfirmed(model)) chips.Add(new EntryChip("Name unconfirmed", "Warn"));
        chips.Add(new EntryChip(units.Count == 1 ? "1 unit uses this model" : $"{units.Count} units use this model", "Neutral"));
        return new ResourceArticleViewModel(ResourceEntryKind.ReferenceModel, model, model.Modality)
        {
            KindLabel = "Reference model",
            Title = string.IsNullOrWhiteSpace(model.DisplayName) ? "(no make or model)" : model.DisplayName,
            Subtitle = $"{model.Modality} reference model · {type}",
            Lede = $"{type} reference model. Units linked to it share its specifications and performance averages.",
            Chips = chips,
            Filled = filled,
            Total = total,
            Sections = ModalityResourcesViewModel.BuildSections(model, showSources),
            LinkedUnits = units.Select(LinkOf).ToList(),
            LinkedSites = units.GroupBy(u => (u.SiteId, u.SiteName))
                .OrderBy(g => g.Key.SiteName, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => new LinkedSiteGroup(g.Key.SiteName, g.Count().Plural("unit"),
                    SiteWorkspaceNavigator.IsAvailable ? new RelayCommand(() => SiteWorkspaceNavigator.Open(g.Key.SiteId)) : null,
                    g.Select(UnitLinkOf).ToList()))
                .ToList(),
            Notes = model.Notes?.Trim() ?? string.Empty,
            Record = new[]
            {
                Row("Category", $"{model.Modality} · Reference models"),
                Row("Created", Date(model.CreatedDate)),
                Row("Updated", Date(model.ModifiedDate))
            }
        };
    }

    public static ResourceArticleViewModel ForComponent(ReferenceComponent component, string modality, int fittedCount)
    {
        var (filled, total) = CoreCounts(component);
        var chips = new List<EntryChip> { new(component.KindLabel, "Neutral") };
        if (FillChip(filled, total) is { } fill) chips.Add(fill);
        chips.Add(new EntryChip(fittedCount == 1 ? "Fitted to 1 unit" : $"Fitted to {fittedCount} units", "Neutral"));
        return new ResourceArticleViewModel(ResourceEntryKind.Component, component, modality)
        {
            KindLabel = component.KindLabel,
            Title = string.IsNullOrWhiteSpace(component.DisplayName) ? "(no make or model)" : component.DisplayName,
            Subtitle = $"{component.KindLabel} · {modality} components",
            Lede = $"{component.KindLabel} in the {modality} component catalogue. Units that have it fitted read its specifications from here.",
            Chips = chips,
            Filled = filled,
            Total = total,
            Sections = ModalityResourcesViewModel.BuildComponentSections(component),
            Notes = component.Notes?.Trim() ?? string.Empty,
            Record = new[]
            {
                Row("Category", $"{modality} · {component.KindLabel}s"),
                Row("Created", Date(component.CreatedDate)),
                Row("Updated", Date(component.ModifiedDate))
            }
        };
    }

    public static ResourceArticleViewModel ForResource(ResourceItem item, string fileStatus)
    {
        var chips = new List<EntryChip> { new(item.SubType, "Info") };
        if (!string.IsNullOrWhiteSpace(item.Year)) chips.Add(new EntryChip(item.Year.Trim(), "Neutral"));
        if (item.FileType != "—") chips.Add(new EntryChip(item.FileType, "Neutral"));
        // RES.04: a replaced document, or one due for review.
        if (item.IsSuperseded) chips.Add(new EntryChip("Replaced", "Warn"));
        else if (item.IsReviewDue(DateTime.Today)) chips.Add(new EntryChip($"Review due {item.ReviewDate!.Value.ToIsoDay()}", "Warn"));
        else if (item.ReviewDate is { } review) chips.Add(new EntryChip($"Review {review.ToIsoDay()}", "Neutral"));
        return new ResourceArticleViewModel(ResourceEntryKind.Resource, item, item.Modality)
        {
            KindLabel = item.SubType,
            Title = string.IsNullOrWhiteSpace(item.Title) ? item.FileName : item.Title.Trim(),
            Subtitle = item.SourceLine,
            Lede = item.Description?.Trim() is { Length: > 0 } description ? description : $"A {item.Modality} document.",
            Chips = chips,
            Sections = new[]
            {
                new DetailSection("Details", new[]
                {
                    Fact("Type", item.SubType), Fact("Publisher", item.Publisher), Fact("Year", item.Year),
                    Row("File", item.HasFile ? item.FileName : "None (web address only)"), Fact("Web address", item.Url),
                    Row("Filed under", item.Modality)
                })
            },
            Notes = item.Description?.Trim() ?? string.Empty,
            Record = new[] { Row("Added", item.AddedDisplay), Row("File status", fileStatus) }
        };
    }

    private static EntryLink LinkOf(LinkedUnitRef unit) => new(unit.SiteName, unit.UnitLabel,
        SiteWorkspaceNavigator.IsAvailable ? new RelayCommand(() => SiteWorkspaceNavigator.Open(unit.SiteId, unit.UnitId)) : null);

    /// <summary>A unit under its site's heading: its label, a Retired pill when retired, and Open in Site Workspace.</summary>
    private static EntryLink UnitLinkOf(LinkedUnitRef unit) => new(unit.UnitLabel, string.Empty,
        SiteWorkspaceNavigator.IsAvailable ? new RelayCommand(() => SiteWorkspaceNavigator.Open(unit.SiteId, unit.UnitId)) : null)
    {
        Pill = unit.IsRetired ? new EntryChip("Retired", Controls.StatusBadgeCell.Neutral) : null
    };

    private static DetailRow Fact(string label, string? value) =>
        string.IsNullOrWhiteSpace(value) ? new DetailRow(label, NotFilled, true) : new DetailRow(label, value.Trim());

    private static DetailRow Row(string label, string value) => new(label, value);

    private static string Date(DateTime? date) =>
        date?.ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.CurrentCulture) ?? "—";
}
