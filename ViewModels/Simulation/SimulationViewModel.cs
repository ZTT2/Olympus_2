using System;
using System.Globalization;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Views.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The Simulation page (PHYSICS TOOLS; physicists and administrators): the Studies, Phantoms and Simulated Units tabs,
/// and the full-width study screen that Open leads to and Back to Studies leaves. The Studies tab is its own child view
/// model (<see cref="StudiesTab"/>); the page owns the dialog host (New Study) and the study screen.
/// </summary>
public sealed partial class SimulationViewModel : PageViewModel, IDisposable
{
    public const int StudiesTab = 0;
    public const int PhantomsTab = 1;
    public const int UnitsTab = 2;
    public const int ScannerTab = 3;

    /// <summary>The page header's lead (plan §3.1).</summary>
    public const string Lead = "Synthetic phantoms and simulated imaging. Not clinical data.";

    public SimulationViewModel()
    {
        PageName = ApplicationPageNames.Simulation;
        Dialog = new DialogManager();
        Dialog.Register<NewStudyView, NewStudyViewModel>();
        Dialog.Register<GeneratorParametersView, GeneratorParametersViewModel>();
        Dialog.Register<EditSimulatedUnitView, EditSimulatedUnitViewModel>();
        Dialog.Register<ReconstructView, ReconstructViewModel>();
        Dialog.Register<AcquireSeriesView, AcquireSeriesViewModel>();
        Studies = new StudiesTabViewModel(Open, NewStudy, NotifyUser, Dialog, OpenAndRun);
        Phantoms = new PhantomsTabViewModel(NotifyUser, Dialog);
        Units = new SimulatedUnitsTabViewModel(NewStudy, NotifyUser, Dialog);
        Scanner = new Olympus_2.ViewModels.Scanner.ScannerTabViewModel { ClinicalProtocolSource = Olympus_2.ViewModels.Scanner.ScannerTabViewModel.ReadClinicalProtocols };
    }

    [ObservableProperty] private ToastManager _toast = new();

    protected override ToastManager? Toasts => Toast;

    /// <summary>The page's dialogs (New Study, Delete).</summary>
    public DialogManager Dialog { get; }

    /// <summary>The tab shown: Studies (the default), Phantoms or Simulated Units.</summary>
    [ObservableProperty] private int _selectedTab = StudiesTab;

    /// <summary>The Studies tab: the list, its preview pane and its storage footer.</summary>
    public StudiesTabViewModel Studies { get; }

    /// <summary>The Phantoms tab: built-in and your own synthetic phantoms, Edit a Copy and the generator parameters form.</summary>
    public PhantomsTabViewModel Phantoms { get; }

    /// <summary>The Simulated Units tab: built-in and your own simulated units and the Edit Simulated Unit dialog.</summary>
    public SimulatedUnitsTabViewModel Units { get; }

    /// <summary>The Scanner tab: the worklist and Start exam, which opens the scanner console (D258).</summary>
    public Olympus_2.ViewModels.Scanner.ScannerTabViewModel Scanner { get; }

    /// <summary>The study on screen, or null while the tabs are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStudyOpen))]
    private StudyScreenViewModel? _openStudy;

    public bool IsStudyOpen => OpenStudy is not null;

    /// <summary>Opens a study full width (from the Studies tab, the study browser or after New Study).</summary>
    public void Open(int studyId)
    {
        CloseStudy();
        var study = new StudyScreenViewModel(studyId, NotifyUser, dialog: Dialog);
        study.BackRequested += OnBackRequested;
        study.OpenStudyRequested += OnOpenStudyRequested;
        OpenStudy = study;
    }

    /// <summary>The Studies tab's ⋯ Reconstruct… and Export DICOM…: the study opens and, once read, its own command runs.</summary>
    public void OpenAndRun(int studyId, StudyScreenAction action)
    {
        Open(studyId);
        if (OpenStudy is { } study) RunTask = RunWhenLoadedAsync(study, action);
    }

