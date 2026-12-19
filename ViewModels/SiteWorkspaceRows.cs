using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

// The rows, cards and panes the Site Workspace page shows (the Site Workspace decision). Plain records built by SiteWorkspaceViewModel from the
// data it read; none of them reads the database or refers back to the page (D52): a row's action is a command given to it.

/// <summary>Which part of the workspace is shown under the record header.</summary>
public enum WorkspaceTabKind
{
    Overview,
    Units,
    Tests,
    FollowUps,
    DoseReports,
    Shielding,
    Reports,
    Documents,
    Contacts,
    ReferenceModel,

    /// <summary>A site's past visits: its completed tests by day (SWS-04).</summary>
    Visits,

    /// <summary>The site's or unit's routine QC: the QC page's floor plan, day grid and check details for this site (QC-02).</summary>
    Qc,

    // A unit's tabs hosted from the Equipment Manager's tab view models (SWS-02, SiteWorkspaceUnitTabs).
    Performance,
    Images,
    ServiceLog,
    Components,
    Tasks,
    Protocols,

    /// <summary>A unit's comparison with the reference values and other units (the Equipment Manager's Reference Comparisons, EQM-04).</summary>
    Comparisons,

    /// <summary>A site's floor maps: a drawing per floor with its units placed on it (glossary: Floor map).</summary>
    FloorMaps
}

/// <summary>A status chip (StatusBadge kind and text), optionally a button that opens a tab or a row.</summary>
public sealed record WorkspaceBadge(string Kind, string Text, IRelayCommand? Go = null)
{
    /// <summary>A tag: its colour, without the status icon.</summary>
    public bool IsTag { get; init; }

    public bool CanGo => Go is not null;

    public static WorkspaceBadge Of(string kind, string text, Action? go = null) =>
        new(kind, text, go is null ? null : new RelayCommand(go));
}

/// <summary>
/// One line of the "Sites and units" tree: a site (with its expander), a unit-type group under it (a modality, with its
/// expander and unit count; not a record, so choosing it opens nothing), one of its units, or a site group (Show site groups
/// first; not a record either: a click or Enter opens its level).
/// </summary>
public sealed partial class WorkspaceNode : ObservableObject
{
    public WorkspaceNode(int siteId, int? unitId, string title, string subtitle, IReadOnlyList<WorkspaceBadge> badges,
        bool isExpanded = false, Action? toggle = null, string? group = null, int count = 0)
    {
        SiteId = siteId;
        UnitId = unitId;
        Title = title;
        Subtitle = subtitle;
        Badges = badges;
        Group = group;
        Count = count;
        _isExpanded = isExpanded;
        if (toggle is not null) ToggleCommand = new RelayCommand(toggle);
    }

    public int SiteId { get; }
    public int? UnitId { get; }

    /// <summary>The group's modality (a group line only).</summary>
    public string? Group { get; }

    /// <summary>How many units a group line holds (all of them, not only those the filter shows).</summary>
    public int Count { get; }

    public string CountText => Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
    public bool IsGroup => Group is not null;

    /// <summary>The site group's key (a site group line only).</summary>
    public string? SiteGroupKey { get; private init; }

    /// <summary>Opens the site group's level.</summary>
    public IRelayCommand? OpenCommand { get; private init; }

    public bool IsSiteGroup => SiteGroupKey is not null;

    /// <summary>A site or a unit: choosing the line shows its record.</summary>
    public bool IsRecord => !IsGroup && !IsSiteGroup;

    /// <summary>What a screen reader says for a site group line.</summary>
    public string OpenName => string.Join(", ", new[] { "Open " + Title, Subtitle }.Concat(Badges.Select(b => b.Text)));

    public static WorkspaceNode SiteGroup(string key, string name, string line, IReadOnlyList<WorkspaceBadge> badges, Action open) =>
        new(0, null, name, line, badges) { SiteGroupKey = key, OpenCommand = new RelayCommand(open) };

    public bool IsSite => UnitId is null && IsRecord;
    public bool IsUnit => UnitId is not null;
    public bool HasBadges => Badges.Count > 0;
    public string Title { get; }
    public string Subtitle { get; }

    /// <summary>The second line is a site group path: it takes a second row before it trims, because its end tells the most.</summary>
    public Avalonia.Media.TextWrapping SubtitleWrapping { get; init; } = Avalonia.Media.TextWrapping.NoWrap;

    public IReadOnlyList<WorkspaceBadge> Badges { get; }
    public IRelayCommand? ToggleCommand { get; }

    /// <summary>A site line shows its expander, except while a filter shows every match open.</summary>
    public bool CanToggle => ToggleCommand is not null;

    [ObservableProperty] private bool _isExpanded;

    public string ToggleTip => (IsExpanded ? "Collapse " : "Expand ") + Title;

