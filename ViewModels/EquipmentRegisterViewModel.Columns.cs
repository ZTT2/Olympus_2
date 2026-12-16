using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Input;
using Avalonia.Layout;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One column of the unit register in View Options › Columns (EQM.01): shown or hidden, kept with the saved view.</summary>
public sealed partial class RegisterColumnOption(string key, string header, bool isVisible, Action changed) : ObservableObject
{
    public string Key { get; } = key;

    public string Header { get; } = header;

    [ObservableProperty] private bool _isVisible = isVisible;

    partial void OnIsVisibleChanged(bool value) => changed();
}

/// <summary>One Group by choice of the unit register (EQM.09): picking it shows the Grouped view grouped by it.</summary>
public sealed class RegisterGroupChoice(string name, EquipmentRegisterViewModel register) : ObservableObject
{
    public string Name { get; } = name;

    public bool IsSelected
    {
        get => register.GroupBy == Name;
        set
        {
            if (value) register.GroupBy = Name;
        }
    }

    internal void Refresh() => OnPropertyChanged(nameof(IsSelected));
}

/// <summary>
/// The unit register's columns and view options: the column chooser (EQM.01), the heat shading on Next due and the Due in column
/// (EQM.02), Group by (EQM.09) and editing Room, Primary physicist and Test interval in the list (EQM.14). All are kept with the
/// remembered filters and saved views.
/// </summary>
public sealed partial class EquipmentRegisterViewModel
{
    public const string GroupBySite = "Site", GroupByModality = "Modality", GroupByMake = "Make", GroupByPhysicist = "Primary physicist";

    public static IReadOnlyList<string> GroupOptions { get; } = [GroupBySite, GroupByModality, GroupByMake, GroupByPhysicist];

    // Saved view keys of the view options.
    internal const string ColumnsKey = "Columns", GroupByKey = "GroupBy", HeatKey = "HeatShading", InlineKey = "EditInList",
        HealthKey = "HealthStrip", ForecastKey = "Forecast";

    private sealed record ColumnDef(string Key, string Header, bool DefaultOn);

    /// <summary>Every column after Unit, in display order; the default set is the register as it was before EQM.01.</summary>
    private static readonly ColumnDef[] ColumnCatalogue =
    [
        new("Site", "Site", true), new("Modality", "Modality", true), new("Serial", "Serial", true), new("Room", "Room", true),
        new("Tags", "Tags", false), new("HealthSystem", "Site group", false), new("Department", "Department", false), new("Installed", "Installed", false), new("Age", "Age", false),
        new("Software", "Software version", false), new("ReferenceModel", "Reference model", false),
        new("Interval", "Test interval", false), new("LastTested", "Last tested", true), new("NextDue", "Next due", true),
        new("DueIn", "Due in", false), new("Status", "Status", true), new("FollowUps", "Follow-ups", true),
        new("Physicist", "Primary physicist", true), new("ServiceContact", "Service contact", false),
        new("Warranty", "Warranty ends", false), new("Contract", "Contract ends", false)
    ];

    /// <summary>View Options › Columns: every column after Unit with its check box.</summary>
    public ObservableCollection<RegisterColumnOption> Columns { get; }

    /// <summary>View Options › Group by.</summary>
    public ObservableCollection<RegisterGroupChoice> GroupChoices { get; }

    /// <summary>The keys of the columns shown now, in display order.</summary>
    public IReadOnlyList<string> VisibleColumns => Columns.Where(c => c.IsVisible).Select(c => c.Key).ToList();

    /// <summary>What the Grouped view groups by (EQM.09): Site, Modality, Make or Primary physicist.</summary>
    [ObservableProperty] private string _groupBy = GroupBySite;

    partial void OnGroupByChanged(string value)
    {
        foreach (var choice in GroupChoices) choice.Refresh();
        if (_applyingOptions) return;
        if (Filters.ViewMode != GroupedMode) Filters.ViewMode = GroupedMode;   // re-filters through the view switch
        else _ = ApplyFilters();
    }

    /// <summary>Next due is shaded deeper the later a unit is (EQM.02).</summary>
    [ObservableProperty] private bool _heatShading = true;

