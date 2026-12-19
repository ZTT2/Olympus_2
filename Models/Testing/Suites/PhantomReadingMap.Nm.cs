using System;
using System.Collections.Generic;
using System.Linq;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Nm;

namespace Olympus_2.Models.Testing.Suites;

// The nuclear-medicine analyses of the phantom reading fill: the gamma-camera flood, the ACR PET phantom and the PET/CT registration.
public static partial class PhantomReadingMap
{
    /// <summary>The gamma-camera suite's flood result tables (page, table): intrinsic (no collimator) and system (with it); one row per detector head.</summary>
    public static readonly (string Page, string Table) IntrinsicFloodTable = ("intrinsicFlood", "results"), SystemFloodTable = ("systemFlood", "results");

    /// <summary>The PET suite's measured SUV table (one row per insert and the background) and its point-source registration table.</summary>
    public static readonly (string Page, string Table) PetSuvTable = ("suv", "values"), PetRegistrationTable = ("coreg", "position");

    /// <summary>The PET suite's SUV rows by insert id of the ACR PET analysis.</summary>
    public static IReadOnlyList<(string Label, string RoiId)> PetSuvRows { get; } =
    [
        ("25 mm", "hot-25"), ("16 mm", "hot-16"), ("12 mm", "hot-12"), ("8 mm", "hot-8"),
        ("Bone", "cold-bone"), ("Air", "cold-air"), ("Water", "cold-water"), ("Background", AcrPetAnalyzer.BackgroundRoi),
    ];

    /// <summary>The nuclear-medicine analyzers this part maps.</summary>
    private static readonly HashSet<string> NuclearAnalyzers = [GammaFloodAnalyzer.AnalyzerId, AcrPetAnalyzer.AnalyzerId, RegistrationAnalyzer.AnalyzerId];

    private sealed partial class Planner
    {
        /// <summary>Plans the nuclear-medicine analyses of <paramref name="sources"/>.</summary>
        public void Nuclear(IReadOnlyList<PhantomFillSource> sources)
        {
            foreach (var s in sources.Where(s => s.AnalyzerId == GammaFloodAnalyzer.AnalyzerId)) Flood(s);
            foreach (var s in sources.Where(s => s.AnalyzerId == AcrPetAnalyzer.AnalyzerId)) Pet(s);
            foreach (var s in sources.Where(s => s.AnalyzerId == RegistrationAnalyzer.AnalyzerId)) Registration(s);
        }

        /// <summary>
        /// A flood fills the uniformity results of its head's row: the intrinsic table when its name or description says intrinsic (or names no
        /// collimator), the system table when it says system or extrinsic. The head is the image's number in its series.
        /// </summary>
        private void Flood(PhantomFillSource s)
        {
            string text = $"{s.Name} {s.Description}";
            bool system = text.Contains("system", StringComparison.OrdinalIgnoreCase) || text.Contains("extrinsic", StringComparison.OrdinalIgnoreCase) || text.Contains("collimat", StringComparison.OrdinalIgnoreCase);
            var table = Table(system ? SystemFloodTable : IntrinsicFloodTable) ?? Table(system ? IntrinsicFloodTable : SystemFloodTable);
            if (table is not { } t)
            {
                Notes.Add($"{s.Name}: this suite has no flood uniformity table that analysis fills.");
                return;
            }
            int rows = t.Table.Rows.Labels?.Count ?? 0;
            int head = s.Readings.TryGetValue(GammaFloodAnalyzer.HeadReading, out var h) && double.IsFinite(h) ? (int)h : 1;
            if (head < 1 || head > rows)
            {
                Notes.Add($"{s.Name}: {t.Table.Label ?? t.Table.Id} has no row for head {head}.");
                return;
            }
            double? M(string key) => s.Measured.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            foreach (var (column, test, what) in new[]
                     {
                         ("cfovInt", GammaFloodAnalyzer.CfovIntegralTest, "CFOV integral uniformity"), ("cfovX", GammaFloodAnalyzer.CfovXTest, "CFOV differential uniformity X"),
                         ("cfovY", GammaFloodAnalyzer.CfovYTest, "CFOV differential uniformity Y"), ("ufovInt", GammaFloodAnalyzer.UfovIntegralTest, "UFOV integral uniformity"),
                         ("ufovX", GammaFloodAnalyzer.UfovXTest, "UFOV differential uniformity X"), ("ufovY", GammaFloodAnalyzer.UfovYTest, "UFOV differential uniformity Y"),
                         ("cfovDiff", GammaFloodAnalyzer.CfovDifferentialTest, "CFOV differential uniformity"), ("ufovDiff", GammaFloodAnalyzer.UfovDifferentialTest, "UFOV differential uniformity"),
                     })
                Add(s, t, head, column, M(test), "0.00", what);
            if (M(GammaFloodAnalyzer.CountsTest) is < 10000)
                Notes.Add($"{s.Name}: under 10 000 counts per pixel: these uniformity values are not comparable with the NEMA specification.");
            if (!system && !text.Contains("intrinsic", StringComparison.OrdinalIgnoreCase))
                Notes.Add($"{s.Name}: the series does not say intrinsic or system: it fills the intrinsic flood, head {head}.");
        }

