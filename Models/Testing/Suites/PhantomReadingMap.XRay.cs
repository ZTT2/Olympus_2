using System.Collections.Generic;
using System.Linq;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Xray;
using Olympus.Simulation.Criteria;

namespace Olympus_2.Models.Testing.Suites;

// The X-ray analyses of the phantom reading fill: the ACR digital mammography phantom and the detector flat field.
public static partial class PhantomReadingMap
{
    /// <summary>
    /// The mammography suite's (page, table) ids the ACR digital mammography phantom fills: the SNR and CNR measurements (row
    /// <see cref="CurrentRow"/>), the phantom scores (Hologic; GE's 2D and 3D tables), and the radiography suite's flat-field uniformity
    /// table (<c>qap.uniformity</c>, one row per bucky) and the Siemens mammography layer's detector uniformity table, which the flat-field
    /// analysis fills.
    /// </summary>
    public static readonly (string Page, string Table) MammoSnrTable = ("snr", "meas"), MammoScoresTable = ("phantom", "scores"),
        GePhantom2dTable = ("gePhantom", "p2d"), GePhantom3dTable = ("gePhantom", "p3d"), FlatFieldTable = ("qap", "uniformity"),
        SiemensUniformityTable = ("sieUni", "roi");

    /// <summary>The SNR page's row the mammography analysis fills: this year's measurement.</summary>
    public const string CurrentRow = "Current";

    /// <summary>The X-ray analyzers this part maps.</summary>
    private static readonly HashSet<string> XRayAnalyzers = [AcrMammoAnalyzer.AnalyzerId, FlatFieldAnalyzer.AnalyzerId];

    /// <summary>The flat-field table's row of a detector family: "Wall bucky" for the wall bucky, else "Table bucky".</summary>
    public static string DetectorRowLabel(ProtocolFamily family) => family == ProtocolFamily.RadiographyWall ? "Wall bucky" : "Table bucky";

    private sealed partial class Planner
    {
        private static readonly string[] Scores = [AcrMammoAnalyzer.FibersTest, AcrMammoAnalyzer.SpecksTest, AcrMammoAnalyzer.MassesTest];

        /// <summary>Plans the X-ray analyses of <paramref name="sources"/>.</summary>
        public void XRay(IReadOnlyList<PhantomFillSource> sources)
        {
            var mammo = sources.Where(s => s.AnalyzerId == AcrMammoAnalyzer.AnalyzerId).ToList();
            foreach (var s in mammo) Mammo(s);
            if (mammo.Count > 0 && !mammo.Any(s => Scores.Any(s.Confirmed.ContainsKey))
                && (Table(MammoScoresTable) is not null || Table(GePhantom2dTable) is not null))
                Notes.Add("Fibers, speck groups and masses are scored by eye: confirm them in the viewer's QA tab to fill them, or enter them on the phantom page.");
            foreach (var s in sources.Where(s => s.AnalyzerId == FlatFieldAnalyzer.AnalyzerId)) FlatField(s);
        }

        private void Mammo(PhantomFillSource s)
        {
            double? R(string key) => s.Readings.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            bool tomo = R(AcrMammoAnalyzer.ImageCountReading) is > 1;

            // SNR and CNR: the background and disk ROIs on this year's row, with the technique from the header
            if (Table(MammoSnrTable) is { } snr)
            {
                if (RowOf(snr.Table, CurrentRow) is { } row)
                {
                    Add(s, snr, row, "kvp", R(PhantomReadings.Kvp), "0.##", "kVp (header)");
                    Add(s, snr, row, "mas", R(PhantomReadings.ExposureMas), "0.##", "mAs (header)");
                    Add(s, snr, row, "bgMean", R(PhantomReadings.Mean(AcrMammoAnalyzer.BackgroundRoi)), "0.0", "Background ROI mean");
                    Add(s, snr, row, "bgSd", R(PhantomReadings.Sd(AcrMammoAnalyzer.BackgroundRoi)), "0.00", "Background ROI SD");
                    Add(s, snr, row, "sigMean", R(PhantomReadings.Mean(AcrMammoAnalyzer.DiskRoi)), "0.0", "Disk ROI mean");
                    Add(s, snr, row, "sigSd", R(PhantomReadings.Sd(AcrMammoAnalyzer.DiskRoi)), "0.00", "Disk ROI SD");
                }
                else NoRow(s, snr, CurrentRow);
            }

            // the phantom scores, once confirmed by eye: the conventional (2D) row, or the tomosynthesis one for a series of planes
            ScoreRow(s, Table(MammoScoresTable), tomo ? "Tomosynthesis" : "Flat field conventional");
            ScoreRow(s, Table(tomo ? GePhantom3dTable : GePhantom2dTable), tomo ? "Planes" : "2D AOP standard");
        }

        private void ScoreRow(PhantomFillSource s, (SuitePage Page, PageTable Table)? table, string label)
        {
            if (table is not { } t) return;
            if (RowOf(t.Table, label) is not { } row)
            {
                NoRow(s, t, label);
                return;
            }
            double? C(string key) => s.Confirmed.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            if (!Scores.Any(s.Confirmed.ContainsKey)) return;
            Add(s, t, row, "kvp", s.Readings.TryGetValue(PhantomReadings.Kvp, out var kvp) ? kvp : null, "0.##", "kVp (header)");
            Add(s, t, row, "mas", s.Readings.TryGetValue(PhantomReadings.ExposureMas, out var mas) ? mas : null, "0.##", "mAs (header)");
            Add(s, t, row, "fibers", C(AcrMammoAnalyzer.FibersTest), "0.#", "Fibers, confirmed by eye");
            Add(s, t, row, "specks", C(AcrMammoAnalyzer.SpecksTest), "0.#", "Speck groups, confirmed by eye");
            Add(s, t, row, "masses", C(AcrMammoAnalyzer.MassesTest), "0.#", "Masses, confirmed by eye");
        }

        private void FlatField(PhantomFillSource s)
        {
            double? Mean(string roi) => s.Readings.TryGetValue(PhantomReadings.Mean(roi), out var v) && double.IsFinite(v) ? v : null;
            var places = FlatFieldAnalyzer.RoiPlaces;

            // radiography: the five ROI means on the bucky's row
            if (s.Family != ProtocolFamily.Mammography && Table(FlatFieldTable) is { } flat)
            {
                string label = DetectorRowLabel(s.Family);
                if (RowOf(flat.Table, label) is { } row)
                    foreach (var (column, place) in new[] { "c", "ul", "ur", "ll", "lr" }.Zip(places))
                        Add(s, flat, row, column, Mean(place.Id), "0.0", $"{place.Label} ROI mean");
                else NoRow(s, flat, label);
            }

            // the Siemens mammography layer: ROI 1–5 (the deviation from their mean does not depend on their order)
            if (Table(SiemensUniformityTable) is { } roi && (roi.Table.Rows.Labels?.Count ?? 0) >= places.Count)
                for (int i = 0; i < places.Count; i++)
                    Add(s, roi, i + 1, "mpv", Mean(places[i].Id), "0.0", $"{places[i].Label} ROI mean");
        }
    }
}
