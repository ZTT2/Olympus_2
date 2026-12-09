using System;
using System.Linq;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Fluoro;
using Olympus.PhantomQa.Us;

namespace Olympus_2.Models.Testing.Suites;

// The planar phantom analyses' fill: fluoroscopy test pattern images and ultrasound phantom images.
public static partial class PhantomReadingMap
{
    /// <summary>The fluoroscopy suites' image quality tables (page, table) a fluoroscopy image fills.</summary>
    public static readonly (string Page, string Table) FluoroHighContrastTable = ("imageQuality", "highContrast"),
        FluoroLowContrastTable = ("imageQuality", "lowContrast");

    /// <summary>The ultrasound suite's transducer tests (row n is transducer n) and the inventory whose model names the row.</summary>
    public static readonly (string Page, string Table) UltrasoundEvalTable = ("transducers", "eval"), UltrasoundInventoryTable = ("transducers", "inventory");

    private sealed partial class Planner
    {
        /// <summary>
        /// A fluoroscopy image fills an image quality row once its pattern is confirmed by eye: the finest mesh fills a high-contrast row,
        /// the smallest low-contrast target (and its contrast) a low-contrast row, each with the header's kVp and tube current. The row is
        /// the one already holding this kVp with that reading empty, else the first with neither. The uniformity and field size have no
        /// place on these pages.
        /// </summary>
        public void Fluoro(PhantomFillSource s)
        {
            double? R(string key) => s.Readings.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            double? kvp = R(PhantomReadings.Kvp), ma = R(FluoroAnalyzer.TubeCurrentReading);
            var high = Table(FluoroHighContrastTable);
            var low = Table(FluoroLowContrastTable);
            if (high is null && low is null)
            {
                Notes.Add($"{s.Name}: this suite has no image quality tables that analysis fills.");
                return;
            }
            bool confirmed = false;
            if (high is { } h && s.Confirmed.TryGetValue(FluoroAnalyzer.MeshTest, out var mesh))
            {
                confirmed = true;
                if (PatternRow(h, "mesh", mesh, kvp) is { } row)
                {
                    Technique(s, h, row, kvp, ma);
                    Add(s, h, row, "mesh", mesh, "0.##", "Finest mesh, confirmed by eye");
                }
                else Notes.Add($"{s.Name}: every row of {h.Table.Label ?? h.Table.Id} already holds a mesh reading.");
            }
            if (low is { } l && s.Confirmed.TryGetValue(FluoroAnalyzer.LowContrastTargetTest, out var target))
            {
                confirmed = true;
                if (PatternRow(l, "target", target, kvp) is { } row)
                {
                    Technique(s, l, row, kvp, ma);
                    Add(s, l, row, "target", target, "0.##", "Smallest target, confirmed by eye");
                    if (s.Confirmed.TryGetValue(FluoroAnalyzer.LowContrastLevelTest, out var contrast))
                        Add(s, l, row, "contrast", contrast, "0.##", "Target contrast, confirmed by eye");
                }
                else Notes.Add($"{s.Name}: every row of {l.Table.Label ?? l.Table.Id} already holds a target reading.");
            }
            if (!confirmed)
                Notes.Add($"{s.Name}: confirm the finest mesh or the smallest low-contrast target by eye in the viewer's QA tab, then fill again.");
        }

        /// <summary>The header's kVp and tube current on a fluoroscopy row (the current in µA where the column counts µA, the mini C-arm).</summary>
        private void Technique(PhantomFillSource s, (SuitePage Page, PageTable Table) t, int row, double? kvp, double? ma)
        {
            Add(s, t, row, "kvp", kvp, "0.#", "kVp (header)");
            if (ma is not { } current) return;
            bool micro = t.Table.Columns.FirstOrDefault(c => c.Id == "cur")?.Unit is "µA" or "uA";
            Add(s, t, row, "cur", micro ? current * 1000 : current, micro ? "0" : "0.##", micro ? "Tube current (header, in µA)" : "Tube current (header)");
        }

        /// <summary>
        /// The row of a fluoroscopy table for a reading of <paramref name="value"/> in <paramref name="column"/>: one already holding it at this
        /// kVp (filled before), else one holding this kVp with the reading empty, else the first with neither the reading nor a kVp.
        /// </summary>
        private int? PatternRow((SuitePage Page, PageTable Table) t, string column, double value, double? kvp)
        {
            int rows = t.Table.Rows.Labels?.Count ?? 0;
            bool AtKvp(int r) => kvp is { } k && Same(stored(t.Page.Id, t.Table.Id, "kvp", r), k);
            for (int r = 1; r <= rows; r++)
                if (Same(stored(t.Page.Id, t.Table.Id, column, r), value) && (kvp is null || AtKvp(r))) return r;
            for (int r = 1; r <= rows; r++)
                if (Empty(t, r, column) && AtKvp(r)) return r;
            for (int r = 1; r <= rows; r++)
                if (Empty(t, r, column) && Empty(t, r, "kvp")) return r;
            return null;
        }

