using Olympus.PhantomQa;
using Olympus.PhantomQa.Mr;

namespace Olympus_2.Models.Testing.Suites;

// The MR distortion map's fill (B4.05): a 3D grid phantom's distortion per DSV into the MRI suite's MR Simulation page.
public static partial class PhantomReadingMap
{
    /// <summary>The MRI suite's MR Simulation tables (page, table).</summary>
    public static readonly (string Page, string Table) MrSimDsvTable = ("mrSim", "dsv"), MrSimAcquisitionTable = ("mrSim", "acquisition"),
        MrSimTestedTable = ("mrSim", "tested");

    private sealed partial class Planner
    {
        /// <summary>
        /// A distortion map fills the MR Simulation page: DSV n's diameter, point count, maximum and mean into row n, the grid spacing and
        /// the vendor's distortion correction (when known) into the acquisition row, and marks the phantom scanned, so the test applies.
        /// </summary>
        public void Distortion(PhantomFillSource s)
        {
            double? R(string key) => s.Readings.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            if (Table(MrSimDsvTable) is not { } dsv)
            {
                Notes.Add($"{s.Name}: this suite has no MR Simulation page for the distortion map.");
                return;
            }
            int rows = dsv.Table.Rows.Labels?.Count ?? 0, filled = 0;
            for (int n = 1; n <= System.Math.Min(3, rows); n++)
            {
                if (R(MrDistortionAnalyzer.DsvReading(n, "diameter")) is not { } diameter) continue;
                Add(s, dsv, n, "diameter", diameter, "0", "DSV diameter");
                Add(s, dsv, n, "points", R(MrDistortionAnalyzer.DsvReading(n, "points")), "0", "Grid points within the DSV");
                Add(s, dsv, n, "maxMm", R(MrDistortionAnalyzer.DsvReading(n, "max")), "0.00", "Max distortion");
                Add(s, dsv, n, "meanMm", R(MrDistortionAnalyzer.DsvReading(n, "mean")), "0.00", "Mean distortion");
                filled++;
            }
            if (Table(MrSimAcquisitionTable) is { } acquisition)
            {
                Add(s, acquisition, 1, "spacing", R(MrDistortionAnalyzer.SpacingReading), "0.#", "Grid spacing");
                if (R(MrDistortionAnalyzer.CorrectionReading) is { } c && (DistortionCorrection)(int)c is var correction && correction != DistortionCorrection.Unknown)
                    AddText(s, acquisition, 1, "correction", MrDistortionAnalyzer.CorrectionText(correction), "Vendor distortion correction");
            }
            if (filled > 0 && Table(MrSimTestedTable) is { } tested && Effective(tested, 1, "performed") != "Yes")
                AddText(s, tested, 1, "performed", "Yes", "3D grid phantom scanned");
        }
    }
}
