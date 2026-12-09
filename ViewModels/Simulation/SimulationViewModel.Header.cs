using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The page header (SRD-01, standards S1): one Primary that follows the tab shown (New Study, New Phantom from Selected,
/// New Simulated Unit; the Scanner tab keeps its own Start Exam in its console), and the �<_ menu (Open Cache Folder).
/// Ctrl+N runs the same Primary.
/// </summary>
public sealed partial class SimulationViewModel
{
    /// <summary>The header Primary's label for the tab shown; null on the Scanner tab (no header Primary).</summary>
    public string? HeaderPrimaryText => SelectedTab switch
    {
        StudiesTab => "New Study",
        PhantomsTab => "New Phantom from Selected",
        UnitsTab => "New Simulated Unit",
        _ => null,
    };

    public LucideIconKind HeaderPrimaryIcon => SelectedTab == PhantomsTab ? LucideIconKind.Copy : LucideIconKind.Plus;

    public string? HeaderPrimaryTip => SelectedTab switch
    {
        StudiesTab => "Make a new simulated study",
        PhantomsTab => "Save a new phantom of your own, starting from the selected one",
        UnitsTab => "Make a simulated unit of your own, starting from the selected one",
        _ => null,
    };

    /// <summary>The header Primary's command for the tab shown; null hides the Primary (the Scanner tab).</summary>
    public ICommand? HeaderPrimaryCommand => SelectedTab switch
    {
        StudiesTab => Studies.NewStudyCommand,
        PhantomsTab => Phantoms.NewFromSelectedCommand,
        UnitsTab => Units.NewUnitCommand,
        _ => null,
    };

    partial void OnSelectedTabChanged(int value)
    {
        OnPropertyChanged(nameof(HeaderPrimaryText));
        OnPropertyChanged(nameof(HeaderPrimaryIcon));
        OnPropertyChanged(nameof(HeaderPrimaryTip));
        OnPropertyChanged(nameof(HeaderPrimaryCommand));
    }

    /// <summary>Ctrl+D (SRD-02): Duplicate the study, New Phantom from Selected, or New Simulated Unit from the selected one.</summary>
    [RelayCommand]
    private void DuplicateSelected()
    {
        ICommand? command = SelectedTab switch
        {
            StudiesTab => Studies.DuplicateSelectedCommand,
            PhantomsTab => Phantoms.NewFromSelectedCommand,
            UnitsTab => Units.NewUnitCommand,
            _ => null,
        };
        if (!IsStudyOpen && command?.CanExecute(null) == true) command.Execute(null);
    }

    /// <summary>The header's �<_ Open Cache Folder: the simulation cache in the file manager.</summary>
    [RelayCommand]
    private async Task OpenCacheFolder(Control? anchor)
    {
        if (!await LauncherService.OpenFolderAsync(anchor, SimulationStore.Default.CacheRoot))
            NotifyUser("Simulation", "Could not open the simulation cache folder.", false);
    }
}