    partial void OnHeatShadingChanged(bool value) => RebuildColumns();

    /// <summary>Room, Primary physicist and Test interval are edited in the list itself (EQM.14); off by default.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(EditsInList))]
    private bool _editInList;

    partial void OnEditInListChanged(bool value) => RebuildColumns();

    /// <summary>The list's editable cells are on: the option is ticked and the account may edit.</summary>
    public bool EditsInList => EditInList && CanEdit;

    /// <summary>Puts the columns back to the default set.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ResetColumns()
    {
        _rebuildingColumns = true;
        foreach (var (option, def) in Columns.Zip(ColumnCatalogue)) option.IsVisible = def.DefaultOn;
        _rebuildingColumns = false;
        RebuildColumns();
    }

    private bool _rebuildingColumns, _applyingOptions;

    /// <summary>Takes the grid's columns after Unit away and adds the visible ones again (a column was shown or hidden, an option changed).</summary>
    private void RebuildColumns()
    {
        if (_rebuildingColumns || Source is null) return;
        while (Source.Columns.Count > 1) Source.Columns.RemoveAt(Source.Columns.Count - 1);
        foreach (var key in VisibleColumns) AddColumn(key);
        OnPropertyChanged(nameof(VisibleColumns));
    }

    private void AddColumn(string key)
    {
        switch (key)
        {
            case "Site": Source.WithItemWrappedText<EquipmentRegisterRow>("Site", r => r.SiteName, TrimmedGridColumns.Share(3), minWidth: 130); break;
            case "Modality": Source.WithItemWrappedText<EquipmentRegisterRow>("Modality", r => r.Modality, TrimmedGridColumns.Share(2), minWidth: 135); break;
            case "Serial": Source.WithItemText<EquipmentRegisterRow, string>("Serial", r => r.Serial); break;
            case "Room":
                if (EditsInList) Source.WithItemTemplate<EquipmentRegisterRow>("Room", RoomEditor, r => r.Room);
                else Source.WithItemText<EquipmentRegisterRow, string>("Room", r => r.Room);
                break;
            case "Tags": Source.WithItemWrappedText<EquipmentRegisterRow>("Tags", r => r.TagsText, TrimmedGridColumns.Share(2), minWidth: 110); break;
            case "HealthSystem": Source.WithItemWrappedText<EquipmentRegisterRow>("Site group", r => r.HealthSystem, TrimmedGridColumns.Share(2), minWidth: 130); break;
            case "Department": Source.WithItemText<EquipmentRegisterRow, string>("Department", r => r.Department); break;
            case "Installed": Source.WithItemTemplate<EquipmentRegisterRow>("Installed", r => TextCell(r.InstalledText), r => EquipmentRegisterRow.DateKey(r.Unit.InstallDate)); break;
            case "Age": Source.WithItemTemplate<EquipmentRegisterRow>("Age", r => TextCell(r.AgeText), r => r.AgeSortKey); break;
            case "Software": Source.WithItemText<EquipmentRegisterRow, string>("Software version", r => r.SoftwareVersion); break;
            case "ReferenceModel": Source.WithItemText<EquipmentRegisterRow, string>("Reference model", r => r.ReferenceModelText); break;
            case "Interval":
                if (EditsInList) Source.WithItemTemplate<EquipmentRegisterRow>("Test interval", IntervalEditor, r => r.TestIntervalText);
                else Source.WithItemText<EquipmentRegisterRow, string>("Test interval", r => r.TestIntervalText);
                break;
            case "LastTested": Source.WithItemTemplate<EquipmentRegisterRow>("Last tested", r => TextCell(r.LastTestedText), r => EquipmentRegisterRow.DateKey(r.LastTested)); break;
            case "NextDue":
                Source.WithItemTemplate<EquipmentRegisterRow>("Next due", r => HeatShading ? HeatCell(r.NextDueText, r.Heat, r.StatusTip) : TextCell(r.NextDueText),
                    r => EquipmentRegisterRow.DateKey(r.NextDue));
                break;
            case "DueIn": Source.WithItemTemplate<EquipmentRegisterRow>("Due in", r => TextCell(r.DueInText), r => r.DueInSortKey); break;
            case "Status": Source.WithItemTemplate<EquipmentRegisterRow>("Status", StatusCell, r => r.StatusSortKey); break;
            case "FollowUps": Source.WithItemText<EquipmentRegisterRow, string>("Follow-ups", r => r.FollowUpsText); break;
            case "Physicist":
                if (EditsInList) Source.WithItemTemplate<EquipmentRegisterRow>("Primary physicist", PhysicistEditor, r => r.PrimaryPhysicist);
                else Source.WithItemWrappedText<EquipmentRegisterRow>("Primary physicist", r => r.PhysicistText, TrimmedGridColumns.Share(2), minWidth: 110);
                break;
            case "ServiceContact": Source.WithItemWrappedText<EquipmentRegisterRow>("Service contact", r => r.ServiceContact, TrimmedGridColumns.Share(2), minWidth: 110); break;
            case "Warranty": Source.WithItemTemplate<EquipmentRegisterRow>("Warranty ends", r => TextCell(r.WarrantyText), r => EquipmentRegisterRow.DateKey(r.Unit.WarrantyEndDate)); break;
            case "Contract": Source.WithItemTemplate<EquipmentRegisterRow>("Contract ends", r => TextCell(r.ContractEndText), r => EquipmentRegisterRow.DateKey(r.Unit.ServiceContractEndDate)); break;
        }
    }