        /// <summary>
        /// An ACR PET phantom fills the measured SUV rows (minimum, mean and maximum per insert and the background) once it has an SUV factor: the
        /// header's, or the one from the typed phantom (activity, volume and assay time confirmed in the QA tab), which wins.
        /// </summary>
        private void Pet(PhantomFillSource s)
        {
            if (Table(PetSuvTable) is not { } t)
            {
                Notes.Add($"{s.Name}: this suite has no measured SUV table that analysis fills.");
                return;
            }
            double? R(string key) => s.Readings.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            double? factor = R(PetReadings.SuvFactor);
            string source = "header dose, weight and times";
            if (s.Confirmed.TryGetValue(AcrPetAnalyzer.TypedActivityTest, out var mbq) && s.Confirmed.TryGetValue(AcrPetAnalyzer.TypedVolumeTest, out var ml)
                && s.Confirmed.TryGetValue(AcrPetAnalyzer.TypedAssayTest, out var assay) && R(PetReadings.ScanHour) is { } scan && R(PetReadings.HalfLifeSeconds) is { } half
                && NmAttributes.TypedFactor(mbq * 1e6, ml, assay * 3600, scan * 3600, half) is { } typed)
            {
                factor = typed;
                source = "typed phantom activity, volume and assay time";
            }
            if (factor is not { } f)
            {
                Notes.Add($"{s.Name}: no SUV factor (the header lacks a dose, weight or time). Confirm the phantom's activity, volume and assay time in the viewer's QA tab, then fill again. SUV is only as good as these values.");
                return;
            }
            foreach (var (label, id) in PetSuvRows)
            {
                if (RowOf(t.Table, label) is not { } row) continue;
                Add(s, t, row, "minSuv", R(PetReadings.Min(id)) * f, "0.00", $"{label} minimum SUV ({source})");
                Add(s, t, row, "meanSuv", R(PhantomReadings.Mean(id)) * f, "0.00", $"{label} mean SUV ({source})");
                Add(s, t, row, "maxSuv", R(PetReadings.Max(id)) * f, "0.00", $"{label} maximum SUV ({source})");
            }
        }

        /// <summary>
        /// The registration fills the PET/CT point-source rows in order (centre of the field first): the offset's magnitude as the distance and
        /// the emission pixel size as the tolerance.
        /// </summary>
        private void Registration(PhantomFillSource s)
        {
            if (Table(PetRegistrationTable) is not { } t)
            {
                Notes.Add($"{s.Name}: this suite has no PET/CT point-source table that analysis fills.");
                return;
            }
            int rows = t.Table.Rows.Labels?.Count ?? 0;
            double? pixel = s.Readings.TryGetValue(RegistrationAnalyzer.PixelReading, out var p) && double.IsFinite(p) ? p : null;
            for (int i = 1; i <= rows && s.Measured.TryGetValue(RegistrationAnalyzer.OffsetTest(i), out var distance); i++)
            {
                Add(s, t, i, "distance", distance, "0.00", $"Source {i} offset between emission and CT");
                Add(s, t, i, "tolerance", pixel, "0.00", "Emission pixel size");
            }
            Notes.Add($"{s.Name}: sources are numbered from the centre of the field outwards; check each against the row's point-source position.");
        }
    }
}
