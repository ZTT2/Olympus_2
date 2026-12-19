using System;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;

namespace Olympus_2.Models.Testing.Suites;

// The spectral insert analysis's fill (B4.01): a multi-energy phantom's inserts into the CT suite's Spectral CT tables.
public static partial class PhantomReadingMap
{
    /// <summary>The CT suite's spectral tables (page, table): a VMI, an iodine map and an effective-Z map fill one each.</summary>
    public static readonly (string Page, string Table) SpectralVmiTable = ("spectral", "vmi"), SpectralIodineTable = ("spectral", "iodine"),
        SpectralZeffTable = ("spectral", "zeff"), SpectralTestedTable = ("spectral", "tested");

    private sealed partial class Planner
    {
        /// <summary>
        /// A spectral insert analysis fills its map kind's table: insert n's mean into row n's measured column (the analysis and the rows
        /// both number the inserts clockwise from 12 o'clock, inner ring first), and a VMI's keV into each filled row's energy; the image is marked tested, so its test applies.
        /// </summary>
        public void Spectral(PhantomFillSource s)
        {
            double? R(string key) => s.Readings.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            var kind = (SpectralMapKind)(int)(R(SpectralInsertAnalyzer.KindReading) ?? 0);
            var id = kind switch
            {
                SpectralMapKind.Iodine => SpectralIodineTable,
                SpectralMapKind.EffectiveZ => SpectralZeffTable,
                _ => SpectralVmiTable,
            };
            if (Table(id) is not { } t)
            {
                Notes.Add($"{s.Name}: this suite has no spectral CT table that analysis fills.");
                return;
            }
            int count = (int)(R(SpectralInsertAnalyzer.CountReading) ?? 0), rows = t.Table.Rows.Labels?.Count ?? 0;
            string format = kind == SpectralMapKind.Monoenergetic ? "0.0" : "0.00";
            for (int i = 1; i <= Math.Min(count, rows); i++)
            {
                Add(s, t, i, "meas", R(PhantomReadings.Mean(SpectralInsertAnalyzer.InsertRoi(i))), format, $"Insert {i} mean");
                if (kind == SpectralMapKind.Monoenergetic) Add(s, t, i, "kev", R(SpectralInsertAnalyzer.KevReading), "0.#", "Energy of the VMI");
            }
            // the test applies once its image is marked tested: rows 1–3 are the VMI, the iodine map and the effective-Z map
            if (count > 0 && Table(SpectralTestedTable) is { } tested && Effective(tested, (int)kind + 1, "performed") != "Yes")
                AddText(s, tested, (int)kind + 1, "performed", "Yes", "Image tested");
            if (count > rows) Notes.Add($"{s.Name}: {count} inserts found, {t.Table.Label ?? t.Table.Id} has {rows} rows.");
        }
    }
}
