using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.Data;

namespace Olympus_2.ViewModels.Scanner;

/// <summary>
/// The Scanner page (sidebar Education and training › Scanner, D258): a modality worklist like a department's, and Start exam, which
/// opens the scanner console for the chosen exam in its own window (full screen with F11). Practice patients today; Sim Med orders
/// join the worklist in a later stage.
/// </summary>
public sealed partial class ScannerViewModel : PageViewModel, IDisposable
{
    public const string Lead = "Position the patient, take the topogram and plan the scan, like at a real scanner.";

    public ScannerViewModel()
    {
        PageName = ApplicationPageNames.Scanner;
        SelectedExam = Worklist[0];
    }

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

    /// <summary>Asks the view to show a console window for the exam (the view owns the windows, D37).</summary>
    public event EventHandler<ScannerConsoleViewModel>? ConsoleRequested;

    /// <summary>Asks the view to close every console window (the page is leaving).</summary>
    public event EventHandler? ConsolesCloseRequested;

    private bool CanStartExam() => SelectedExam is not null;

    /// <summary>Opens the scanner console for the selected exam.</summary>
    [RelayCommand(CanExecute = nameof(CanStartExam))]
    private void StartExam()
    {
        if (SelectedExam is not { } exam) return;
        ConsoleRequested?.Invoke(this, new ScannerConsoleViewModel(exam));
    }

    public void Dispose() => ConsolesCloseRequested?.Invoke(this, EventArgs.Empty);
}
