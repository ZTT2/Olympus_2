using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One clinical protocol as the Protocols tab shows it: the protocol and the texts it is shown with.</summary>
public sealed class ClinicalProtocolRow
{
    /// <param name="usedOn">For a site library protocol: how many of the site's units use it, of how many.</param>
    /// <param name="notHere">For a site library protocol: the selected unit doesn't use it.</param>
    public ClinicalProtocolRow(ClinicalProtocol protocol, DateTime today, (int Used, int Of)? usedOn = null, bool notHere = false)
    {
        Protocol = protocol;
        Dose = protocol.DoseCheck();
        IsReviewDue = !protocol.IsLibrary && protocol.IsReviewDue(today);
        NotHere = notHere;
        SourceText = protocol.Scope switch
        {
            ClinicalProtocolScope.SiteLibrary => usedOn is { } u ? $"Site library · used on {u.Used} of {u.Of}" : "Site library",
            ClinicalProtocolScope.UnitCopy => protocol.DiffersFromLibrary ? "Site protocol · own values" : "Follows site library",
            _ => "This unit only"
        };
        (Badge, BadgeClass) = protocol.Scope switch
        {
            ClinicalProtocolScope.SiteLibrary => ("S", "Info"),
            ClinicalProtocolScope.UnitCopy when protocol.DiffersFromLibrary => ("◐", "Warning"),
            ClinicalProtocolScope.UnitCopy => ("S", "Pass"),
            _ => ("U", "Neutral")
        };
    }

    public ClinicalProtocol Protocol { get; }
    public ClinicalDoseCheck Dose { get; }
    public bool IsReviewDue { get; }

    /// <summary>A site library protocol the selected unit doesn't use.</summary>
    public bool NotHere { get; }

    /// <summary>Where the protocol comes from: the site library (followed, or with values of the unit's own), or this unit.</summary>
    public string SourceText { get; }

    /// <summary>The tree's source mark: S (site library), ◐ (site protocol with own values) or U (this unit only).</summary>
    public string Badge { get; }

    public string BadgeClass { get; }

    public string Name => Protocol.Name;

    /// <summary>The tree's title: the name, with the status when it isn't Active.</summary>
    public string TreeTitle => Protocol.IsActive ? Protocol.Name : $"{Protocol.Name} · {Protocol.Status}";

    /// <summary>The tree's short right-hand text: kV and CTDIvol (CT) or the number of sequences (MR); "not here" for a library protocol the unit lacks.</summary>
    public string Meta => NotHere ? "not here"
        : Protocol.Kind == ClinicalProtocolKind.Ct
            ? string.Join(" · ", new[] { Protocol["kvp"] is { } kv ? $"{kv} kV" : null, CtdiText.NullIfBlank() }.OfType<string>())
            : Protocol.Series.Count == 1 ? "1 seq" : $"{Protocol.Series.Count} seq";

    public string PatientText => Protocol.PatientGroup ?? "";
    public string CtdiText => Protocol["ctdivol"] is { } c ? $"{c} mGy" : "";
    public string ReviewedText => Protocol.ReviewedDate is { } r ? r.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "Never";

    /// <summary>The status chip: Review due wins over Active.</summary>
    public string StatusText => IsReviewDue ? "Review due" : Protocol.Status;

    public string StatusClass => IsReviewDue ? "Warning"
        : Protocol.Status switch { ClinicalProtocolStatus.Active => "Pass", ClinicalProtocolStatus.Draft => "Info", _ => "Neutral" };

    public string DoseClass => DoseClassOf(Dose.Status);

    internal static string DoseClassOf(CtdiStatus status) => status switch
    {
        CtdiStatus.ExceedsPassFail => "Fail",
        CtdiStatus.AboveReference => "Warning",
        CtdiStatus.BelowReference => "Pass",
        _ => "Neutral"
    };

    /// <summary>Kept by the patient filter: Adult keeps adult and any-patient protocols, Pediatric pediatric and any; null keeps all.</summary>
    public bool IsFor(string? patientGroup) => patientGroup is null || Protocol.PatientGroup is null or "Any"
        || string.Equals(Protocol.PatientGroup, patientGroup, StringComparison.OrdinalIgnoreCase);

    /// <summary>The search text: name, region, ACR mapping, notes, coil and kernel.</summary>
    public bool Matches(string? query) => string.IsNullOrWhiteSpace(query)
        || new[] { Protocol.Name, Protocol.BodyRegion, Protocol.AcrProtocol, Protocol.Notes, Protocol["coil"], Protocol["kernel"] }
            .Any(t => t?.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);
}

/// <summary>
/// One line of the Protocols tab's explorer tree: a list (Whole site: the site library or a unit), a body region, a protocol,
/// or one of a protocol's series or sequences.
/// </summary>
public sealed partial class ProtocolTreeNode : ObservableObject
{
    public ProtocolTreeNode(string title, string meta, bool isGroup, ClinicalProtocolRow? row = null, string badge = "", string badgeClass = "Neutral")
    {
        Title = title;
        Meta = meta;
        IsGroup = isGroup;
        Row = row;
        Badge = badge;
        BadgeClass = badgeClass;
    }

    public string Title { get; }
    public string Meta { get; }

    /// <summary>A list or region heading (bold, on a band), not a protocol.</summary>
    public bool IsGroup { get; }

    /// <summary>The protocol; null for a heading or a series line.</summary>
    public ClinicalProtocolRow? Row { get; }

    public bool IsProtocol => Row is not null;
    public bool IsSeriesLine => !IsGroup && Row is null;
    public string Badge { get; }
    public bool HasBadge => Badge.Length > 0;
    public string BadgeClass { get; }
    public ObservableCollection<ProtocolTreeNode> Children { get; } = new();

    [ObservableProperty] private bool _isExpanded;