    partial void OnIsExpandedChanged(bool value) => OnPropertyChanged(nameof(ToggleTip));

    /// <summary>The key a selection is kept by across reloads.</summary>
    public (int Site, int? Unit) Key => (SiteId, UnitId);
}

/// <summary>A tab of the record: its label and, for a list, its row count.</summary>
public sealed record WorkspaceTab(WorkspaceTabKind Kind, string Label, int? Count = null, bool CountIsWarning = false)
{
    public bool HasCount => Count is not null;
    public string CountText => Count?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty;
    public string MenuLabel => HasCount ? $"{Label} ({CountText})" : Label;
    public bool ShowsWarningCount => CountIsWarning && Count > 0;
    public bool ShowsPlainCount => HasCount && !ShowsWarningCount;
}

/// <summary>A list column header and its width (null: takes the rest of the row).</summary>
public sealed record WorkspaceColumn(string Header, double? Width = null)
{
    public double CellWidth => Width ?? double.NaN;
}

/// <summary>A cell after the first column of a list row: plain text or a status chip.</summary>
public sealed record WorkspaceCell(string Text, string? BadgeKind = null, double? Width = null)
{
    public bool IsBadge => BadgeKind is not null && Spark is null;
    public bool IsText => BadgeKind is null && Spark is null;
    public double CellWidth => Width ?? double.NaN;

    /// <summary>A small line of values (the Units tab's trend, SWS.10); <see cref="Text"/> is its tooltip.</summary>
    public IReadOnlyList<double>? Spark { get; init; }

    public bool IsSpark => Spark is not null;

    /// <summary>The spark line's tone: the chart's first series, or the warning tone when it is falling.</summary>
    public string SparkTone { get; init; } = "ChartSeries1";

    public static WorkspaceCell Badge(string kind, string text) => new(text, kind);

    public static WorkspaceCell Trend(IReadOnlyList<double> values, string tip, bool warn) =>
        new(tip) { Spark = values, SparkTone = warn ? "Warn" : "ChartSeries1" };
}

/// <summary>A row of a tab's list: its title and second line, then cells under the other columns.</summary>
public sealed record WorkspaceRow(string Key, string Title, string Subtitle, IReadOnlyList<WorkspaceCell> Cells,
    IReadOnlyList<WorkspaceAction>? Actions = null)
{
    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Subtitle);

    /// <summary>The row's record changed on this computer and is not on the sync service yet (the Not synced badge).</summary>
    public bool NotSynced { get; init; }

    /// <summary>Buttons at the end of the row (a test's Open and Report), so the common action needs no details pane.</summary>
    public IReadOnlyList<WorkspaceAction> RowActions => Actions ?? Array.Empty<WorkspaceAction>();
    public bool HasRowActions => RowActions.Count > 0;

    /// <summary>A group heading line (a modality on the Units tab): its title and count; not a record, so it opens nothing.</summary>
    public bool IsGroupHeader { get; init; }
    public bool IsRecord => !IsGroupHeader;

    /// <summary>A group heading that folds (the Units tab): its units show while it is open.</summary>
    public bool IsExpanded { get; init; } = true;

    /// <summary>Folds or opens the group (null: a heading that does not fold).</summary>
    public IRelayCommand? ToggleCommand { get; init; }

    public bool CanToggle => ToggleCommand is not null;
    public string ToggleTip => (IsExpanded ? "Collapse " : "Expand ") + Title;

    /// <summary>The line takes clicks: a record, or a heading that folds (its button; the line itself is never selected).</summary>
    public bool TakesPointer => IsRecord || CanToggle;

    public static WorkspaceRow GroupHeader(string title, string countText, bool isExpanded = true, Action? toggle = null) =>
        new("g:" + title, title, countText, Array.Empty<WorkspaceCell>())
        {
            IsGroupHeader = true, IsExpanded = isExpanded, ToggleCommand = toggle is null ? null : new RelayCommand(toggle)
        };
}

/// <summary>A label and value in a details pane or a card ("Serial number", "11042"); an empty value reads "Not set".</summary>
public sealed record WorkspaceFact(string Label, string? Value, bool IsAlert = false)
{
    public string Shown => string.IsNullOrWhiteSpace(Value) ? "Not set" : Value!;
    public bool IsEmpty => string.IsNullOrWhiteSpace(Value);
}

/// <summary>A titled block of lines in a details pane (Failed tests, Values used, Notes).</summary>
public sealed record WorkspaceSection(string Title, IReadOnlyList<string> Lines, IReadOnlyList<WorkspaceEntry>? Entries = null)
{
    /// <summary>Shows <see cref="Entries"/> (a line with indented points under it) in place of the plain lines.</summary>
    public bool HasEntries => Entries is { Count: > 0 };
    public bool HasLines => !HasEntries;
    public IReadOnlyList<WorkspaceEntry> EntryList => Entries ?? Array.Empty<WorkspaceEntry>();
}

