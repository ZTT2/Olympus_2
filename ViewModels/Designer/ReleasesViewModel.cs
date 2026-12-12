using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>One choice in a release item's suite version list (or "None" when <see cref="VersionId"/> is null).</summary>
/// <param name="VersionId">The suite version id, or null for no suite in this release.</param>
/// <param name="Label">The text shown, for example "Version 3: tightened limits".</param>
public sealed record ReleaseVersionOption(int? VersionId, string Label)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>One choice in a release item's template version list (or "Standard (default)" when <see cref="VersionId"/> is null).</summary>
/// <param name="VersionId">The template version id, or null for Standard version 1.</param>
/// <param name="Label">The text shown, for example "Clinic v2".</param>
public sealed record ReleaseTemplateOption(int? VersionId, string Label)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>One make template of a release item row: the make (matched by brand) and the template version its units get.</summary>
public sealed partial class ReleaseMakeTemplateRow : ObservableObject
{
    /// <summary>Creates a row.</summary>
    public ReleaseMakeTemplateRow(ReleaseItemRow owner, string make, ReleaseTemplateOption template)
    {
        Owner = owner;
        _make = make;
        _selectedTemplate = template;
    }

    /// <summary>The release item row this make template belongs to (its template list, makes and editability).</summary>
    public ReleaseItemRow Owner { get; }

    /// <summary>The make, as typed or picked ("GE" also matches a unit of make "GE HealthCare").</summary>
    [ObservableProperty] private string _make;

    /// <summary>The chosen template version.</summary>
    [ObservableProperty] private ReleaseTemplateOption _selectedTemplate;
}

/// <summary>One modality row of the selected release: the suite version and the template versions chosen for it (the default and one per make).</summary>
public sealed partial class ReleaseItemRow : ObservableObject
{
    private readonly IReadOnlyDictionary<int, IReadOnlyList<string>> _layerMakes;

