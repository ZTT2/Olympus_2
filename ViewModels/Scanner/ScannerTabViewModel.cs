using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Geometry.Scanner;

namespace Olympus_2.ViewModels.Scanner;

/// <summary>
/// The Sim Rad page's Scanner tab (D258): a modality worklist like a department's, and Start exam, which opens the scanner console for
/// the chosen exam in its own window (full screen with F11). Practice patients today; Sim Med orders join the worklist in a later stage.
/// Child view model of the Simulation page (D52): no reference to it.
/// </summary>
public sealed partial class ScannerTabViewModel : ViewModelBase, IDisposable
{
    public const string Lead = "Position the patient, take the topogram and plan the scan, like at a real scanner.";

    public ScannerTabViewModel() => SelectedExam = Worklist[0];

    /// <summary>The worklist: practice patients of different sizes, each with a study.</summary>
    public IReadOnlyList<ScannerExam> Worklist { get; } = new[]
    {
        new ScannerExam("PRACTICE^ADULT^MALE", "PR-1001", false, 45, 178, 82, "CT head without contrast", BodyRegion.Head, "Routine", "Practice"),
        new ScannerExam("PRACTICE^ADULT^FEMALE", "PR-1002", true, 38, 165, 63, "CT chest", BodyRegion.Chest, "Routine", "Practice"),
        new ScannerExam("PRACTICE^LARGE", "PR-1003", false, 52, 175, 135, "CT abdomen and pelvis", BodyRegion.Abdomen, "Urgent", "Practice"),
        new ScannerExam("PRACTICE^SMALL", "PR-1004", true, 71, 152, 46, "CT abdomen and pelvis", BodyRegion.Abdomen, "Routine", "Practice"),
        new ScannerExam("PRACTICE^CHILD", "PR-1005", false, 10, 140, 34, "CT head without contrast", BodyRegion.Head, "STAT", "Practice"),
    };

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartExamCommand))]
    private ScannerExam? _selectedExam;

    /// <summary>
    /// Where a console's topogram gets its body (D260): the exam patient's whole-body phantom, the male one for a man (D261), downloaded
    /// with Sim Rad's real phantoms (starts the download and gives null while it is not here). Tests replace it.
    /// </summary>
    public Func<ScannerExam, System.Threading.CancellationToken, Olympus.Simulation.Phantoms.Voxel.CtVoxelVolume?> PhantomSource { get; set; } =
        (exam, _) => Olympus_2.Services.SimRad.SimRadVoxelPhantoms.ForApp().LoadOrStartDownload(exam.Female
            ? Olympus_2.Services.SimRad.SimRadVoxelPhantoms.Person : Olympus_2.Services.SimRad.SimRadVoxelPhantoms.Man);

    /// <summary>Asks the view to show a console window for the exam (the view owns the windows, D37).</summary>
    public event EventHandler<ScannerConsoleViewModel>? ConsoleRequested;

    /// <summary>Asks the view to close every console window (the page is leaving).</summary>
    public event EventHandler? ConsolesCloseRequested;

    /// <summary>The practice's CT dose notification levels (D240, D242), read when a console shows a plan. Tests replace it.</summary>
    public Func<IReadOnlyList<double>> CtNotificationLevels { get; set; } =
        () => Olympus_2.Models.Dosimetry.DoseNotificationLevels.GetAll()[Olympus_2.Models.Dosimetry.DoseReport.Ct];

    private bool CanStartExam() => SelectedExam is not null;

    /// <summary>Opens the scanner console for the selected exam.</summary>
    [RelayCommand(CanExecute = nameof(CanStartExam))]
    private void StartExam()
    {
        if (SelectedExam is not { } exam) return;
        ConsoleRequested?.Invoke(this, new ScannerConsoleViewModel(exam, phantom: ct => PhantomSource(exam, ct))
        {
            CtNotificationLevels = CtNotificationLevels,
        });
    }

    public void Dispose() => ConsolesCloseRequested?.Invoke(this, EventArgs.Empty);
}
