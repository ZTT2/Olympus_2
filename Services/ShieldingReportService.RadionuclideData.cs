using System.Linq;

namespace Olympus_2.Services;

public static partial class ShieldingReportService
{
    /// <summary>
    /// The line an NM design's report carries when a source uses a nuclide whose values the tolerant radionuclide-data.json
    /// reader changed (A14-22): "Radionuclide data file applied from &lt;date&gt;; values from it: &lt;list&gt;". Null otherwise.
    /// </summary>
    internal static string? RadionuclideDataNote(ShieldingReportData data) =>
        data.Design.IsNm && data.Floorplan is { } plan
            ? RadionuclideDataService.AppliedNoteFor(plan.Sources.Select(s => s.Nuclide))
            : null;
}
