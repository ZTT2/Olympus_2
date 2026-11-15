using System.Globalization;
using System.IO;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// A row of the study screen's Reconstructions list (step 6.7): one immutable reconstruction (simulated) with its default star, how it was
/// made, and whether its DICOM folder is on this computer. Read off the UI thread (the folder check touches the disk).
/// </summary>
public sealed record ReconstructionRow(int Id, string Uid, string Name, bool IsDefault, string Folder, bool HasFiles, string ParametersJson,
    string CreatedText)
{
    /// <summary>A row of <paramref name="reconstruction"/> with its folder in <paramref name="store"/>.</summary>
    public static ReconstructionRow From(SimulationReconstruction reconstruction, SimulationStore store)
    {
        var folder = store.ReconstructionFolder(reconstruction.Uid);
        return new ReconstructionRow(reconstruction.Id, reconstruction.Uid, reconstruction.Name, reconstruction.IsDefault, folder, Directory.Exists(folder),
            reconstruction.ParametersJson, reconstruction.CreatedAt.ToLocalTime().ToString("d MMM yyyy HH:mm", CultureInfo.CurrentCulture));
    }

    /// <summary>The row's second line: how it was made ("FBP Standard · 512² · 250 mm field · 5 mm every 5 mm") once <see cref="Settings"/> is known.</summary>
    public string Detail { get; init; } = string.Empty;

    /// <summary>How the reconstruction was made (its stored parameters over the study's set-up).</summary>
    public ReconstructionSettings? Settings { get; init; }

    /// <summary>"Default", "Files missing", or nothing.</summary>
    public string StatusText => !HasFiles ? "Files missing" : IsDefault ? "Default" : string.Empty;

    public bool HasStatus => StatusText.Length > 0;

    /// <summary>What a screen reader hears for the row: the name, the default star and a missing folder.</summary>
    public string AccessibleName => Name + (IsDefault ? ", default" : string.Empty) + (HasFiles ? string.Empty : ", files missing");
}