/// <summary>One line of a details pane section with indented points under it (a test session, then each failed test or follow-up).</summary>
public sealed record WorkspaceEntry(string Text, IReadOnlyList<string> Points)
{
    public bool HasPoints => Points.Count > 0;
}

/// <summary>A button: what it says and what it does.</summary>
public sealed record WorkspaceAction(string Label, IRelayCommand Command, bool IsPrimary = false)
{
    public static WorkspaceAction Of(string label, Action run, bool primary = false) => new(label, new RelayCommand(run), primary);
}

/// <summary>The pushed details pane for the selected row (the detail-pane rule).</summary>
public sealed record WorkspaceDetail(
    string Title,
    string Hint,
    IReadOnlyList<WorkspaceBadge> Badges,
    IReadOnlyList<WorkspaceFact> Facts,
    IReadOnlyList<WorkspaceSection> Sections,
    IReadOnlyList<WorkspaceAction> Actions,
    string? Callout = null)
{
    public bool HasCallout => !string.IsNullOrWhiteSpace(Callout);
    public bool HasSections => Sections.Count > 0;
}

/// <summary>A line of an Overview card: a title, a second line and a chip; a click opens it on its tab.</summary>
public sealed record OverviewItem(string Title, string Subtitle, WorkspaceBadge? Badge, IRelayCommand Go)
{
    public bool HasBadge => Badge is not null;
}

/// <summary>One event of the Overview's Activity card, built from stored records (a signed test, a follow-up, a dose report).</summary>
public sealed record ActivityEvent(DateTime When, string What, string Where, string Kind, Lucide.Avalonia.LucideIconKind Icon, IRelayCommand Go)
{
    public string WhenText => When.ToIsoDay();
}

/// <summary>A card of the Overview: a list of items, a set of facts or the activity feed.</summary>
public sealed record OverviewCard(
    string Title,
    string Meta,
    IReadOnlyList<OverviewItem> Items,
    IReadOnlyList<WorkspaceFact> Facts,
    IReadOnlyList<ActivityEvent> Events,
    string EmptyText,
    IRelayCommand? ViewAll = null,
    IReadOnlyList<WorkspaceSpecSection>? Sections = null,
    IRelayCommand? Expand = null,
    string? ViewAllText = null,
    IReadOnlyList<ForecastCell>? Months = null)
{
    public bool HasViewAll => ViewAll is not null;

    /// <summary>The due-date forecast strip (SWS.08): a bar per month above the card's items.</summary>
    public IReadOnlyList<ForecastCell> MonthCells => Months ?? Array.Empty<ForecastCell>();
    public bool HasMonths => MonthCells.Count > 0;

    /// <summary>The View All button's text ("View Timeline" on a unit's Activity card).</summary>
    public string ViewAllLabel => ViewAllText ?? "View All";
    public bool HasItems => Items.Count > 0;
    public bool HasFacts => Facts.Count > 0;
    public bool HasEvents => Events.Count > 0;

    /// <summary>Titled groups of facts (Unit details: the unit, then its reference model's values), scrolled inside the card.</summary>
    public IReadOnlyList<WorkspaceSpecSection> SpecSections => Sections ?? Array.Empty<WorkspaceSpecSection>();
    public bool HasSections => SpecSections.Count > 0;

    /// <summary>The card's Expand button: the same content in a large dialog.</summary>
    public bool CanExpand => Expand is not null;
    public bool IsEmpty => Items.Count == 0 && Facts.Count == 0 && Events.Count == 0 && SpecSections.Count == 0 && MonthCells.Count == 0;
}

/// <summary>
/// One month of the site Overview's due forecast (SWS.08): how many units fall due, a bar scaled to the busiest month, and a
/// click that lists that month's units on the card.
/// </summary>
public sealed record ForecastCell(string MonthText, int Units, double Maximum, bool IsCrunch, bool IsSelected, string Tip, IRelayCommand Choose)
{
    public string CountText => Units == 0 ? "–" : Units.ToString(System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>The month's bar: amber for a crunch month, the chart's first series otherwise.</summary>
    public IReadOnlyList<BarPart> Parts => new[] { new BarPart(Units, IsCrunch ? "Warn" : "ChartSeries1") };
}

/// <summary>A pinned note on a unit (SWS.03) as a banner: its text, who pinned it and when, and Unpin for its author or an administrator.</summary>
public sealed record PinnedNoteRow(string Text, string Byline, IRelayCommand? Unpin)
{
    public string BannerText => $"{Text} ({Byline})";
    public string? UnpinText => Unpin is null ? null : "Unpin";
}
