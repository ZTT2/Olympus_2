using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One row of the Standard Findings list: title, what it applies to, and whether it is retired.</summary>
public sealed record StandardFindingListRow(StandardFinding Entry)
{
    public string Title => Entry.Title;

    /// <summary>"CT · uniformity" / "Any modality · every test".</summary>
    public string AppliesTo =>
        $"{Entry.Modality ?? StandardFindingsViewModel.AnyModality} · {(string.IsNullOrWhiteSpace(Entry.TestPattern) ? "any test" : Entry.TestPattern)}";

    public bool IsRetired => !Entry.IsActive;
}

/// <summary>
/// The Standard Findings dialog (Resources page): the practice's standard findings (glossary) listed with a filter and Show retired,
/// and one entry edited beside the list. Add starts a new entry; Save stores it (<see cref="StandardFindings.Save"/>, physicists and
/// administrators); unticking Active retires it, so it stays in the list but is no longer offered in the testing dialog.
/// </summary>
public sealed partial class StandardFindingsViewModel : ViewModelBase
{
    public const string AnyModality = "Any modality";
    private const string What = "the standard findings";

    private readonly DialogManager? _dialog;
    private List<StandardFinding> _all = [];
    private int? _editingId;
    private bool _loadingFields;

    public StandardFindingsViewModel(DialogManager? dialog)
    {
        _dialog = dialog;
        StartNew();
        _ = Reload();
    }

    public BulkObservableCollection<StandardFindingListRow> Rows { get; } = new();

    public IReadOnlyList<string> ModalityOptions { get; } = new[] { AnyModality }.Concat(Modalities.All).ToArray();

    [ObservableProperty] private string? _filter;
    [ObservableProperty] private bool _showRetired;
    [ObservableProperty] private StandardFindingListRow? _selected;

    [ObservableProperty] private string? _editTitle;
    [ObservableProperty] private string? _editFinding;
    [ObservableProperty] private string? _editRecommendation;
    [ObservableProperty] private string _editModality = AnyModality;
    [ObservableProperty] private string? _editTestPattern;
    [ObservableProperty] private bool _editActive = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>No entry at all (with Show retired: none even retired).</summary>
    public bool HasNoEntries => _all.Count(Visible) == 0;

    /// <summary>There are entries, but the filter hides every one.</summary>
    public bool NoMatches => !HasNoEntries && Rows.Count == 0;

    public bool IsNew => _editingId is null;

    public string EditorTitle => IsNew ? "NEW STANDARD FINDING" : "EDIT STANDARD FINDING";

    partial void OnFilterChanged(string? value) => Apply();
    partial void OnShowRetiredChanged(bool value) => Apply();

    partial void OnSelectedChanged(StandardFindingListRow? value)
    {
        if (value is null) return;
        Load(value.Entry);
    }

    /// <summary>Reads every entry (retired ones too) and keeps the edited one selected.</summary>
    public Task Reload() => Loading.Run(What, () => StandardFindings.List(includeRetired: true), list =>
    {
        _all = list;
        Apply();
    });

    private bool Visible(StandardFinding e) => ShowRetired || e.IsActive;

    private void Apply()
    {
        var text = Filter?.Trim();
        var keep = _editingId;
        Rows.ReplaceAll(_all.Where(Visible)
            .Where(e => string.IsNullOrEmpty(text) || e.Title.ContainsText(text) || e.Finding.ContainsText(text)
                        || e.Recommendation.ContainsText(text) || e.TestPattern.ContainsText(text) || e.Modality.ContainsText(text))
            .Select(e => new StandardFindingListRow(e)));
        _loadingFields = true;
        Selected = keep is null ? null : Rows.FirstOrDefault(r => r.Entry.Id == keep);
        _loadingFields = false;
        OnPropertyChanged(nameof(HasNoEntries));
        OnPropertyChanged(nameof(NoMatches));
    }

    private void Load(StandardFinding entry)
    {
        if (_loadingFields && entry.Id == _editingId) return;
        _editingId = entry.Id;
        EditTitle = entry.Title;
        EditFinding = entry.Finding;
        EditRecommendation = entry.Recommendation;
        EditModality = entry.Modality ?? AnyModality;
        EditTestPattern = entry.TestPattern;
        EditActive = entry.IsActive;
        ValidationMessage = null;
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(EditorTitle));
    }

    private void StartNew()
    {
        _editingId = null;
        EditTitle = null;
        EditFinding = null;
        EditRecommendation = null;
        EditModality = AnyModality;
        EditTestPattern = null;
        EditActive = true;
        ValidationMessage = null;
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(EditorTitle));
    }

    /// <summary>Add: clears the selection and starts a new entry.</summary>
    [RelayCommand]
    private void Add()
    {
        Selected = null;
        StartNew();
    }

    /// <summary>Saves the edited entry (a new one is added) and selects it.</summary>
    [RelayCommand]
    private async Task Save()
    {
        ValidationMessage = null;
        var existing = _editingId is { } id ? _all.FirstOrDefault(e => e.Id == id) : null;
        var entry = (existing ?? new StandardFinding()) with
        {
            Title = EditTitle ?? string.Empty, Finding = EditFinding ?? string.Empty, Recommendation = EditRecommendation,
            Modality = EditModality == AnyModality ? null : EditModality, TestPattern = EditTestPattern, IsActive = EditActive
        };
        StandardFinding? saved = null;
        ValidationMessage = Attempt(() => saved = StandardFindings.Save(entry), "The standard finding could not be saved.");
        if (saved is null) return;
        _editingId = saved.Id;
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(EditorTitle));
        await Reload();
    }

    [RelayCommand]
    private void ClearFilter() => Filter = null;

    [RelayCommand]
    private void Close() => _dialog?.Close(this);
}
