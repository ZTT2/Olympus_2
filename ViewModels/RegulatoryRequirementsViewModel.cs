using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Requirements view of the Regulations tab (D382): one table of what the regulations ask for, in every jurisdiction, read without a network. The filter bar
/// searches every column and narrows by jurisdiction, modality and topic. Administrators add, edit, remove and restore rows; the editor opens in the Resources
/// page's side sheet.
/// </summary>
public sealed partial class RegulatoryRequirementsViewModel : ViewModelBase
{
    public const string JurisdictionKey = "Jurisdiction", ModalityKey = "Modality", TopicKey = "Topic", FederalKey = "Federal", RemovedKey = "Removed";

    private readonly ResourceViewModel _page;
    private List<RegulatoryRequirement> _all = [];
    private FilterChip? _federal;
    private bool _syncing;

    /// <summary>Test seam: opens a link (the default browser).</summary>
    internal Func<Control?, string, Task<bool>> Open { get; set; } = (anchor, url) => Services.LauncherService.OpenUrlAsync(anchor, url);

    public RegulatoryRequirementsViewModel(ResourceViewModel page)
    {
        _page = page;
        Source = new FlatTreeDataGridSource<RegulatoryRequirement>(_all)
            .WithWrappedText("Requirement", r => r.Requirement, TrimmedGridColumns.Share(3), 300)
            .WithWrappedText("Limit", r => r.Limit, TrimmedGridColumns.Share(1.6), 160)
            .WithWrappedText("How often", r => r.Frequency, TrimmedGridColumns.Share())
            .WithWrappedText("Citation", r => r.Citation, TrimmedGridColumns.Share(1.2), 190)
            .WithWrappedText("Jurisdiction", r => r.Jurisdiction, TrimmedGridColumns.Share(0.8), 150)
            .WithWrappedText("Modality", r => r.Modality, TrimmedGridColumns.Share(0.8), 150)
            .WithTemplateColumn<RegulatoryRequirement>("Status", new FuncDataTemplate<RegulatoryRequirement>((r, _) => StatusCell(r?.Status)))
            .WithWrappedText("Topic", r => r.Topic, TrimmedGridColumns.Share(0.8), 150);
        Source.RowSelection!.SelectionChanged += (_, _) => Selected = Source.RowSelection.SelectedItem;
        Filters.AddChoice(JurisdictionKey, "Jurisdiction", RegulationLibrary.All.Select(j => j.Name));
        Filters.AddChoice(ModalityKey, "Modality", RegulationLibrary.Modalities);
        Filters.AddChoice(TopicKey, "Topic", RequirementLibrary.Topics);
        Filters.Changed += (_, _) => Show();
    }

    protected override ToastManager? Toasts => _page.Toast;

    public FilterBarState Filters { get; } = new();

