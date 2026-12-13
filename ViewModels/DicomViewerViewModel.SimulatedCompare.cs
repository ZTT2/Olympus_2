using System.Collections.Generic;
using System.Threading.Tasks;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

// Study compare (SRD.18): two simulated studies side by side in a read-only hosted viewer, through the shared image compare (block #25).
public sealed partial class DicomViewerViewModel
{
    /// <summary>The window title of a study compare: "Compare · FBP − S3 · SIMULATED".</summary>
    public static string StudyCompareTitle(string current, string reference) => $"Compare · {current} − {reference} · SIMULATED";

    /// <summary>
    /// Shows two simulated studies for comparison (SRD.18): <paramref name="current"/> in the left pane and <paramref name="reference"/>
    /// in the right one of the 1 × 2 layout, slice, window/level and zoom linked, with the difference image (current − reference) in a
    /// third pane. Only for a read-only hosted viewer, as <see cref="OpenSimulatedAsync"/>.
    /// </summary>
    public async Task CompareSimulatedAsync(IReadOnlyList<string> current, IReadOnlyList<string> reference, string currentName, string referenceName)
    {
        Layout = 2;
        SyncSlices = SyncWindow = SyncZoom = true;
        await OpenSimulatedAsync(current, Panes[0]);
        if (StatusText == NoSimulatedImagesMessage) return;
        await OpenSimulatedAsync(reference, Panes[1]);
        if (StatusText == NoSimulatedImagesMessage) return;
        ActivePane = Panes[0];
        HostTitle = StudyCompareTitle(currentName, referenceName);
        Compare.Mode = ImageCompareMode.Difference;
    }
}
