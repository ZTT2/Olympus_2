using System;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The Simulation page (PHYSICS TOOLS; physicists and administrators): the Studies, Phantoms and Simulated Units tabs,
/// and the full-width study screen that Open leads to and Back to Studies leaves. The tabs' contents are filled by later
/// steps (6.2, 6.3); the Studies tab lists the simulated studies so a study can be opened.
/// </summary>
public sealed partial class SimulationViewModel : PageViewModel, IDisposable
{
    public const int StudiesTab = 0;
    public const int PhantomsTab = 1;
    public const int UnitsTab = 2;

    /// <summary>The page header's lead (plan §3.1).</summary>
    public const string Lead = "Synthetic phantoms and simulated imaging. Not clinical data.";

    public SimulationViewModel()
    {
        PageName = ApplicationPageNames.Simulation;
        Studies.CollectionChanged += (_, _) => RaiseListState();
        Reload();
    }

    [ObservableProperty] private ToastManager _toast = new();

    protected override ToastManager? Toasts => Toast;

    /// <summary>The tab shown: Studies (the default), Phantoms or Simulated Units.</summary>
    [ObservableProperty] private int _selectedTab = StudiesTab;

    public BulkObservableCollection<StudyRow> Studies { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelectedStudy))]
    private StudyRow? _selectedStudy;

    public bool HasSelectedStudy => SelectedStudy is not null;

    /// <summary>No simulated study exists (the first-run state of step 6.2 replaces this placeholder).</summary>
    public bool HasNoStudies => Studies.Count == 0 && !Loading.IsLoading;

    public string StudySummary => Studies.Count == 1 ? "1 study" : string.Create(CultureInfo.CurrentCulture, $"{Studies.Count} studies");

    /// <summary>The study on screen, or null while the tabs are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStudyOpen))]
    private StudyScreenViewModel? _openStudy;

    public bool IsStudyOpen => OpenStudy is not null;

    private void RaiseListState()
    {
        OnPropertyChanged(nameof(HasNoStudies));
        OnPropertyChanged(nameof(StudySummary));
    }

    /// <summary>Reads the studies again (F5), keeping the selected one selected.</summary>
    [RelayCommand]
    private void Reload() =>
        _ = Loading.Run("simulated studies", () => SimulationManager.All().Select(StudyRow.From).ToList(), rows =>
        {
            var selected = SelectedStudy?.Id;
            Studies.ReplaceAll(rows);
            SelectedStudy = Studies.FirstOrDefault(r => r.Id == selected);
            RaiseListState();
        });

    /// <summary>Opens a study full width (Enter, double-click or Open); the tabs come back with Back to Studies.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedStudy))]
    private void Open(StudyRow? row = null)
    {
        row ??= SelectedStudy;
        if (row is null) return;
        CloseStudy();
        var study = new StudyScreenViewModel(row.Id, NotifyUser);
        study.BackRequested += OnBackRequested;
        OpenStudy = study;
    }

    /// <summary>Ctrl+1, Ctrl+2, Ctrl+3: a tab (from a study, back to the tabs first).</summary>
    [RelayCommand]
    private void ShowTab(string? index)
    {
        if (!int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tab) || tab < StudiesTab || tab > UnitsTab) return;
        if (IsStudyOpen) BackToStudies();
        SelectedTab = tab;
    }

    private void OnBackRequested(object? sender, EventArgs e) => BackToStudies();

    /// <summary>Leaves the study screen for the Studies tab, with the study that was open selected.</summary>
    private void BackToStudies()
    {
        var id = OpenStudy?.StudyId;
        CloseStudy();
        SelectedTab = StudiesTab;
        Reload();
        if (id is { } shown) SelectedStudy = Studies.FirstOrDefault(r => r.Id == shown) ?? SelectedStudy;
    }

    private void CloseStudy()
    {
        if (OpenStudy is not { } study) return;
        study.BackRequested -= OnBackRequested;
        OpenStudy = null;
        study.Dispose();
    }

    /// <summary>The page is left (pages are disposed on navigation): the open study and its viewer go with it.</summary>
    public void Dispose() => CloseStudy();
}