    public FlatTreeDataGridSource<RegulatoryRequirement> Source { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUrl), nameof(CanEditSelected), nameof(CanRemove), nameof(CanRestore))]
    private RegulatoryRequirement? _selected;

    [ObservableProperty] private bool _hasNoRows;
    [ObservableProperty] private string _emptyText = string.Empty;

    /// <summary>Administrators change the table; everybody else reads it.</summary>
    public bool CanChange => RegulatoryRequirements.CanChange;

    public bool HasUrl => !string.IsNullOrWhiteSpace(Selected?.Url);
    public bool CanEditSelected => CanChange && Selected is { Status: not RequirementStatus.Removed };
    public bool CanRemove => CanEditSelected;
    public bool CanRestore => CanChange && Selected is { Status: RequirementStatus.Changed or RequirementStatus.Removed };

    /// <summary>The side sheet is closed: the filters and the actions show. Next to the open sheet there is room for the table only.</summary>
    [ObservableProperty] private bool _showsTools = true;

    /// <summary>What the table is and what it is not.</summary>
    public string SourceText
    {
        get
        {
            if (Place is { } place && RequirementLibrary.Find(place) is null)
                return $"Olympus has no built-in requirements of {place} yet. Choose Agencies and Links for its regulations.";
            var read = RequirementLibrary.Find(Place ?? RegulationLibrary.Federal)!.Read;
            return $"A summary for quick use, read at the source on {read.ToShortDateString()}. Rules change, and not every rule is here: read the regulation itself before you rely on it.";
        }
    }

    /// <summary>The jurisdiction the filter names, or null for all.</summary>
    public string? Place => Filters.ValueOf(JurisdictionKey);

    /// <summary>Narrows the table to a jurisdiction (the other view of the tab shows it); one without requirements shows all.</summary>
    internal void Select(string jurisdiction) => Filters.Chip(JurisdictionKey)?.Choose(jurisdiction);

    private static Control StatusCell(RequirementStatus? status) => status switch
    {
        RequirementStatus.Own => StatusBadgeCell.Create("Added", StatusBadgeCell.Info, "Your team added this requirement"),
        RequirementStatus.Changed => StatusBadgeCell.Create("Edited", StatusBadgeCell.Info, "An administrator edited this requirement. Restore puts the original text back."),
        RequirementStatus.Removed => StatusBadgeCell.Create("Removed", StatusBadgeCell.Neutral, "Only administrators see this row. Restore puts it back on the table."),
        _ => new TextBlock()
    };

    /// <summary>Shows rows read from the database (the Resources page reads them with its other lists).</summary>
    internal void Use(List<RegulatoryRequirement> all)
    {
        _all = all;
        var removed = CanChange ? all.Count(r => r.Status == RequirementStatus.Removed) : 0;
        if (removed == 0) { if (Filters.Chip(RemovedKey) is { } old) Filters.Remove(old); }
        else (Filters.Chip(RemovedKey) ?? Filters.AddToggle(RemovedKey, "Removed")).Count = removed;
        OnPropertyChanged(nameof(CanChange));
        Show();
    }

    private void Reload() => Use(RegulatoryRequirements.All());

    private void Show()
    {
        if (_syncing) return;
        _syncing = true;
        try
        {
            // "Federal as well" only means something next to a state; it starts on, because federal rules apply there too.
            var isState = Place is { } p && p != RegulationLibrary.Federal;
            if (isState && _federal is null)
            {
                _federal = Filters.AddToggle(FederalKey, "Federal as well");
                _federal.IsActive = true;
            }
            else if (!isState && _federal is not null)
            {
                Filters.Remove(_federal);
                _federal = null;
            }
        }
        finally
        {
            _syncing = false;
        }

        var query = Filters.Query;
        var kept = Selected;
        var rows = _all.Where(r => Matches(r, query)).ToList();
        Source.Items = rows;
        if (kept is not null && rows.FindIndex(r => Same(r, kept)) is >= 0 and var at && Source.RowSelection is { } selection) selection.SelectedIndex = new IndexPath(at);
        else Selected = null;
        Filters.ResultText = rows.Count.Plural("requirement");
        HasNoRows = rows.Count == 0;
        EmptyText = Filters.HasActiveFilters ? "No requirement matches. Change the search or the filters." : "No requirements yet.";
        OnPropertyChanged(nameof(Place));
        OnPropertyChanged(nameof(SourceText));
    }

    private static bool Same(RegulatoryRequirement a, RegulatoryRequirement b) => a.BuiltInKey is { } key ? key == b.BuiltInKey : b.BuiltInKey is null && a.Id == b.Id;

    private static bool Matches(RegulatoryRequirement r, FilterQuery query)
    {
        if (query.IsOn(RemovedKey) != (r.Status == RequirementStatus.Removed)) return false;
        if (query.ValueOf(JurisdictionKey) is { } place && r.Jurisdiction != place && !(query.IsOn(FederalKey) && r.Jurisdiction == RegulationLibrary.Federal)) return false;
        if (query.ValueOf(ModalityKey) is { } modality && r.Modality != modality) return false;
        if (query.ValueOf(TopicKey) is { } topic && r.Topic != topic) return false;
        return query.Matches(r.Requirement, r.Limit, r.Frequency, r.Citation, r.Topic, r.Modality, r.Jurisdiction);
    }

    /// <summary>Opens the regulation of the selected row in the browser.</summary>
    [RelayCommand]
    private async Task OpenLink()
    {
        if (Selected?.Url is not { Length: > 0 } url) return;
        if (!await Open(ImageSeriesPicker.MainTopLevel(), url)) NotifyUser("Regulations", "The web page could not be opened.", success: false);
    }

    /// <summary>Enter or a double click: the editor for an administrator, the regulation's web page for the others.</summary>
    [RelayCommand]
    private Task OpenRow()
    {
        if (!CanEditSelected) return OpenLink();
        Edit();
        return Task.CompletedTask;
    }

    /// <summary>Add Requirement: for the jurisdiction, modality and topic the filters name.</summary>
    [RelayCommand]
    private void Add()
    {
        if (!CanChange) return;
        OpenEditor(new RegulatoryRequirement
        {
            Jurisdiction = Place ?? RegulationLibrary.Federal, Modality = Filters.ValueOf(ModalityKey) ?? ModalityGroup.General, Topic = Filters.ValueOf(TopicKey) ?? RequirementLibrary.Topics[0]
        });
    }

    [RelayCommand]
    private void Edit()
    {
        if (CanEditSelected) OpenEditor(Selected!);
    }

    private void OpenEditor(RegulatoryRequirement requirement)
    {
        var editor = new RequirementEditorViewModel(requirement);
        _page.OpenSheet(editor, saved =>
        {
            ShowsTools = true;
            if (!saved || editor.Result is not { } result) return;
            Reload();
            if (!Matches(result, Filters.Query)) Filters.ClearAll();   // the saved row is on screen
            var rows = (IReadOnlyList<RegulatoryRequirement>)Source.Items;
            for (var i = 0; i < rows.Count; i++)
                if (Same(rows[i], result) && Source.RowSelection is { } selection) selection.SelectedIndex = new IndexPath(i);
        });
        ShowsTools = !_page.RequirementSheet.IsOpen;
    }

    /// <summary>Remove: a built-in requirement leaves the table at once and can be restored; the practice's own is deleted after a question.</summary>
    [RelayCommand]
    private void Remove()
    {
        if (!CanRemove || Selected is not { } row) return;
        if (row.IsBuiltIn)
        {
            if (Try(() => RegulatoryRequirements.Remove(row)))
                NotifyUser("Regulations", "The requirement is off the table for your whole team. To put it back, choose Removed in the filters, then Restore.", success: true);
            return;
        }
        _page.Dialog.CreateDialog("Delete this requirement?", $"Your team added {row.Citation}. It is deleted for your whole team. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    _page.Dialog.Close(true);
                    Try(() => RegulatoryRequirements.Remove(row));
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _page.Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Restore: an edited or removed built-in requirement as it comes with Olympus.</summary>
    [RelayCommand]
    private void Restore()
    {
        if (!CanRestore || Selected is not { } row) return;
        if (row.Status == RequirementStatus.Removed)
        {
            Try(() => RegulatoryRequirements.Restore(row));
            return;
        }
        _page.Dialog.CreateDialog("Restore the original text?", $"Your team's text of {row.Citation} is replaced for your whole team.")
            .WithPrimaryButton("Restore", () =>
            {
                _page.Dialog.Close(true);
                Try(() => RegulatoryRequirements.Restore(row));
            })
            .WithCancelButton("Cancel", () => _page.Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private bool Try(Action change)
    {
        var problem = Attempt(change);
        if (problem is not null) NotifyUser("Regulations", problem, success: false);
        Reload();
        return problem is null;
    }
}
