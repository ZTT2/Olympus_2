using System.Linq;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>What the Pipeline canvas (step 6.12c) reads from the study screen beyond its public state: where its stage previews come from.</summary>
public sealed partial class StudyScreenViewModel
{
    /// <summary>
    /// What the study's stage previews are made from (<see cref="SimulationThumbnails.StagePreviewAsync"/>): its phantom snapshot, and its
    /// default reconstruction's folder once one is here; null before the study has been read or when it is gone.
    /// </summary>
    internal StagePreviewSource? StagePreviewSource()
    {
        if (_disposed || IsMissing || _stored is not { } stored || string.IsNullOrEmpty(stored.Uid)) return null;
        var shown = Reconstructions.FirstOrDefault(r => r.IsDefault && r.HasFiles) ?? Reconstructions.FirstOrDefault(r => r.HasFiles);
        return new StagePreviewSource(stored.Uid, stored.PhantomSnapshotJson, shown?.Folder);
    }
}