    /// <summary>The status pill, and "Reported down" beside it while the site's mark waits for an answer (Q76).</summary>
    private static Control StatusCell(EquipmentRegisterRow r)
    {
        var status = StatusBadgeCell.Create(r.StatusWord, r.StatusTone, r.StatusTip);
        if (r.DownText is null) return status;
        var down = StatusBadgeCell.Create(r.DownText, r.Down!.State == UnitDownState.ReportedDown ? StatusBadgeCell.Fail : StatusBadgeCell.Accent, r.StatusTip);
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { status, down } };
    }

    private static TextBlock TextCell(string? text) => new() { Text = text ?? string.Empty, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Next due with its heat shading (EQM.02): a <c>Border.HeatCell</c> with class Heat1 to Heat4 (the view's styles colour it).</summary>
    internal static Control HeatCell(string? text, int heat, string? tip)
    {
        var cell = new Border { Child = TextCell(text), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        cell.Classes.Add("HeatCell");
        if (heat > 0) cell.Classes.Add("Heat" + heat.ToString(CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(tip)) ToolTip.SetTip(cell, tip);
        return cell;
    }

    // ------------------------------------------------------------------ editing in the list (EQM.14)

    private Control RoomEditor(EquipmentRegisterRow row)
    {
        var box = new TextBox { Text = row.Room ?? string.Empty, MinWidth = 90, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(box, "Type the room, then press Enter");
        void Commit()
        {
            var text = box.Text?.Trim() ?? string.Empty;
            if (!string.Equals(text, row.Room?.Trim() ?? string.Empty, StringComparison.Ordinal)) SetRoom(row, text);
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Commit(); e.Handled = true; }
            else if (e.Key == Key.Escape) { box.Text = row.Room ?? string.Empty; e.Handled = true; }
        };
        box.LostFocus += (_, _) => Commit();
        return box;
    }

    private Control PhysicistEditor(EquipmentRegisterRow row)
    {
        var names = PhysicistChoices.Select(c => c.Label).ToList();
        if (!names.Contains(row.PrimaryPhysicist)) names.Add(row.PrimaryPhysicist);
        var box = new ComboBox { ItemsSource = names, SelectedItem = row.PrimaryPhysicist, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is string name && name != row.PrimaryPhysicist)
                SetPhysicistOf([row.UnitId], name == EquipmentRegisterRow.NoPhysicist ? null : name);
        };
        return box;
    }

    /// <summary>The interval choices by text: the modality's standard, the standard intervals and the unit's own custom one.</summary>
    internal static string IntervalLabel(int? months) => months is null ? StandardIntervalLabel : TestSchedule.IntervalText(months);

    internal const string StandardIntervalLabel = "Modality's standard interval";

    private Control IntervalEditor(EquipmentRegisterRow row)
    {
        var choices = new List<(string Label, int? Months)> { (StandardIntervalLabel, null) };
        choices.AddRange(TestSchedule.StandardIntervals.Select(m => (TestSchedule.IntervalText(m), (int?)m)));
        var current = IntervalLabel(row.Unit.TestIntervalMonths);
        if (choices.All(c => c.Label != current)) choices.Add((current, row.Unit.TestIntervalMonths));
        var box = new ComboBox { ItemsSource = choices.Select(c => c.Label).ToList(), SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is string label && label != current && choices.FirstOrDefault(c => c.Label == label) is var pick && pick.Label is not null)
                SetIntervalOf([row.UnitId], pick.Months);
        };
        return box;
    }

    // ------------------------------------------------------------------ saved with the view

    /// <summary>Writes the view options into a saved view (with the filter bar's own state).</summary>
    public ListViewState CaptureOptions(ListViewState state) => state
        .With(ColumnsKey, string.Join(",", VisibleColumns))
        .With(GroupByKey, GroupBy)
        .With(HeatKey, HeatShading)
        .With(InlineKey, EditInList)
        .With(HealthKey, ShowHealthStrip)
        .With(ForecastKey, ShowForecast);

    /// <summary>Puts the view options back; names it does not know leave that option as it is. A view saved before EQM.09 says "By site".</summary>
    public void ApplyOptions(ListViewState state)
    {
        _rebuildingColumns = _applyingOptions = true;
        try
        {
            if (state.Text(ColumnsKey) is { } columns)
            {
                var keys = columns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
                foreach (var option in Columns) option.IsVisible = keys.Contains(option.Key);
            }

            if (state.Flag(HeatKey) is { } heat) HeatShading = heat;
            if (state.Flag(InlineKey) is { } inline) EditInList = inline;
            if (state.Flag(HealthKey) is { } health) ShowHealthStrip = health;
            if (state.Flag(ForecastKey) is { } forecast) ShowForecast = forecast;
            if (state.Text(GroupByKey) is { } group && GroupOptions.Contains(group)) GroupBy = group;
        }
        finally
        {
            _rebuildingColumns = _applyingOptions = false;
        }

        RebuildColumns();
    }

    /// <summary>A saved view from before EQM.09 names the grouped view "By site": read it as Grouped by site.</summary>
    internal static ListViewState Upgrade(ListViewState state)
    {
        // The Health system chip (2.93) kept the name; the Site group chip keeps the group's key.
        if (state.Text("HealthSystem") is { Length: > 0 } name && !state.ContainsKey(SiteGroupFilter.Key)
            && HealthSystemTree.Read().Nodes.FirstOrDefault(n => n.System.Name == name) is { } group)
            state = new ListViewState(state).With(SiteGroupFilter.Key, group.Key);
        if (state.Text("View") != LegacyBySiteMode) return state;
        var copy = new ListViewState(state).With("View", GroupedMode);
        if (!copy.ContainsKey(GroupByKey)) copy.With(GroupByKey, GroupBySite);
        return copy;
    }

    // ------------------------------------------------------------------ groups (EQM.09)

    /// <summary>A heading per group (site, modality, make or primary physicist) with its count and how many of its units are overdue.</summary>
    private List<GroupRow<EquipmentRegisterRow>> BuildGroups(IReadOnlyList<EquipmentRegisterRow> sorted)
    {
        var rows = GroupBy switch
        {
            GroupByModality => GroupedRows.Build(sorted, r => r.UnitText, r => r.Modality, order: Modalities.All),
            GroupByMake => GroupedRows.Build(sorted, r => r.UnitText, r => r.Unit.Make),
            GroupByPhysicist => GroupedRows.Build(sorted, r => r.UnitText, r => r.PrimaryPhysicist == EquipmentRegisterRow.NoPhysicist ? null : r.PrimaryPhysicist),
            _ => GroupedRows.Build(sorted, r => r.UnitText, r => r.SiteName)
        };
        foreach (var header in rows)
        {
            var overdue = GroupedRows.Items(header.Children).Count(r => r.IsOverdue && !r.Unit.IsRetired);
            header.Note = overdue > 0 ? $"{overdue} overdue" : null;
        }
        return rows;
    }
}