    /// <summary>Creates a row.</summary>
    /// <param name="makeTemplates">The item's stored make templates; each template version must be in <paramref name="templateOptions"/>.</param>
    /// <param name="layerMakes">Per suite version, the makes of its make layers (the makes suggested for a make template).</param>
    public ReleaseItemRow(string modality, IReadOnlyList<ReleaseVersionOption> options, ReleaseVersionOption selected,
        IReadOnlyList<ReleaseTemplateOption>? templateOptions = null, ReleaseTemplateOption? selectedTemplate = null, bool isEditable = true,
        IReadOnlyList<ReleaseMakeTemplate>? makeTemplates = null, IReadOnlyDictionary<int, IReadOnlyList<string>>? layerMakes = null)
    {
        Modality = modality;
        Options = options;
        _selectedOption = selected;
        TemplateOptions = templateOptions ?? new[] { new ReleaseTemplateOption(null, ReleasesViewModel.StandardTemplateText) };
        _selectedTemplate = selectedTemplate ?? TemplateOptions[0];
        IsEditable = isEditable;
        _layerMakes = layerMakes ?? new Dictionary<int, IReadOnlyList<string>>();
        MakeTemplateOptions = TemplateOptions.Where(o => o.VersionId is not null).ToList();
        foreach (var stored in makeTemplates ?? Array.Empty<ReleaseMakeTemplate>())
            MakeTemplates.Add(new ReleaseMakeTemplateRow(this, stored.Make,
                TemplateOptions.FirstOrDefault(o => o.VersionId == stored.TemplateVersionID) ?? new ReleaseTemplateOption(stored.TemplateVersionID, $"Template version {stored.TemplateVersionID}")));
        MakeTemplates.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasMakeTemplates));
            OnPropertyChanged(nameof(ShowsMakeTemplates));
        };
    }

    /// <summary>The make templates: units whose make has the brand of one of these get its template version instead of the default.</summary>
    public ObservableCollection<ReleaseMakeTemplateRow> MakeTemplates { get; } = new();

    /// <summary>The published template versions a make template can use (the template list without Standard).</summary>
    public IReadOnlyList<ReleaseTemplateOption> MakeTemplateOptions { get; }

    /// <summary>The makes of the chosen suite version's make layers, suggested when typing a make.</summary>
    public IReadOnlyList<string> MakeOptions => SelectedOption.VersionId is { } id && _layerMakes.TryGetValue(id, out var makes) ? makes : Array.Empty<string>();

    /// <summary>True when the item has at least one make template (its list shows).</summary>
    public bool HasMakeTemplates => MakeTemplates.Count > 0;

    /// <summary>True when a make template can be added: the template list can be edited and there is a template to choose.</summary>
    public bool CanAddMakeTemplate => IsTemplateEditable && MakeTemplateOptions.Count > 0;

    /// <summary>True when the "Templates for specific makes" part of the row shows: it has make templates, or one can be added.</summary>
    public bool ShowsMakeTemplates => HasMakeTemplates || CanAddMakeTemplate;

    /// <summary>Adds a make template: the first suggested make not used yet (or none), with the first template version.</summary>
    [RelayCommand(CanExecute = nameof(CanAddMakeTemplate))]
    private void AddMakeTemplate()
    {
        var make = MakeOptions.FirstOrDefault(m => MakeTemplates.All(t => !MakeNames.SameBrand(t.Make, m))) ?? string.Empty;
        MakeTemplates.Add(new ReleaseMakeTemplateRow(this, make, MakeTemplateOptions[0]));
    }

    /// <summary>Removes one make template; its make's units then get the default template.</summary>
    [RelayCommand(CanExecute = nameof(IsTemplateEditable))]
    private void RemoveMakeTemplate(ReleaseMakeTemplateRow? row)
    {
        if (row is not null) MakeTemplates.Remove(row);
    }

    partial void OnSelectedOptionChanged(ReleaseVersionOption value)
    {
        OnPropertyChanged(nameof(MakeOptions));
        OnPropertyChanged(nameof(CanAddMakeTemplate));
        OnPropertyChanged(nameof(ShowsMakeTemplates));
        AddMakeTemplateCommand.NotifyCanExecuteChanged();
        RemoveMakeTemplateCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The make templates to save: the rows with a template, the make trimmed.</summary>
    public List<ReleaseMakeTemplate> ChosenMakeTemplates() =>
        MakeTemplates.Where(m => m.SelectedTemplate?.VersionId is not null)
            .Select(m => new ReleaseMakeTemplate((m.Make ?? string.Empty).Trim(), m.SelectedTemplate.VersionId!.Value)).ToList();

    /// <summary>The empty "Standard (default)" entry first, then the published template versions that fit this modality.</summary>
    public IReadOnlyList<ReleaseTemplateOption> TemplateOptions { get; }

    /// <summary>The chosen template version (the first entry means Standard version 1, stored as null).</summary>
    [ObservableProperty] private ReleaseTemplateOption _selectedTemplate;

    /// <summary>True when the release is a draft; the pickers are read-only for a published or retired release.</summary>
    public bool IsEditable { get; }

    /// <summary>The canonical modality name.</summary>
    public string Modality { get; }

    /// <summary>The published suite versions of this modality's suite, preceded by "None".</summary>
    public IReadOnlyList<ReleaseVersionOption> Options { get; }

    /// <summary>The chosen suite version (the "None" option leaves the modality out of the release).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsTemplateEditable))] private ReleaseVersionOption _selectedOption;

    /// <summary>True when the Template picker can be used: the release is a draft and a suite version is chosen (a row with suite version "None" is not saved, so a template choice would be lost).</summary>
    public bool IsTemplateEditable => IsEditable && SelectedOption.VersionId is not null;
}

/// <summary>One line of the release list.</summary>
public sealed class ReleaseListRow
{
    /// <summary>Creates a row.</summary>
    public ReleaseListRow(Release release, bool isPracticeDefault)
    {
        Release = release;
        IsPracticeDefault = isPracticeDefault;
    }

    /// <summary>The release.</summary>
    public Release Release { get; }

    /// <summary>True for the practice default release.</summary>
    public bool IsPracticeDefault { get; }

    /// <summary>The release name.</summary>
    public string Name => Release.Name;