    /// <summary>Every node under this one, depth first.</summary>
    public IEnumerable<ProtocolTreeNode> Descendants() => Children.SelectMany(c => new[] { c }.Concat(c.Descendants()));
}

/// <summary>One ACR accreditation protocol on the Protocols tab's strip (or a chip of the details pane).</summary>
public sealed record AcrMappingChip(string Name, string Text, string Kind);

/// <summary>One entry of the selected protocol's history.</summary>
public sealed record ProtocolHistoryLine(string When, string Who, string What, bool SinceReview);

/// <summary>
/// One unit of the site in the selected protocol's Across site list: what that unit has for it (its copy of the library
/// protocol, or its protocol of the same name) and the values that tell them apart.
/// </summary>
public sealed record ProtocolAcrossSiteLine(Units Unit, string UnitText, string StateText, string StateClass, string Values, bool IsThisUnit, bool CanUse);

/// <summary>
/// The selected unit's Protocols tab (Equipment Manager and Client Report Viewer; the clinical-protocols decision), laid out
/// like a scanner console's protocol explorer: a body figure (<see cref="BodyRegionMap"/>) that filters by region and drops a
/// region's protocols beside it, an explorer tree, and a pane with Details, Edit (inline), History and Across site. Show
/// picks what the figure and tree hold: This unit (only this unit's protocols), Site library (only the site's library, with
/// the protocols this unit doesn't use marked) or Whole site (the library and every CT or MR unit of the site). A patient
/// filter (Adult, Child, All) and a search narrow it further. Other units show nothing. Read only for client accounts.
/// </summary>
public sealed partial class UnitProtocolsViewModel : UnitTabViewModel<UnitProtocolsViewModel.ProtocolsData>
{
    /// <summary>What one read returns: the unit's protocols, the site library, the site's unit protocols and the site's units of the kind.</summary>
    public sealed record ProtocolsData(List<ClinicalProtocol> Unit, List<ClinicalProtocol> Library, List<ClinicalProtocol> SiteProtocols, List<Units> SiteUnits);

    public const int DetailsPane = 0, EditPane = 1, HistoryPane = 2, AcrossSitePane = 3;

    private readonly Func<DateTime> _today;
    private ProtocolsData _data = new(new(), new(), new(), new());

    /// <summary>The protocols of the scope shown, before the region, patient, search and retired filters.</summary>
    private List<ClinicalProtocolRow> _scopeRows = new();