    /// <summary>The command <see cref="OpenAndRun"/> runs once the study is read (tests await it).</summary>
    public Task RunTask { get; private set; } = Task.CompletedTask;

    // Observed: whatever goes wrong is logged and told (TryAsync), never an unobserved task.
    private Task RunWhenLoadedAsync(StudyScreenViewModel study, StudyScreenAction action) => TryAsync("Simulation", async () =>
    {
        await study.LoadTask;
        if (!ReferenceEquals(study, OpenStudy)) return;
        System.Windows.Input.ICommand command = action == StudyScreenAction.Reconstruct ? study.ReconstructCommand : study.ExportDicomCommand;
        if (command.CanExecute(null)) command.Execute(null);
        else NotifyUser("Simulation", action == StudyScreenAction.Reconstruct
            ? study.ReconstructUnavailableReason ?? "Reconstruct… is not available for this study."
            : "The default reconstruction's files are not on this computer.", false);
    }, failure: "Could not run that for the study.");

    /// <summary>New Study (the Studies tab's Primary, Ctrl+N): the dialog; Create opens the new Draft study.</summary>
    public void NewStudy()
    {
        var dialog = new NewStudyViewModel(Dialog);
        Dialog.CreateDialog(dialog)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                if (dialog.CreatedStudyId is not { } id) return;
                Studies.Reload();
                Studies.Select(id);
                Open(id);
            })
            .Show();
    }

    /// <summary>Ctrl+1 to Ctrl+4: a tab (from a study, back to the tabs first).</summary>
    [RelayCommand]
    private void ShowTab(string? index)
    {
        if (!int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tab) || tab < StudiesTab || tab > ScannerTab) return;
        if (IsStudyOpen) BackToStudies();
        SelectedTab = tab;
    }

    /// <summary>Ctrl+N: the header's Primary for the tab shown (SRD-01; not while a study is on screen).</summary>
    [RelayCommand]
    private void NewFromKeys()
    {
        if (IsStudyOpen || HeaderPrimaryCommand is not { } command || !command.CanExecute(null)) return;
        command.Execute(null);
    }

    /// <summary>F5: reads the study on screen again, or the tab shown.</summary>
    [RelayCommand]
    private void Refresh()
    {
        if (OpenStudy is { } study)
        {
            _ = study.Load();
            return;
        }
        switch (SelectedTab)
        {
            case PhantomsTab: Phantoms.Reload(); break;
            case UnitsTab: Units.Reload(); break;
            default: Studies.Reload(); break;
        }
    }

    /// <summary>Enter on the page: opens the study selected on the Studies tab (nothing on the other tabs).</summary>
    [RelayCommand]
    private void OpenSelected()
    {
        if (IsStudyOpen || SelectedTab != StudiesTab || !Studies.OpenCommand.CanExecute(null)) return;
        Studies.OpenCommand.Execute(null);
    }

    private void OnBackRequested(object? sender, EventArgs e) => BackToStudies();

    private void OnOpenStudyRequested(object? sender, int studyId) => Open(studyId);

    /// <summary>Leaves the study screen for the Studies tab, with the study that was open selected.</summary>
    private void BackToStudies()
    {
        var id = OpenStudy?.StudyId;
        CloseStudy();
        SelectedTab = StudiesTab;
        Studies.Reload();
        if (id is { } shown) Studies.Select(shown);
    }

    private void CloseStudy()
    {
        if (OpenStudy is not { } study) return;
        study.BackRequested -= OnBackRequested;
        study.OpenStudyRequested -= OnOpenStudyRequested;
        OpenStudy = null;
        study.Dispose();
    }

    /// <summary>The page is left (pages are disposed on navigation): the open study, its viewer and the Studies tab's preview go with it.</summary>
    public void Dispose()
    {
        CloseStudy();
        Scanner.Dispose();
        Studies.Dispose();
        Phantoms.Dispose();
    }
}