    /// <summary>True when the release is a draft.</summary>
    public bool IsDraft => Release.State == SuiteStates.Draft;

    /// <summary>True when the release is published.</summary>
    public bool IsPublished => Release.State == SuiteStates.Published;

    /// <summary>True when the release is neither a draft nor published (retired).</summary>
    public bool IsRetired => !IsDraft && !IsPublished;

    /// <summary>The name with its state, for example "Spring 2026 (Published, practice default)".</summary>
    public string Display => IsPracticeDefault ? $"{Release.Name} ({Release.State}, practice default)" : $"{Release.Name} ({Release.State})";
}

/// <summary>
/// The Releases tab of the Test Suites page: the releases, the suite version each modality uses, and the publish,
/// retire and set-as-practice-default actions. Retiring a release that users are pinned to, and setting a default
/// that leaves units uncovered, first ask for confirmation (spec stage A section 5).
/// </summary>
public sealed partial class ReleasesViewModel : ViewModelBase
{
    private Action? _confirmAction;
    private int? _fieldsReleaseId; // the release whose name and notes the boxes hold
    private bool _itemsLoaded = true; // false while the selected release's items are not on screen (a failed read): saving then would wipe them

    /// <summary>The label of the entry that means Standard version 1 (a null template version).</summary>
    public const string StandardTemplateText = "Standard (default)";

    /// <summary>Creates the tab.</summary>
    public ReleasesViewModel()
    {
        Refresh();
    }

    /// <summary>The releases, oldest first.</summary>
    public ObservableCollection<ReleaseListRow> Releases { get; } = new();

    /// <summary>The modality rows of the selected release.</summary>
    public ObservableCollection<ReleaseItemRow> Items { get; } = new();

    /// <summary>The selected release.</summary>
    [ObservableProperty] private ReleaseListRow? _selectedRelease;

    /// <summary>The name being edited (a draft only).</summary>
    [ObservableProperty] private string _name = string.Empty;

    /// <summary>The notes being edited (a draft only).</summary>
    [ObservableProperty] private string _notes = string.Empty;

    /// <summary>The result of the last action, or the reason it was refused.</summary>
    [ObservableProperty] private string _statusMessage = string.Empty;

    /// <summary>The question waiting for a Yes or No (empty when none).</summary>
    [ObservableProperty] private string _confirmationText = string.Empty;

    /// <summary>The confirm button's text, naming the action the waiting question is about ("Retire Anyway", "Set Default Anyway").</summary>
    [ObservableProperty] private string _confirmLabel = string.Empty;

    /// <summary>"3 releases" (or "1 release").</summary>
    public string CountText => Releases.Count.Plural("release");

    /// <summary>True when a release is selected (its details show on the right).</summary>
    public bool HasSelection => SelectedRelease is not null;

    /// <summary>True when the list holds no release at all (the empty state shows, whatever is selected).</summary>
    public bool HasNoReleases => Releases.Count == 0;

    /// <summary>True when a question is waiting.</summary>
    public bool HasConfirmation => ConfirmationText.Length > 0;

    /// <summary>True when the selected release is a draft.</summary>
    public bool IsDraftSelected => SelectedRelease?.Release.State == SuiteStates.Draft;

    /// <summary>True when the selected release is published.</summary>
    public bool IsPublishedSelected => SelectedRelease?.Release.State == SuiteStates.Published;

    /// <summary>True when the selected release is published and not already the practice default.</summary>
    public bool CanSetDefault => IsPublishedSelected && SelectedRelease is { IsPracticeDefault: false };

    partial void OnConfirmationTextChanged(string value) => OnPropertyChanged(nameof(HasConfirmation));