    public UnitProtocolsViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify, Func<DateTime>? today = null)
        : base("the protocols", dialog, readOnly, notify)
    {
        _today = today ?? (() => DateTime.Today);
        PickCommand = new RelayCommand<object?>(o =>
        {
            if (o is ClinicalProtocolRow row) SelectRow(row.Protocol.Id);
        });
    }

    public bool CanEdit => !IsReadOnly;

    /// <summary>The explorer tree's top lines.</summary>
    public ObservableCollection<ProtocolTreeNode> Tree { get; } = new();

    /// <summary>The kind of protocol the selected unit keeps; null for a unit that keeps none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCt), nameof(IsMr), nameof(KeepsProtocols), nameof(IsAvailable), nameof(ShowNoProtocols),
        nameof(CanStartFromModel), nameof(ShowNotForUnit), nameof(KindText), nameof(ScopeTitle), nameof(EmptyText))]
    private ClinicalProtocolKind? _kind;

    public bool IsCt => Kind == ClinicalProtocolKind.Ct;
    public bool IsMr => Kind == ClinicalProtocolKind.Mr;
    public bool KeepsProtocols => Kind is not null;

    /// <summary>The tab is shown only for CT and MR units.</summary>
    public bool IsAvailable => KeepsProtocols;

    public string KindText => Kind is { } k ? ClinicalProtocolFields.KindText(k) : "";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoProtocols), nameof(ShowNotForUnit), nameof(HasProtocols))] private bool _unitSelected;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoProtocols), nameof(HasProtocols), nameof(CountText))] private int _protocolCount;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CountText))] private int _reviewDueCount;
    [ObservableProperty] private string? _searchText;
    [ObservableProperty] private bool _showRetired;
    [ObservableProperty] private IReadOnlyList<AcrMappingChip> _acrChips = Array.Empty<AcrMappingChip>();

    public bool HasProtocols => UnitSelected && KeepsProtocols && ProtocolCount > 0;
    public bool ShowNoProtocols => UnitSelected && KeepsProtocols && ProtocolCount == 0;
    public bool ShowNotForUnit => UnitSelected && !KeepsProtocols;
    public bool CanStartFromModel => IsCt && CanEdit && Unit?.ReferenceModelID is not null;

    public string CountText => ReviewDueCount > 0
        ? $"{ProtocolCount.Plural("protocol")} · {ReviewDueCount} due for review"
        : ProtocolCount.Plural("protocol");

    public string EmptyText => Scope switch
    {
        ProtocolScope.Library => $"The site has no {KindText} library protocols yet",
        ProtocolScope.Site => $"No {KindText} protocols at this site yet",
        _ => "No protocols for this unit yet"
    };

    public string EmptyHint => Scope == ProtocolScope.Library
        ? "Add one here, or move one of a unit's own protocols to the library."
        : "Add a protocol, use one of the site library's, or copy them from another unit.";

    partial void OnSearchTextChanged(string? value) => ShowFiltered();
    partial void OnShowRetiredChanged(bool value) => ShowFiltered();

    // ------------------------------------------------------------------ scope, patient and region

    public enum ProtocolScope { Unit, Library, Site }

    /// <summary>What the figure and the tree hold.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnitScope), nameof(IsLibraryScope), nameof(IsSiteScope), nameof(ScopeTitle), nameof(EmptyText), nameof(EmptyHint),
        nameof(AddText), nameof(AddTip))]
    private ProtocolScope _scope;

    public bool IsUnitScope
    {
        get => Scope == ProtocolScope.Unit;
        set { if (value) Scope = ProtocolScope.Unit; }
    }

    public bool IsLibraryScope
    {
        get => Scope == ProtocolScope.Library;
        set { if (value) Scope = ProtocolScope.Library; }
    }

    public bool IsSiteScope
    {
        get => Scope == ProtocolScope.Site;
        set { if (value) Scope = ProtocolScope.Site; }
    }

    /// <summary>The tree's heading: the unit, the site library or the whole site.</summary>
    public string ScopeTitle => Scope switch
    {
        ProtocolScope.Library => $"Site {KindText} library",
        ProtocolScope.Site => $"Every {KindText} unit of the site",
        _ => Unit is { } u ? Services.ExportService.UnitLabel(u) : ""
    };

    public string AddText => Scope == ProtocolScope.Library ? "Add Site Protocol" : "Add Protocol";

    public string AddTip => Scope == ProtocolScope.Library
        ? "Add a protocol to the site library: every unit of the site can use it"
        : "Add a protocol only this unit has";

    partial void OnScopeChanged(ProtocolScope value)
    {
        // The same protocol stays selected where the new scope has it: a unit's copy becomes its library protocol and back.
        var keep = Selected?.Protocol;
        _selectNext = keep is null ? null
            : value == ProtocolScope.Library ? keep.IsLibrary ? keep.Id : keep.LibraryId
            : value == ProtocolScope.Unit ? keep.IsLibrary ? _data.Unit.FirstOrDefault(p => p.LibraryId == keep.Id)?.Id : keep.UnitId == Unit?.id ? keep.Id : null
            : keep.Id;
        BuildRows();
    }

    /// <summary>The patient filter: Adult, Pediatric, or null for all.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsAdult), nameof(IsChild), nameof(IsAnyPatient))] private string? _patientGroup = "Adult";

    public bool IsAdult
    {
        get => PatientGroup == "Adult";
        set { if (value) PatientGroup = "Adult"; }
    }

    public bool IsChild
    {
        get => PatientGroup == "Pediatric";
        set { if (value) PatientGroup = "Pediatric"; }
    }

    public bool IsAnyPatient
    {
        get => PatientGroup is null;
        set { if (value) PatientGroup = null; }
    }

    partial void OnPatientGroupChanged(string? value) => ShowFiltered();

    /// <summary>The region the figure filters to; null for all.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasRegion), nameof(RegionText))] private string? _region;

    public bool HasRegion => Region is not null;

    public string RegionText => Region is null ? Scope == ProtocolScope.Library ? "Filter the site library" : "Pick a region to filter"
        : $"{Region} · {RegionCounts.GetValueOrDefault(Region)} shown";

    partial void OnRegionChanged(string? value) => ShowFiltered();

    [RelayCommand]
    private void ClearRegion() => Region = null;

    /// <summary>How many protocols each region holds, for the figure (after the patient, search and retired filters).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RegionText))] private IReadOnlyDictionary<string, int> _regionCounts = new Dictionary<string, int>();

    /// <summary>What the figure's drop list offers, by region.</summary>
    [ObservableProperty] private IReadOnlyList<BodyMapItem> _mapItems = Array.Empty<BodyMapItem>();

    /// <summary>Run by the figure with the picked protocol's row.</summary>
    public IRelayCommand<object?> PickCommand { get; }

    // ------------------------------------------------------------------ selection and details

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(CanChange), nameof(SelectedFacts), nameof(SelectedSeries), nameof(SelectedChips),
        nameof(SelectedReviewText), nameof(SelectedDoseSentence), nameof(SelectedHasDose), nameof(SelectedNotes), nameof(SelectedHasNotes),
        nameof(SelectedSourceText), nameof(CanMoveToLibrary), nameof(CanFollowLibrary), nameof(CanMarkReviewed), nameof(CanUseOnAllUnits),
        nameof(CanUseHere), nameof(UseHereText), nameof(SelectedTitle), nameof(SeriesHeading), nameof(ShowNothingSelected))]
    private ClinicalProtocolRow? _selected;

    /// <summary>The tree's selected line.</summary>
    [ObservableProperty] private ProtocolTreeNode? _selectedNode;

    partial void OnSelectedNodeChanged(ProtocolTreeNode? value)
    {
        if (value?.Row is { } row && !ReferenceEquals(row, Selected)) Selected = row;
    }

    public bool HasSelected => Selected is not null;
    public bool ShowNothingSelected => HasProtocols && Selected is null;
    public bool CanChange => HasSelected && CanEdit;
    public bool CanMarkReviewed => CanChange && Selected!.Protocol.UnitId is not null;
    public bool CanMoveToLibrary => CanChange && Selected!.Protocol.Scope == ClinicalProtocolScope.UnitOnly;
    public bool CanFollowLibrary => CanChange && Selected!.Protocol.DiffersFromLibrary;
    public bool CanUseOnAllUnits => CanChange && Selected!.Protocol.IsLibrary && AcrossSite.Count(l => l.CanUse) > 1;

    /// <summary>A site library protocol this unit doesn't use yet.</summary>
    public bool CanUseHere => CanChange && Selected!.Protocol.IsLibrary && _data.Unit.All(p => p.LibraryId != Selected.Protocol.Id);

    public string UseHereText => Unit is { } u ? $"Use on {Services.ExportService.UnitLabel(u)}" : "Use on this unit";

    public string SelectedTitle => Selected?.Name ?? "";
    public string SeriesHeading => Kind is { } k ? ClinicalProtocolFields.SeriesName(k).ToUpperInvariant() : "";

    /// <summary>The details pane's tab: Details, Edit, History or Across site.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowFigure), nameof(IsEditing))] private int _paneIndex;

    /// <summary>The Edit tab is open: the figure steps aside so the sequence table fits without scrolling sideways.</summary>
    public bool IsEditing => PaneIndex == EditPane;

    public bool ShowFigure => !IsEditing;

    /// <summary>The Edit tab's form for the selected protocol; null when it can't be edited here.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasInlineEditor))] private ClinicalProtocolEditorViewModel? _inlineEditor;

    public bool HasInlineEditor => InlineEditor is not null;

    [ObservableProperty] private IReadOnlyList<ProtocolHistoryLine> _history = Array.Empty<ProtocolHistoryLine>();
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasChangesSinceReview))] private string _changesSinceReview = "";
    public bool HasChangesSinceReview => ChangesSinceReview.Length > 0;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanUseOnAllUnits))] private IReadOnlyList<ProtocolAcrossSiteLine> _acrossSite = Array.Empty<ProtocolAcrossSiteLine>();
    [ObservableProperty] private string _acrossSiteHint = "";

    partial void OnSelectedChanged(ClinicalProtocolRow? value)
    {
        ShowHistory(value);
        AcrossSite = value is null ? Array.Empty<ProtocolAcrossSiteLine>() : BuildAcrossSite(value.Protocol);
        AcrossSiteHint = value is null ? ""
            : value.Protocol.Scope == ClinicalProtocolScope.UnitOnly
                ? "The site's other units' protocols of the same name."
                : "Each unit's copy of this site protocol, and the values it sets its own way.";
        InlineEditor = value is not null && CanEdit ? NewInlineEditor(value.Protocol) : null;
        if (value is null) PaneIndex = DetailsPane;
        else if (!ReferenceEquals(SelectedNode?.Row, value))
            SelectedNode = Tree.SelectMany(n => new[] { n }.Concat(n.Descendants())).FirstOrDefault(n => ReferenceEquals(n.Row, value));
    }

    /// <summary>The selected protocol's chips: status, region, patient group, ACR mapping, dose check.</summary>
    public IReadOnlyList<AcrMappingChip> SelectedChips => Selected is not { } s ? Array.Empty<AcrMappingChip>()
        : new[]
        {
            new AcrMappingChip("", s.StatusText, s.StatusClass),
            new AcrMappingChip("", s.SourceText, s.BadgeClass),
            new AcrMappingChip("", s.Protocol.BodyRegion, "Neutral"),
            s.Protocol.PatientGroup is { } p ? new AcrMappingChip("", p, "Neutral") : null,
            s.Protocol.AcrName is { } acr ? new AcrMappingChip("", acr, "Info") : null,
            s.Dose.IsChecked ? new AcrMappingChip("", s.Dose.ChipText, s.DoseClass) : null
        }.OfType<AcrMappingChip>().ToList();

    public string SelectedSourceText => Selected is not { } s ? ""
        : s.Protocol.Scope switch
        {
            ClinicalProtocolScope.SiteLibrary => $"A site library protocol, {s.SourceText.Replace("Site library · ", "")} {KindText} units.",
            ClinicalProtocolScope.UnitCopy when s.Protocol.DiffersFromLibrary =>
                "A copy of a site protocol. This unit sets " + string.Join(", ", OwnLabels(s.Protocol)) + " its own way.",
            ClinicalProtocolScope.UnitCopy => "A copy of a site protocol: it follows the site library.",
            _ => "A protocol only this unit has."
        };

    private static IEnumerable<string> OwnLabels(ClinicalProtocol p) =>
        ClinicalProtocolFields.For(p.Kind).Where(f => p.OwnKeys.Contains(f.Key)).Select(f => f.Label.ToLowerInvariant())
            .Concat(p.OwnSeries ? new[] { ClinicalProtocolFields.SeriesName(p.Kind).ToLowerInvariant() } : Array.Empty<string>());

    /// <summary>The fields a protocol is shown with: a unit's own make's (CT console words); every field for a library protocol.</summary>
    private IReadOnlyList<ReferenceField> FieldsFor(ClinicalProtocol p) =>
        ClinicalProtocolFields.For(p.Kind, p.IsLibrary ? null : _data.SiteUnits.FirstOrDefault(u => u.id == p.UnitId)?.Make ?? Unit?.Make);

    /// <summary>The selected protocol's technique: only the values recorded; a unit's own values are marked.</summary>
    public IReadOnlyList<DetailRow> SelectedFacts => Selected is not { } s ? Array.Empty<DetailRow>()
        : FieldsFor(s.Protocol)
            .Where(f => !string.IsNullOrWhiteSpace(s.Protocol[f.Key]))
            .Select(f => new DetailRow(f.DisplayLabel, s.Protocol[f.Key]! + (s.Protocol.OwnKeys.Contains(f.Key) ? "  (this unit)" : "")))
            .ToList();

    /// <summary>The selected protocol's series or sequences, one line each.</summary>
    public IReadOnlyList<string> SelectedSeries => Selected is not { } s ? Array.Empty<string>()
        : s.Protocol.Series.Select(row => ClinicalProtocolFields.SeriesLine(s.Protocol.Kind, row)).ToList();

    public string SelectedReviewText => Selected is not { } s ? ""
        : s.Protocol.IsLibrary ? "Each unit's copy is reviewed at that unit."
        : s.Protocol.ReviewedDate is { } r
            ? $"Last reviewed {r:yyyy-MM-dd}{(s.Protocol.ReviewedBy is { } by ? " by " + by : "")}{(s.IsReviewDue ? ": a review is due." : ".")}"
            : s.Protocol.IsActive ? "Never reviewed: a review is due." : "Never reviewed.";

    public bool SelectedHasDose => Selected?.Protocol.Kind == ClinicalProtocolKind.Ct;
    public string SelectedDoseSentence => Selected?.Dose.Sentence ?? "";
    public string? SelectedNotes => Selected?.Protocol.Notes;
    public bool SelectedHasNotes => !string.IsNullOrWhiteSpace(SelectedNotes);

    [RelayCommand]
    private void CloseDetail()
    {
        Selected = null;
        SelectedNode = null;
    }

    /// <summary>Selects the protocol with <paramref name="id"/> where the tree shows it (its region opened).</summary>
    private void SelectRow(int id)
    {
        var node = Tree.SelectMany(n => new[] { n }.Concat(n.Descendants())).FirstOrDefault(n => n.Row?.Protocol.Id == id);
        if (node?.Row is null) return;
        foreach (var parent in Tree.SelectMany(n => new[] { n }.Concat(n.Descendants())).Where(n => n.Children.Contains(node)))
            parent.IsExpanded = true;
        foreach (var top in Tree.Where(t => t.Descendants().Contains(node))) top.IsExpanded = true;
        Selected = node.Row;
        SelectedNode = node;
    }

    private void ShowHistory(ClinicalProtocolRow? row)
    {
        if (row is null)
        {
            History = Array.Empty<ProtocolHistoryLine>();
            ChangesSinceReview = "";
            return;
        }

        List<AuditEntry> entries;
        try
        {
            entries = ClinicalProtocols.History(row.Protocol.Id);
            // A copy changes when its site protocol does: those changes are listed too, marked "Site".
            if (row.Protocol.LibraryId is { } libraryId)
                entries.AddRange(ClinicalProtocols.History(libraryId).Where(e => e.Action != AuditTrail.Created)
                    .Select(e => e with { Field = e.Field is null ? null : "Site " + e.Field }));
        }
        catch (Exception e)
        {
            Services.LogService.Warn("Could not read a protocol's history.", e);
            entries = new List<AuditEntry>();
        }

        // A change since the last review: any entry after the newest review entry.
        var reviewed = row.Protocol.ReviewedDate;
        var lastReview = entries.Where(e => e.Field == "ReviewedDate").Select(e => (long?)e.Id).Max();
        bool Since(AuditEntry e) => lastReview is { } r && e.Id > r && e.Field is not ("ReviewedDate" or "ReviewedBy");
        History = entries.OrderByDescending(e => e.Id)
            .Select(e => new ProtocolHistoryLine(e.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), e.UserName,
                HistoryText(e), Since(e)))
            .ToList();
        var changed = entries.Count(Since);
        ChangesSinceReview = row.Protocol.IsLibrary || reviewed is null ? ""
            : changed == 0 ? "No changes since the last review." : $"{changed.Plural("change")} since the last review.";
    }

    internal static string HistoryText(AuditEntry e)
    {
        if (e.Field is null) return e.Action == AuditTrail.Created ? $"Added: {e.NewValue}" : e.Action == AuditTrail.Deleted ? $"Deleted: {e.OldValue}" : e.Action;
        var field = e.Field.Replace("Values.", "", StringComparison.Ordinal);
        return field.EndsWith("Series", StringComparison.Ordinal) || field.EndsWith("Sequences", StringComparison.Ordinal)
            ? $"{field} changed"
            : $"{field}: {e.OldValue ?? "(blank)"} → {e.NewValue ?? "(blank)"}";
    }

    /// <summary>What each of the site's units of the kind has for <paramref name="p"/>.</summary>
    private IReadOnlyList<ProtocolAcrossSiteLine> BuildAcrossSite(ClinicalProtocol p)
    {
        var libraryId = p.IsLibrary ? p.Id : p.LibraryId;
        var library = libraryId is { } id ? _data.Library.FirstOrDefault(l => l.Id == id) : null;
        var lines = new List<ProtocolAcrossSiteLine>();
        foreach (var unit in _data.SiteUnits)
        {
            var isThis = unit.id == Unit?.id;
            var label = Services.ExportService.UnitLabel(unit) + (string.IsNullOrWhiteSpace(unit.Room) ? "" : $" ({unit.Room})");
            if (libraryId is not null)
            {
                var copy = _data.SiteProtocols.FirstOrDefault(c => c.UnitId == unit.id && c.LibraryId == libraryId);
                if (copy is null)
                    lines.Add(new ProtocolAcrossSiteLine(unit, label, "Not used", "Neutral", "", isThis, CanEdit));
                else
                    lines.Add(new ProtocolAcrossSiteLine(unit, label, copy.DiffersFromLibrary ? "Own values" : "Follows site",
                        copy.DiffersFromLibrary ? "Warning" : "Pass", OwnValuesText(copy, library), isThis, false));
            }
            else
            {
                var same = _data.SiteProtocols.FirstOrDefault(o => o.UnitId == unit.id && string.Equals(o.Name, p.Name, StringComparison.OrdinalIgnoreCase));
                lines.Add(same is null
                    ? new ProtocolAcrossSiteLine(unit, label, "None by this name", "Neutral", "", isThis, false)
                    : new ProtocolAcrossSiteLine(unit, label, same.Status, "Info", KeyValuesText(same), isThis, false));
            }
        }

        return lines.OrderBy(l => l.IsThisUnit ? 0 : 1).ThenBy(l => l.UnitText, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static string OwnValuesText(ClinicalProtocol copy, ClinicalProtocol? library)
    {
        var parts = ClinicalProtocolFields.For(copy.Kind).Where(f => copy.OwnKeys.Contains(f.Key))
            .Select(f => $"{f.Label} {copy[f.Key].NullIfBlank() ?? "(blank)"} (site {library?[f.Key].NullIfBlank() ?? "blank"})").ToList();
        if (copy.OwnSeries) parts.Add($"own {ClinicalProtocolFields.SeriesName(copy.Kind).ToLowerInvariant()}");
        return string.Join(" · ", parts);
    }

    private static string KeyValuesText(ClinicalProtocol p) => p.Kind == ClinicalProtocolKind.Ct
        ? string.Join(" · ", new[] { p["kvp"] is { } kv ? $"{kv} kV" : null, p["ctdivol"] is { } c ? $"{c} mGy" : null }.OfType<string>())
        : string.Join(" · ", new[] { p["coil"], $"{p.Series.Count.Plural("sequence")}" }.OfType<string>());

    // ------------------------------------------------------------------ loading

    protected override void ShowUnitSelected(bool selected) => UnitSelected = selected;

    protected override void OnUnitSet(Units? unit)
    {
        Kind = ClinicalProtocolFields.KindFor(unit?.Modality);
        OnPropertyChanged(nameof(CanStartFromModel));
        OnPropertyChanged(nameof(ScopeTitle));
        OnPropertyChanged(nameof(UseHereText));
    }

    protected override void ClearRows()
    {
        _data = new ProtocolsData(new(), new(), new(), new());
        _scopeRows = new List<ClinicalProtocolRow>();
        Tree.Clear();
        ProtocolCount = ReviewDueCount = 0;
        AcrChips = Array.Empty<AcrMappingChip>();
        RegionCounts = new Dictionary<string, int>();
        MapItems = Array.Empty<BodyMapItem>();
        Region = null;
        Selected = null;
    }

    protected override Func<ProtocolsData>? ReadFor(int unitId)
    {
        if (Kind is not { } kind) return null;
        var siteId = Unit?.SiteID ?? 0;
        return () => new ProtocolsData(
            ClinicalProtocols.GetForUnit(unitId).Where(p => p.Kind == kind).ToList(),
            ClinicalProtocols.GetLibrary(siteId, kind),
            ClinicalProtocols.GetUnitProtocolsOfSite(siteId, kind),
            EquipmentManager.GetUnits().Where(u => u.SiteID == siteId && ClinicalProtocolFields.KindFor(u.Modality) == kind)
                .OrderBy(u => Services.ExportService.UnitLabel(u), StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    protected override void ShowRows(ProtocolsData data)
    {
        _data = data;
        BuildRows();
    }

    /// <summary>The library protocol's row: how many of the site's units use it, and whether this unit does.</summary>
    private ClinicalProtocolRow LibraryRow(ClinicalProtocol l, DateTime today) =>
        new(l, today, (_data.SiteProtocols.Count(c => c.LibraryId == l.Id), _data.SiteUnits.Count), _data.Unit.All(p => p.LibraryId != l.Id));

    /// <summary>Makes the rows of the scope shown and keeps the selection when the protocol is still there.</summary>
    private void BuildRows()
    {
        var today = _today();
        var keep = _selectNext ?? Selected?.Protocol.Id;
        _selectNext = null;
        var unitRows = _data.Unit.Select(p => new ClinicalProtocolRow(p, today)).ToList();
        _scopeRows = Scope switch
        {
            ProtocolScope.Library => _data.Library.Select(l => LibraryRow(l, today)).ToList(),
            ProtocolScope.Site => _data.Library.Select(l => LibraryRow(l, today))
                .Concat(_data.SiteProtocols.Where(p => p.UnitId != Unit?.id).Select(p => new ClinicalProtocolRow(p, today)))
                .Concat(unitRows).ToList(),
            _ => unitRows
        };
        ProtocolCount = _scopeRows.Count;
        ReviewDueCount = unitRows.Count(r => r.IsReviewDue);
        AcrChips = BuildAcrChips(unitRows, Kind);
        ShowFiltered();
        if (keep is { } id && _scopeRows.Any(r => r.Protocol.Id == id)) SelectRow(id);
        else Selected = null;
    }

    private IEnumerable<ClinicalProtocolRow> Visible() =>
        _scopeRows.Where(r => (ShowRetired || !r.Protocol.IsRetired) && r.IsFor(PatientGroup) && r.Matches(SearchText));

    /// <summary>Rebuilds the figure's counts and list and the tree from the filters; the selection stays when still shown.</summary>
    private void ShowFiltered()
    {
        var visible = Visible().ToList();
        RegionCounts = visible.GroupBy(r => r.Protocol.BodyRegion, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => BodyRegionMap.Canonical(g.Key) ?? g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        MapItems = visible.Where(r => Scope != ProtocolScope.Site || r.Protocol.UnitId is null || r.Protocol.UnitId == Unit?.id)
            .Select(r => new BodyMapItem(BodyRegionMap.Canonical(r.Protocol.BodyRegion) ?? r.Protocol.BodyRegion, r.Name,
                r.Protocol.IsCopy ? r.Protocol.DiffersFromLibrary ? "own values" : r.PatientText : r.NotHere ? "not here" : r.PatientText,
                r.StatusClass, r))
            .ToList();
        var shown = visible.Where(r => Region is null || string.Equals(r.Protocol.BodyRegion, Region, StringComparison.OrdinalIgnoreCase)).ToList();

        var expanded = Tree.SelectMany(n => new[] { n }.Concat(n.Descendants())).Where(n => n.IsExpanded && n.IsGroup).Select(n => n.Title).ToHashSet();
        Tree.Clear();
        if (Scope == ProtocolScope.Site)
        {
            var library = new ProtocolTreeNode($"Site library", shown.Count(r => r.Protocol.IsLibrary).ToString(CultureInfo.CurrentCulture), true, badge: "S", badgeClass: "Info");
            AddRegions(library.Children, shown.Where(r => r.Protocol.IsLibrary), expanded);
            library.IsExpanded = true;
            Tree.Add(library);
            foreach (var unit in _data.SiteUnits)
            {
                var mine = shown.Where(r => r.Protocol.UnitId == unit.id).ToList();
                var isThis = unit.id == Unit?.id;
                var node = new ProtocolTreeNode(Services.ExportService.UnitLabel(unit) + (isThis ? " (this unit)" : ""),
                    mine.Count.ToString(CultureInfo.CurrentCulture), true, badge: "U", badgeClass: "Neutral");
                AddRegions(node.Children, mine, expanded);
                node.IsExpanded = isThis || expanded.Contains(node.Title);
                Tree.Add(node);
            }
        }
        else AddRegions(Tree, shown, expanded, open: true);

        if (Selected is { } s && shown.Contains(s))
            SelectedNode = Tree.SelectMany(n => new[] { n }.Concat(n.Descendants())).FirstOrDefault(n => ReferenceEquals(n.Row, s));
    }

    /// <summary>Adds a heading per body region (in the regions' order) with its protocols and their series lines.</summary>
    private void AddRegions(IList<ProtocolTreeNode> into, IEnumerable<ClinicalProtocolRow> rows, ISet<string> expanded, bool open = false)
    {
        foreach (var group in rows.GroupBy(r => r.Protocol.BodyRegion, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => RegionRank(g.Key)).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            var region = new ProtocolTreeNode(group.Key, group.Count().ToString(CultureInfo.CurrentCulture), true)
            {
                IsExpanded = open || Region is not null || expanded.Contains(group.Key)
            };
            foreach (var row in group.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var node = new ProtocolTreeNode(row.TreeTitle, row.Meta, false, row, row.Badge, row.BadgeClass);
                foreach (var line in row.Protocol.Series) node.Children.Add(new ProtocolTreeNode(ClinicalProtocolFields.SeriesLine(row.Protocol.Kind, line), "", false));
                region.Children.Add(node);
            }

            into.Add(region);
        }
    }

    private static int RegionRank(string region)
    {
        var i = ClinicalProtocolFields.BodyRegions.ToList().FindIndex(r => string.Equals(r, region, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? int.MaxValue : i;
    }

    /// <summary>The ACR strip: each ACR protocol with the unit's protocol mapped to it, or "Not mapped".</summary>
    internal static IReadOnlyList<AcrMappingChip> BuildAcrChips(IReadOnlyList<ClinicalProtocolRow> rows, ClinicalProtocolKind? kind)
    {
        if (kind is null) return Array.Empty<AcrMappingChip>();
        var names = kind == ClinicalProtocolKind.Ct ? CtProtocols.All.Select(p => (p.Key, "ACR " + p.Name)) : ClinicalProtocolFields.AcrMrProtocols.Select(n => (n, n));
        var chips = new List<AcrMappingChip>();
        foreach (var (key, name) in names)
        {
            var mapped = rows.Where(r => r.Protocol.AcrProtocol == key && !r.Protocol.IsRetired).ToList();
            if (mapped.Count == 0)
            {
                // CT accreditation needs all four; MR only lists the ones the unit has mapped, plus the phantom.
                if (kind == ClinicalProtocolKind.Ct || key == "ACR Phantom") chips.Add(new AcrMappingChip(name, $"{name}: not mapped", "Warning"));
                continue;
            }

            var worst = mapped.OrderByDescending(r => r.Dose.Status).First();
            var text = kind == ClinicalProtocolKind.Ct && worst.Dose.IsChecked ? $"{name}: {worst.Name} · {worst.Dose.ChipText}" : $"{name}: {worst.Name}";
            chips.Add(new AcrMappingChip(name, text, kind == ClinicalProtocolKind.Ct ? worst.DoseClass == "Neutral" ? "Info" : worst.DoseClass : "Pass"));
        }

        return chips;
    }

    // ------------------------------------------------------------------ editing

    private ClinicalProtocolEditorViewModel NewInlineEditor(ClinicalProtocol p)
    {
        ClinicalProtocolEditorViewModel? editor = null;
        var unit = p.IsLibrary ? null : _data.SiteUnits.FirstOrDefault(u => u.id == p.UnitId) ?? Unit;
        editor = new ClinicalProtocolEditorViewModel(ok =>
        {
            if (ok)
            {
                NotifyUser("Protocols", $"{editor!.Name} saved", true);
                PaneIndex = DetailsPane;
                Reload();
            }
            else
            {
                InlineEditor = Selected is { } s ? NewInlineEditor(s.Protocol) : null;   // Cancel: back to what is saved
                PaneIndex = DetailsPane;
            }
        }, unit, p.SiteId, p.Kind, p, null, inline: true);
        return editor;
    }

    private void Reload()
    {
        if (Unit is { } unit) Load(unit);
    }

    [RelayCommand]
    private void AddProtocol()
    {
        if (IsReadOnly || Kind is not { } kind || Unit is not { id: not null } unit) return;
        ShowEditor(Scope == ProtocolScope.Library ? null : unit, unit.SiteID ?? 0, kind, null,
            Region is { } r ? new ClinicalProtocolDraft(kind, null, r, null, null, null, new Dictionary<string, string?>(), Array.Empty<IReadOnlyDictionary<string, string?>>(), null) : null,
            "Protocol added");
    }

    [RelayCommand]
    private void EditProtocol()
    {
        if (IsReadOnly || Selected is null) return;
        PaneIndex = EditPane;
    }

    [RelayCommand]
    private void DuplicateProtocol()
    {
        if (IsReadOnly || Selected is not { } row || Unit is not { id: not null } unit) return;
        var copy = ClinicalProtocolDraft.From(row.Protocol) with { Name = row.Protocol.Name + " (copy)", Status = ClinicalProtocolStatus.Draft };
        ShowEditor(row.Protocol.IsLibrary ? null : unit, row.Protocol.SiteId, row.Protocol.Kind, null, copy, "Protocol added");
    }

    private void ShowEditor(Units? unit, int siteId, ClinicalProtocolKind kind, ClinicalProtocol? existing, ClinicalProtocolDraft? start, string done)
    {
        ClinicalProtocolEditorViewModel? editor = null;
        editor = new ClinicalProtocolEditorViewModel(ok =>
        {
            if (ok) Dialog.Close(editor!, new CloseDialogOptions { Success = true });
            else Dialog.Close(editor!);
        }, unit, siteId, kind, existing, start);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Protocols", done);
                SelectAfterReload(editor.SavedId);
                Reload();
            })
            .Show();
    }

    /// <summary>The protocol to select once the reload shows it.</summary>
    private int? _selectNext;

    private void SelectAfterReload(int id) => _selectNext = id > 0 ? id : null;

    [RelayCommand]
    private void MarkReviewed()
    {
        if (!CanMarkReviewed || Selected is not { } row) return;
        if (Try("Protocols", () => ClinicalProtocols.MarkReviewed(row.Protocol.Id, _today()), $"{row.Name} marked reviewed", "Could not mark the protocol reviewed."))
            Reload();
    }

    [RelayCommand]
    private void MoveToLibrary()
    {
        if (!CanMoveToLibrary || Selected is not { } row) return;
        if (Try("Protocols", () => ClinicalProtocols.MoveToLibrary(row.Protocol.Id),
                $"{row.Name} moved to the site library: the site's other {KindText} units can now use it", "Could not move the protocol to the site library."))
            Reload();
    }

    [RelayCommand]
    private void FollowLibrary()
    {
        if (!CanFollowLibrary || Selected is not { } row) return;
        Dialog.CreateDialog($"Follow the site library for {row.Name}?",
                "This unit's own values for it are dropped, and it takes the site library's values from now on. The History tab keeps what they were.")
            .WithPrimaryButton("Follow Site Library", () =>
            {
                Dialog.Close(true);
                if (Try("Protocols", () => ClinicalProtocols.FollowLibrary(row.Protocol.Id), $"{row.Name} follows the site library", "Could not change the protocol."))
                    Reload();
            })
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Gives this unit a copy of the selected site library protocol (it then shows under This unit).</summary>
    [RelayCommand]
    private void UseHere()
    {
        if (!CanUseHere || Selected is not { } row || Unit is not { id: { } unitId }) return;
        var made = 0;
        if (Try("Protocols", () => made = ClinicalProtocols.UseOnUnits(row.Protocol.Id, new[] { unitId }), null, "Could not use the protocol on this unit."))
        {
            NotifyUser("Protocols", made > 0 ? $"{row.Name} added to {UseHereText.Replace("Use on ", "")}" : $"{row.Name} is already on this unit");
            Reload();
        }
    }

    [RelayCommand]
    private void UseOnUnit(ProtocolAcrossSiteLine? line)
    {
        if (IsReadOnly || line is not { CanUse: true } || Selected is not { } row) return;
        var libraryId = row.Protocol.IsLibrary ? row.Protocol.Id : row.Protocol.LibraryId;
        if (libraryId is not { } id || line.Unit.id is not { } unitId) return;
        if (Try("Protocols", () => ClinicalProtocols.UseOnUnits(id, new[] { unitId }), $"{row.Name} added to the {line.UnitText}", "Could not use the protocol on that unit."))
            Reload();
    }

    [RelayCommand]
    private void UseOnAllUnits()
    {
        if (!CanUseOnAllUnits || Selected is not { } row) return;
        var ids = AcrossSite.Where(l => l.CanUse && l.Unit.id is not null).Select(l => l.Unit.id!.Value).ToList();
        var made = 0;
        if (Try("Protocols", () => made = ClinicalProtocols.UseOnUnits(row.Protocol.Id, ids), null, "Could not use the protocol on the site's units."))
        {
            NotifyUser("Protocols", $"{row.Name} added to {made.Plural("unit")}");
            Reload();
        }
    }

    [RelayCommand]
    private void DeleteProtocol()
    {
        if (IsReadOnly || Selected is not { } row) return;
        var copies = row.Protocol.IsLibrary ? _data.SiteProtocols.Count(c => c.LibraryId == row.Protocol.Id) : 0;
        var text = row.Protocol.IsLibrary
            ? copies > 0
                ? $"It will be removed from the site library, and {copies.Plural("unit")} using it will lose {(copies == 1 ? "its copy" : "their copies")}. To keep it on record but out of use, set it to Retired instead."
                : "It will be removed from the site library. To keep it on record but out of use, set it to Retired instead."
            : "It will be permanently removed from this unit. To keep it on record but out of use, set its status to Retired instead.";
        Dialog.CreateDialog($"Delete the protocol {row.Name}?", text)
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    if (Try("Protocols", () => ClinicalProtocols.Delete(row.Protocol.Id), "Protocol deleted", "Could not delete the protocol."))
                    {
                        Selected = null;
                        Reload();
                    }
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    private void CopyFromUnit()
    {
        if (IsReadOnly || Kind is not { } kind || Unit is not { id: not null } unit) return;
        var picker = new CopyProtocolsViewModel(Dialog, unit, kind);
        Dialog.CreateDialog(picker)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                Scope = ProtocolScope.Unit;
                Reload();
                NotifyUser("Protocols", picker.ResultText);
            })
            .Show();
    }

    [RelayCommand]
    private void StartFromModel()
    {
        if (!CanStartFromModel || Unit is not { id: not null } unit) return;
        var model = ReferenceDataManager.GetReferenceModel(unit.ReferenceModelID);
        if (model is null)
        {
            NotifyUser("Protocols", "This unit's reference model could not be found.", false);
            return;
        }

        var drafts = ClinicalProtocols.AcrDraftsFrom(model, _data.Unit.Select(p => p.Name));
        if (drafts.Count == 0)
        {
            NotifyUser("Protocols", "The reference model records no ACR protocol this unit doesn't already have.", false);
            return;
        }

        if (Try("Protocols", () => ClinicalProtocols.AddAllToUnit(unit.id!.Value, drafts),
                $"{drafts.Count.Plural("draft protocol")} added from the reference model", "Could not add the protocols."))
        {
            Scope = ProtocolScope.Unit;
            Reload();
        }
    }
}