        /// <summary>
        /// An ultrasound image fills its transducer's row of the transducer tests: the depth of penetration, the pin distances with their
        /// nominal values (not over a target typed for other pins), and the ring-down depth and cyst diameters once confirmed by eye. The
        /// row is the transducer whose model the series' name or description names, else the first row with none of these readings.
        /// </summary>
        public void Ultrasound(PhantomFillSource s)
        {
            double? R(string key) => s.Readings.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            if (Table(UltrasoundEvalTable) is not { } eval)
            {
                Notes.Add($"{s.Name}: this suite has no transducer tests that analysis fills.");
                return;
            }
            double? dop = R(UltrasoundAnalyzer.PenetrationReading);
            if (TransducerRow(s, eval, dop) is not { } found)
            {
                Notes.Add($"{s.Name}: every transducer row already holds these readings.");
                return;
            }
            var (row, matched) = found;
            if (!matched)
                Notes.Add($"{s.Name}: no transducer model on the Transducers page is named in this series, so it fills row {row}: check it is the right transducer.");
            Length(s, eval, row, "dop", dop, "Depth of penetration");
            Distance(s, eval, row, "horizT", "horizM", R(UltrasoundAnalyzer.HorizontalTargetReading), R(UltrasoundAnalyzer.HorizontalReading), "Horizontal");
            Distance(s, eval, row, "vertT", "vertM", R(UltrasoundAnalyzer.VerticalTargetReading), R(UltrasoundAnalyzer.VerticalReading), "Vertical");
            foreach (var (test, column, what) in new[]
                     {
                         (UltrasoundAnalyzer.RingDownTest, "ringDown", "Ring-down depth, confirmed by eye"),
                         (UltrasoundAnalyzer.CystAxialTest, "axial", "Cyst diameter top to bottom, confirmed by eye"),
                         (UltrasoundAnalyzer.CystLateralTest, "lateral", "Cyst diameter side to side, confirmed by eye"),
                     })
                if (s.Confirmed.TryGetValue(test, out var mm)) Length(s, eval, row, column, mm, what);
        }

        /// <summary>The transducer row: the inventory row whose model the series names, else the row already holding this depth, else the first empty one.</summary>
        private (int Row, bool Matched)? TransducerRow(PhantomFillSource s, (SuitePage Page, PageTable Table) eval, double? dopMm)
        {
            int rows = eval.Table.Rows.Labels?.Count ?? 0;
            string text = Squash($"{s.Name} {s.Description}");
            if (Table(UltrasoundInventoryTable) is { } inventory)
                for (int r = 1; r <= rows; r++)
                    if (Squash(stored(inventory.Page.Id, inventory.Table.Id, "model", r)) is { Length: >= 2 } model && text.Contains(model, StringComparison.Ordinal))
                        return (r, true);
            if (dopMm is { } d)
                for (int r = 1; r <= rows; r++)
                    if (Same(stored(eval.Page.Id, eval.Table.Id, "dop", r), InUnit(eval, "dop", d))) return (r, false);
            for (int r = 1; r <= rows; r++)
                if (new[] { "dop", "horizM", "vertM", "ringDown", "axial", "lateral" }.All(c => Empty(eval, r, c))) return (r, false);
            return null;
        }

        /// <summary>A pin distance and its nominal value, unless the row's target was typed for other pins (then a note).</summary>
        private void Distance(PhantomFillSource s, (SuitePage Page, PageTable Table) t, int row, string targetColumn, string measuredColumn,
            double? targetMm, double? measuredMm, string direction)
        {
            if (targetMm is not { } target || measuredMm is not { } measured) return;
            var typed = stored(t.Page.Id, t.Table.Id, targetColumn, row);
            if (!string.IsNullOrWhiteSpace(typed) && !Same(typed, InUnit(t, targetColumn, target)))
            {
                Notes.Add($"{s.Name}: the {direction.ToLowerInvariant()} target on row {row} is {typed}, but the analysis measured pins {InUnit(t, targetColumn, target):0.#} {t.Table.Columns.First(c => c.Id == targetColumn).Unit} apart: left as typed.");
                return;
            }
            Length(s, t, row, targetColumn, target, $"{direction} pin distance, nominal");
            Length(s, t, row, measuredColumn, measured, $"{direction} pin distance, measured");
        }

        /// <summary>A length (mm) in its column's unit: cm or mm.</summary>
        private void Length(PhantomFillSource s, (SuitePage Page, PageTable Table) t, int row, string column, double? mm, string what)
        {
            if (mm is not { } v) return;
            bool cm = Unit(t, column) == "cm";
            Add(s, t, row, column, InUnit(t, column, v), cm ? "0.0#" : "0.#", what);
        }

        private static string? Unit((SuitePage Page, PageTable Table) t, string column) => t.Table.Columns.FirstOrDefault(c => c.Id == column)?.Unit;

        private static double InUnit((SuitePage Page, PageTable Table) t, string column, double mm) => Unit(t, column) == "cm" ? mm / 10 : mm;
    }
}
