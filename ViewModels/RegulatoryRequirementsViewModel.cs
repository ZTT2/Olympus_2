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
/// The Requirements view of the Regulations tab (D382): one table of what the regulations ask for, in the jurisdictions of the country chosen on the tab, read
/// without a network. The filter bar searches every column and narrows by jurisdiction, modality and topic. Administrators add, edit, remove and restore rows; the editor opens in the Resources
/// page's side sheet.
/// </summary>
public sealed partial class RegulatoryRequirementsViewModel : ViewModelBase
{
    public const string JurisdictionKey = "Jurisdiction", ModalityKey = "Modality", TopicKey = "Topic", ParentKey = "Parent", RemovedKey = "Removed";

    private readonly ResourceViewModel _page;
    private List<RegulatoryRequirement> _all = [];
    private FilterChip? _parent;
    private string _country = RegulationLibrary.DefaultCountry;
    /// <summary>The names of the country's jurisdictions (Federal and the states), and of those above the chosen one (Federal, the European Union).</summary>
    private HashSet<string> _within = [], _above = [];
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
        Filters.AddChoice(JurisdictionKey, "Jurisdiction", Scope());
        Filters.AddChoice(ModalityKey, "Modality", RegulationLibrary.Modalities);
        Filters.AddChoice(TopicKey, "Topic", RequirementLibrary.Topics);
        Filters.Changed += (_, _) => Show();
    }

    protected override ToastManager? Toasts => _page.Toast;

    public FilterBarState Filters { get; } = new();

    /// <summary>
    /// The code of the country the tab shows (<c>US</c>): the table holds its jurisdictions, and the jurisdiction filter offers them. Set by the tab's Country box.
    /// </summary>
    public string Country
    {
        get => _country;
        set
        {
            if (string.Equals(value, _country, StringComparison.OrdinalIgnoreCase) || RegulationLibrary.FindCode(value) is null) return;
            _country = value;
            var place = Place;
            _syncing = true;
            try
            {
                // In the standard order: the jurisdiction chip comes first, as when the page opened.
                var chips = Filters.Chips.Where(c => c.Key is ModalityKey or TopicKey).Select(c => (c.Key, c.Label, c.Options, c.Value)).ToList();
                foreach (var chip in Filters.Chips.Where(c => c.IsChoice).ToList()) Filters.Remove(chip);
                Filters.AddChoice(JurisdictionKey, "Jurisdiction", Scope());
                foreach (var (key, label, options, chosen) in chips)
                    if (Filters.AddChoice(key, label, options) is { } again && chosen is not null) again.Choose(chosen);
                if (place is not null && Scope().Contains(place)) Filters.Chip(JurisdictionKey)!.Choose(place);
            }
            finally
            {
                _syncing = false;
            }
            OnPropertyChanged();
            Show();
        }
    }

    /// <summary>The names of the jurisdictions of <see cref="Country"/>, in the order of the tab.</summary>
    private List<string> Scope() => RegulationLibrary.Within(_country).Select(j => j.Name).ToList();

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
            var place = Place ?? RegulationLibrary.FindCode(_country)?.Name ?? RegulationLibrary.Federal;
            if (RequirementLibrary.Find(place) is null)
                return $"Olympus has no built-in requirements of {place} yet. Choose Agencies and Links for its regulations.";
            var read = RequirementLibrary.Find(place)!.Read;
            return $"A summary for quick use, read at the source on {read.ToShortDateString()}. Rules change, and not every rule is here: read the regulation itself before you rely on it.";
        }
    }

    /// <summary>The jurisdiction the filter names, or null for all.</summary>
    public string? Place => Filters.ValueOf(JurisdictionKey);

    /// <summary>Narrows the table to a jurisdiction of <see cref="Country"/> (the other view of the tab shows it); its country's own shows the whole country.</summary>
    internal void Select(string jurisdiction)
    {
        // A country with one jurisdiction needs no choice: its table is that jurisdiction.
        if (Scope().Count == 1) Filters.Chip(JurisdictionKey)?.Choose(null);
        else Filters.Chip(JurisdictionKey)?.Choose(jurisdiction);
    }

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
            // "Federal as well" next to a state, "European Union as well" in a member state; it starts on, because those rules apply there too.
            _within = Scope().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var here = RegulationLibrary.Find(Place) ?? (_within.Count == 1 ? RegulationLibrary.FindCode(_country) : null);
            var above = here is null ? [] : RegulationLibrary.Chain(here.Code).Skip(1).Select(j => j.Name).ToList();
            _above = above.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var label = above.Count == 0 ? null : $"{string.Join(" and ", above)} as well";
            if (_parent is not null && _parent.Label != label)
            {
                Filters.Remove(_parent);
                _parent = null;
            }
            if (label is not null && _parent is null)
            {
                _parent = Filters.AddToggle(ParentKey, label);
                _parent.IsActive = true;
            }
        }
        finally
        {
            _syncing = false;
        }

        var query = Filters.Query;
        var kept = Selected;
        var rows = _all.Where(r => Matches(r, query, _within, _above)).ToList();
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

    private static bool Matches(RegulatoryRequirement r, FilterQuery query, HashSet<string> within, HashSet<string> above)
    {
        if (query.IsOn(RemovedKey) != (r.Status == RequirementStatus.Removed)) return false;
        var asWell = query.IsOn(ParentKey) && above.Contains(r.Jurisdiction);
        if (!within.Contains(r.Jurisdiction) && !asWell) return false;
        if (query.ValueOf(JurisdictionKey) is { } place && r.Jurisdiction != place && !asWell) return false;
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
            Jurisdiction = Place ?? RegulationLibrary.FindCode(_country)?.Name ?? RegulationLibrary.Federal, Modality = Filters.ValueOf(ModalityKey) ?? ModalityGroup.General, Topic = Filters.ValueOf(TopicKey) ?? RequirementLibrary.Topics[0]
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
            if (!Matches(result, Filters.Query, _within, _above))
            {
                // The saved row is on screen.
                Filters.ClearAll();
                _page.Regulations.Select(result.Jurisdiction);   // its country on the tab
                Select(result.Jurisdiction);
            }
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