    partial void OnSelectedReleaseChanged(ReleaseListRow? value)
    {
        ClearConfirmation();
        LoadItems();
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsDraftSelected));
        OnPropertyChanged(nameof(IsPublishedSelected));
        OnPropertyChanged(nameof(CanSetDefault));
        if (IsPiloting) LoadPilotUsers();   // SUI.14
    }

    /// <summary>
    /// Reloads the release list, keeping the selection where it still exists. A failed read keeps what is shown and sets
    /// <see cref="ViewModelBase.Loading"/> (the tab shows the banner with Retry), so a failure is not an empty list.
    /// </summary>
    public void Refresh() => _ = Loading.Run("the releases", () => (Releases: ReleaseManager.GetReleases(), DefaultId: ReleaseManager.DefaultRelease()?.Id), ApplyReleases);

    private void ApplyReleases((List<Release> Releases, int? DefaultId) read)
    {
        var keep = SelectedRelease?.Release.Id;
        Releases.Clear();
        foreach (var r in read.Releases) Releases.Add(new ReleaseListRow(r, r.Id == read.DefaultId));
        SelectedRelease = Releases.FirstOrDefault(r => r.Release.Id == keep) ?? Releases.FirstOrDefault();
        LoadItems();
        OnPropertyChanged(nameof(IsDraftSelected));
        OnPropertyChanged(nameof(IsPublishedSelected));
        OnPropertyChanged(nameof(CanSetDefault));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(HasNoReleases));
        OnPropertyChanged(nameof(HasSelection));
        if (_openBundle is not null) RefreshBundle();
    }

    /// <summary>What the item rows of one release are built from; every database read of the rows happens in <see cref="ReadItems"/>.</summary>
    private sealed record ItemsRead(
        List<ReleaseItem> Stored,
        int? StandardId,
        List<(ReportTemplate Template, ReportTemplateVersion Version)> PublishedTemplates,
        Dictionary<string, List<SuiteVersion>> SuiteVersions,
        Dictionary<int, ReleaseTemplateOption> KeptTemplates,
        Dictionary<int, IReadOnlyList<string>> LayerMakes);

    private static ItemsRead ReadItems(int releaseId)
    {
        var stored = ReleaseManager.GetItems(releaseId).ToList();
        var standardId = ReportTemplateManager.GetStandardVersion1()?.Id;
        var published = ReportTemplateManager.GetTemplates()
            .SelectMany(t => ReportTemplateManager.GetVersions(t.Id).Where(v => v.State == SuiteStates.Published && v.Id != standardId).Select(v => (Template: t, Version: v)))
            .ToList();
        var suiteVersions = new Dictionary<string, List<SuiteVersion>>(StringComparer.Ordinal);
        foreach (var modality in Modalities.All)
            if (SuiteManager.GetSuiteByModality(modality) is { } suite) suiteVersions[modality] = SuiteManager.GetVersions(suite.Id);
        var kept = new Dictionary<int, ReleaseTemplateOption>();
        foreach (var id in stored.Select(i => i.TemplateVersionID).OfType<int>().Concat(stored.SelectMany(i => i.MakeTemplates.Select(m => m.TemplateVersionID))).Distinct())
            if (id != standardId) kept[id] = KeptTemplateOption(id);
        var chosen = stored.Select(i => i.SuiteVersionId).ToHashSet();
        var layerMakes = new Dictionary<int, IReadOnlyList<string>>();
        foreach (var version in suiteVersions.Values.SelectMany(v => v).Where(v => v.State == SuiteStates.Published || chosen.Contains(v.Id)))
            layerMakes[version.Id] = ReleaseManager.LayerMakes(version);
        return new ItemsRead(stored, standardId, published, suiteVersions, kept, layerMakes);
    }

    private void LoadItems()
    {
        Items.Clear();
        _itemsLoaded = false;
        if (SelectedRelease is not { } row)
        {
            Name = string.Empty;
            Notes = string.Empty;
            _fieldsReleaseId = null;
            _itemsLoaded = true;
            return;
        }
        // A reload of the same release (Retry, a refresh) keeps what was typed in the name and notes boxes.
        if (_fieldsReleaseId != row.Release.Id)
        {
            Name = row.Release.Name;
            Notes = row.Release.Notes ?? string.Empty;
            _fieldsReleaseId = row.Release.Id;
        }
        var release = row.Release;
        _ = Loading.Run("the release's items", () => ReadItems(release.Id), read => BuildItems(release, read));
    }

    private void BuildItems(Release release, ItemsRead read)
    {
        var chosen = read.Stored.ToDictionary(i => i.Modality, i => i.SuiteVersionId, StringComparer.Ordinal);
        var chosenTemplate = read.Stored.ToDictionary(i => i.Modality, i => i.TemplateVersionID, StringComparer.Ordinal);
        var chosenMakes = read.Stored.ToDictionary(i => i.Modality, i => i.MakeTemplates, StringComparer.Ordinal);
        var draft = release.State == SuiteStates.Draft;
        var rows = new List<ReleaseItemRow>();
        foreach (var modality in Modalities.All)
        {
            var options = new List<ReleaseVersionOption> { new(null, "None") };
            if (read.SuiteVersions.TryGetValue(modality, out var versions))
            {
                foreach (var v in versions.Where(v => v.State == SuiteStates.Published || chosen.GetValueOrDefault(modality) == v.Id))
                    options.Add(new ReleaseVersionOption(v.Id, $"Version {v.VersionNumber}" + (string.IsNullOrWhiteSpace(v.ChangeNote) ? string.Empty : ": " + v.ChangeNote)));
            }
            var selected = chosen.TryGetValue(modality, out var id) ? options.FirstOrDefault(o => o.VersionId == id) ?? options[0] : options[0];
            var templateOptions = new List<ReleaseTemplateOption> { new(null, StandardTemplateText) };
            foreach (var (t, v) in read.PublishedTemplates)
            {
                if (t.Scope.Equals("Any", StringComparison.OrdinalIgnoreCase) || Modalities.Normalize(t.Scope) == Modalities.Normalize(modality))
                    templateOptions.Add(new ReleaseTemplateOption(v.Id, $"{t.Name} v{v.VersionNumber}"));
            }
            var selectedTemplate = templateOptions[0];
            if (chosenTemplate.GetValueOrDefault(modality) is { } templateId && templateId != read.StandardId)
            {
                selectedTemplate = templateOptions.FirstOrDefault(o => o.VersionId == templateId) ?? read.KeptTemplates[templateId];
                if (!templateOptions.Contains(selectedTemplate)) templateOptions.Add(selectedTemplate);
            }
            var makeTemplates = chosenMakes.GetValueOrDefault(modality) ?? new List<ReleaseMakeTemplate>();
            foreach (var makeTemplate in makeTemplates)
                if (templateOptions.All(o => o.VersionId != makeTemplate.TemplateVersionID) && read.KeptTemplates.TryGetValue(makeTemplate.TemplateVersionID, out var keptOption))
                    templateOptions.Add(keptOption);
            if (draft || selected.VersionId is not null)
                rows.Add(new ReleaseItemRow(modality, options, selected, templateOptions, selectedTemplate, draft, makeTemplates, read.LayerMakes));
        }
        foreach (var r in rows) Items.Add(r);
        _itemsLoaded = true;
    }

    /// <summary>
    /// An item's stored template version that is not in the list stays visible, so opening a draft does not change it: marked
    /// "(retired)" when it is retired, "(not available for this modality)" when another stored version is not offered, and
    /// "Template version [id] (missing)" when the row no longer exists.
    /// </summary>
    private static ReleaseTemplateOption KeptTemplateOption(int versionId)
    {
        var version = ReportTemplateManager.GetVersion(versionId);
        var template = version is null ? null : ReportTemplateManager.GetTemplate(version.TemplateId);
        if (version is null || template is null)
            return new ReleaseTemplateOption(versionId, $"Template version {versionId} (missing)");
        var name = $"{template.Name} v{version.VersionNumber}";
        return new ReleaseTemplateOption(versionId, name + (version.State == SuiteStates.Retired ? " (retired)" : " (not available for this modality)"));
    }

    /// <summary>
    /// Runs a release action. On failure the plain message goes to <see cref="StatusMessage"/> (this tab has no toast host): our own
    /// messages (a rule that refused, an administrator needed) as written, a busy database as "try again", anything else as
    /// <paramref name="failed"/> plus what to do. The details go to the log.
    /// </summary>
    private bool Run(Action action, string failed)
    {
        if (Attempt(action, failed + " Try again in a moment. The details are in the log.") is { } message)
        {
            StatusMessage = message;
            return false;
        }
        return true;
    }

    private void ClearConfirmation()
    {
        _confirmAction = null;
        ConfirmationText = string.Empty;
        ConfirmLabel = string.Empty;
    }

    private void Reselect(int id)
    {
        Refresh();
        SelectedRelease = Releases.FirstOrDefault(r => r.Release.Id == id) ?? SelectedRelease;
    }

    /// <summary>Creates a draft release, a copy of the selected release when there is one.</summary>
    [RelayCommand]
    private void NewDraft()
    {
        Release? created = null;
        var copy = SelectedRelease?.Release.Id;
        var name = "New release";
        for (var n = 2; Releases.Any(r => string.Equals(r.Release.Name, name, StringComparison.OrdinalIgnoreCase)); n++) name = $"New release {n}";
        if (!Run(() => created = ReleaseManager.CreateDraftRelease(name, null, copy), "The draft release could not be created.")) return;
        StatusMessage = $"Created the draft '{created!.Name}'.";
        Reselect(created.Id);
    }

    /// <summary>Saves the name, notes and chosen suite versions of the selected draft.</summary>
    [RelayCommand]
    private void SaveDraft() => SaveDraftCore();

    /// <summary>Saves the selected draft; true when it was saved (the status line says why when not). Publish goes on only on true (A22-19).</summary>
    private bool SaveDraftCore()
    {
        if (SelectedRelease is not { } row || !IsDraftSelected) return false;
        if (!_itemsLoaded)
        {
            StatusMessage = "The release's items did not load, so nothing was saved. Use Retry above, then save again.";
            return false;
        }
        var items = Items.Where(i => i.SelectedOption.VersionId is not null)
            .Select(i => new ReleaseItem
            {
                ReleaseId = row.Release.Id, Modality = i.Modality, SuiteVersionId = i.SelectedOption.VersionId!.Value, TemplateVersionID = i.SelectedTemplate?.VersionId,
                MakeTemplates = i.ChosenMakeTemplates()
            }).ToList();
        if (!Run(() => ReleaseManager.SaveDraftRelease(row.Release.Id, Name, string.IsNullOrWhiteSpace(Notes) ? null : Notes, row.Release.ReportTemplate, items), "The draft could not be saved.")) return false;
        StatusMessage = "Saved the draft.";
        Reselect(row.Release.Id);
        return true;
    }

    /// <summary>Deletes the selected draft.</summary>
    [RelayCommand]
    private void DeleteDraft()
    {
        if (SelectedRelease is not { } row || !IsDraftSelected) return;
        if (!Run(() => ReleaseManager.DeleteDraftRelease(row.Release.Id), "The draft could not be deleted.")) return;
        StatusMessage = $"Deleted the draft '{row.Release.Name}'.";
        Refresh();
    }

    /// <summary>Saves, then publishes the selected draft; the problems are listed in the status line.</summary>
    [RelayCommand]
    private void Publish()
    {
        if (SelectedRelease is not { } row || !IsDraftSelected) return;
        var id = row.Release.Id;
        if (!SaveDraftCore()) return;
        var name = Name;
        ReleasePublishResult? result = null;
        if (!Run(() => result = ReleaseManager.PublishRelease(id), "The release could not be published.")) return;
        StatusMessage = result!.Published ? $"Published '{name}'. It can no longer be changed." : "Not published: " + string.Join(" ", result.Problems);
        Reselect(id);
    }

    /// <summary>Retires the selected published release; asks first when users are pinned to it.</summary>
    [RelayCommand]
    private void Retire()
    {
        if (SelectedRelease is not { } row || !IsPublishedSelected) return;
        var id = row.Release.Id;
        ReleaseRetireResult? result = null;
        if (!Run(() => result = ReleaseManager.RetireRelease(id, false), "The release could not be retired.")) return;
        if (result!.Retired)
        {
            StatusMessage = $"Retired '{row.Release.Name}'.";
            Reselect(id);
            return;
        }
        if (result.IsPracticeDefault)
        {
            StatusMessage = "This release is the practice default. Set another release as the default before retiring it.";
            return;
        }
        ConfirmationText = $"{result.PinnedUserIds.Count} user(s) are pinned to '{row.Release.Name}': {string.Join(", ", PinnedUserNames(result.PinnedUserIds))}. They will use the practice default release instead. Retire it anyway?";
        ConfirmLabel = "Retire Anyway";
        _confirmAction = () =>
        {
            if (!Run(() => result = ReleaseManager.RetireRelease(id, true), "The release could not be retired.")) return;
            StatusMessage = result!.Retired ? $"Retired '{row.Release.Name}'." : "The release was not retired.";
            Reselect(id);
        };
    }

    private static List<string> PinnedUserNames(IEnumerable<int> ids)
    {
        var users = UserManager.GetUsers();
        return ids.Select(i => users.FirstOrDefault(u => u.UserId == i)?.Username ?? $"user {i}").ToList();
    }

    /// <summary>Sets the selected published release as the practice default; asks first when units would be left uncovered.</summary>
    [RelayCommand]
    private void SetDefault()
    {
        if (SelectedRelease is not { } row || !CanSetDefault) return;
        var id = row.Release.Id;
        PracticeDefaultResult? result = null;
        if (!Run(() => result = ReleaseManager.SetPracticeDefault(id, false), "The practice default could not be set.")) return;
        if (result!.Changed)
        {
            StatusMessage = $"'{row.Release.Name}' is now the practice default.";
            Reselect(id);
            return;
        }
        var gaps = string.Join(" and ", result.Gaps.Select(g => $"{g.Modality} ({g.ActiveUnitCount.Plural("unit")})"));
        ConfirmationText = $"This release has no suite for {gaps}. New tests for those units will be disabled. Set it as the practice default anyway?";
        ConfirmLabel = "Set Default Anyway";
        _confirmAction = () =>
        {
            if (!Run(() => result = ReleaseManager.SetPracticeDefault(id, true), "The practice default could not be set.")) return;
            StatusMessage = $"'{row.Release.Name}' is now the practice default.";
            Reselect(id);
        };
    }

    /// <summary>Answers the waiting question with Yes.</summary>
    [RelayCommand]
    private void Confirm()
    {
        var action = _confirmAction;
        ClearConfirmation();
        action?.Invoke();
    }

    /// <summary>Answers the waiting question with No.</summary>
    [RelayCommand]
    private void CancelConfirmation()
    {
        ClearConfirmation();
        StatusMessage = "Nothing was changed.";
    }

    // ------------------------------------------------------------------ release bundles

    /// <summary>Asks for a path to save a release bundle to, given a suggested file name; null when cancelled. Set by the view.</summary>
    public Func<string, Task<string?>>? PickSavePath { get; set; }

    /// <summary>Asks for a release bundle to import; null when cancelled. Set by the view.</summary>
    public Func<Task<string?>>? PickOpenPath { get; set; }

    /// <summary>Where each modality of the imported bundle stands: its suite version and template version; empty until a bundle is imported.</summary>
    public ObservableCollection<BundleItemStatus> BundleItems { get; } = new();

    /// <summary>What importing the bundle did, one line for each suite and template file; empty until a bundle is imported.</summary>
    public ObservableCollection<string> BundleLines { get; } = new();

    /// <summary>The name of the imported bundle's release, for the heading of its list; empty when no bundle is open.</summary>
    [ObservableProperty] private string _bundleTitle = string.Empty;

    /// <summary>True when a bundle has been imported and its status is shown.</summary>
    public bool HasBundle => BundleTitle.Length > 0;

    /// <summary>True when every item of the open bundle has a published suite version and template version with the bundle's content hash.</summary>
    public bool CanCreateFromBundle => _openBundle is not null && BundleItems.Count > 0 && BundleItems.All(i => i.Ready);

    private ReleaseBundleRead? _openBundle;

    partial void OnBundleTitleChanged(string value) => OnPropertyChanged(nameof(HasBundle));

    /// <summary>Export Release: writes the selected release, its suite versions and its template versions, to a <c>.olympus-release.zip</c> bundle.</summary>
    [RelayCommand]
    private async Task ExportReleaseAsync()
    {
        if (SelectedRelease is not { } row || PickSavePath is null) return;
        var id = row.Release.Id;
        byte[] bytes = Array.Empty<byte>();
        try
        {
            await Task.Run(() => bytes = ReleaseBundle.Export(id));
        }
        catch (SystemException e) when (e is not OutOfMemoryException)
        {
            StatusMessage = UserMessages.For(e, "The release could not be exported.");
            return;
        }

        var path = await PickSavePath(ReleaseBundle.SuggestedFileName(row.Release.Name));
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            await File.WriteAllBytesAsync(path, bytes);
        }
        catch (SystemException e) when (e is IOException or UnauthorizedAccessException)
        {
            StatusMessage = "The file could not be written: " + e.Message;
            return;
        }

        StatusMessage = "Exported to " + Path.GetFileName(path) + ".";
    }

    /// <summary>Import Release: reads a bundle, imports its suite and template files as drafts and lists what must still be published.</summary>
    [RelayCommand]
    private async Task ImportReleaseAsync()
    {
        if (PickOpenPath is null) return;
        var path = await PickOpenPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(path);
        }
        catch (SystemException e) when (e is IOException or UnauthorizedAccessException)
        {
            StatusMessage = "The file could not be opened: " + e.Message;
            return;
        }

        var bundle = ReleaseBundle.Read(bytes);
        if (!bundle.Ok)
        {
            ClearBundle();
            StatusMessage = "Nothing was imported. " + string.Join(" ", bundle.Errors.Take(3));
            return;
        }

        BundleImportResult? result = null;
        if (!Run(() => result = ReleaseBundle.Import(bundle), "The bundle could not be imported.")) return;
        _openBundle = bundle;
        BundleLines.Clear();
        foreach (var line in result!.Lines) BundleLines.Add(line);
        BundleTitle = bundle.Name;
        RefreshBundle();
        StatusMessage = CanCreateFromBundle
            ? $"Every item of '{bundle.Name}' is already published here. Create the release from the bundle."
            : result.ImportedDrafts > 0
                ? $"Imported {result.ImportedDrafts} draft(s). Publish them, then check again."
                : "Nothing new was imported. See the list for what is still needed.";
    }

    /// <summary>Check Again: re-reads where each modality of the open bundle stands (after publishing the imported drafts).</summary>
    [RelayCommand]
    private void CheckBundle()
    {
        RefreshBundle();
        StatusMessage = CanCreateFromBundle ? "Every item is published. Create the release from the bundle." : "Some items still have to be published.";
    }

    /// <summary>Create Release From Bundle: makes a draft release from the bundle's published versions, matched by content hash.</summary>
    [RelayCommand]
    private void CreateReleaseFromBundle()
    {
        if (_openBundle is not { } bundle) return;
        RefreshBundle();
        if (!CanCreateFromBundle)
        {
            StatusMessage = "Not every item has a published version with the bundle's content hash yet.";
            return;
        }

        Release? created = null;
        if (!Run(() => created = ReleaseBundle.CreateRelease(bundle), "The release could not be created from the bundle.")) return;
        // The bundle is used up: closing it keeps a second click from making a second draft release.
        ClearBundle();
        Reselect(created!.Id);
        StatusMessage = $"Created the draft '{created.Name}' from the bundle.";
    }

    private void ClearBundle()
    {
        _openBundle = null;
        BundleItems.Clear();
        BundleLines.Clear();
        BundleTitle = string.Empty;
        OnPropertyChanged(nameof(CanCreateFromBundle));
    }

    private void RefreshBundle()
    {
        BundleItems.Clear();
        if (_openBundle is { } bundle)
            foreach (var status in ReleaseBundle.Status(bundle)) BundleItems.Add(status);
        OnPropertyChanged(nameof(CanCreateFromBundle));
    }
}
