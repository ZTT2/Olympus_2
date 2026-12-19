using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus.PhantomQa.Mr;
using Olympus.Simulation.Criteria;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// One phantom analysis that can fill a test session's readings (glossary: Phantom reading fill): a name for the user (the series'
/// scan setting or description), its analyzer, the protocol family it was judged as, its measured values by criteria test, the values
/// the user confirmed by eye, its raw readings (<see cref="PhantomReadings"/>) and the series description.
/// </summary>
public sealed record PhantomFillSource(string Name, string AnalyzerId, ProtocolFamily Family, IReadOnlyDictionary<string, double> Measured,
    IReadOnlyDictionary<string, double> Confirmed, IReadOnlyDictionary<string, double> Readings, string Description);

/// <summary>
/// One page cell a phantom analysis would fill: where (page, table, 1-based row and their labels), the value it brings as page text,
/// the value stored now (null when empty), whether it starts ticked (an empty cell or the column default; never a value the physicist
/// typed), the analysis it comes from and what was measured.
/// </summary>
public sealed record PhantomCellFill(string PageId, string TableId, string TableLabel, int Row, string RowLabel, string ColumnId, string ColumnLabel,
    string New, string? Old, bool Ticked, string Source, string What);

/// <summary>What a set of phantom analyses would fill, and the notes on what they could not (no place in the suite, a cell already taken).</summary>
public sealed record PhantomFillPlan(IReadOnlyList<PhantomCellFill> Cells, IReadOnlyList<string> Notes);

/// <summary>
/// Maps phantom analyses to the input page cells of a test session (pure; glossary: Phantom reading fill). The ACR CT phantom fills the CT
/// (ACR) suite's phantom tables, found by their ids (<c>ctNumbers</c>, <c>contrast</c>, <c>resolution</c>, <c>uniformity</c>,
/// <c>thickness</c>, <c>ctKvp</c>, <c>distance</c>) and rows by their labels, so a suite without one of them just gets fewer cells. A
/// value confirmed by eye (the wire count) is filled only once confirmed. The ACR MRI large phantom fills the MRI suite's tables by page
/// and table id (<c>geometry.measurements</c>, <c>sliceThickness.protocols</c>, <c>slicePosition.bars</c>, <c>coils.volume</c>): an
/// echo time under <see cref="T2EchoTimeMs"/> fills the ACR T1 rows, otherwise the ACR T2 rows; geometry comes from the T1 series.
/// The hole arrays and spoke counts are read per direction and per slice on the pages, so they stay for the physicist to enter.
/// The X-ray analyses (the ACR digital mammography phantom and the detector flat field) fill their tables in PhantomReadingMap.XRay.cs.
/// Fluoroscopy and ultrasound images fill their suites' rows too (<c>PhantomReadingMap.Planar.cs</c>), and a multi-energy phantom the CT
/// suite's Spectral CT tables (<c>PhantomReadingMap.Spectral.cs</c>), and an MR distortion map the MRI suite's MR Simulation page
/// (<c>PhantomReadingMap.Distortion.cs</c>).
/// Pass/fail stays with the suite's own formulas.
/// </summary>
public static partial class PhantomReadingMap
{
    /// <summary>The CT tables a fill writes, by id.</summary>
    public const string CtNumbersTable = "ctNumbers", ContrastTable = "contrast", ResolutionTable = "resolution", UniformityTable = "uniformity",
        ThicknessTable = "thickness", KvpTable = "ctKvp", DistanceTable = "distance";

    /// <summary>The MRI suite's (page, table) ids a fill writes.</summary>
    public static readonly (string Page, string Table) GeometryTable = ("geometry", "measurements"), SliceThicknessTable = ("sliceThickness", "protocols"),
        SlicePositionTable = ("slicePosition", "bars"), CoilsTable = ("coils", "volume");

    /// <summary>An MR series with an echo time at or above this (ms) is taken as the ACR T2 series; below it, ACR T1 (TE 20 against 80).</summary>
    public const double T2EchoTimeMs = 50;

    /// <summary>Whether an ACR MRI analysis is of the ACR T2 series: by echo time, else "T2" in its description.</summary>
    public static bool IsT2(PhantomFillSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.Readings.TryGetValue(PhantomReadings.EchoTimeMs, out var te) && double.IsFinite(te)
            ? te >= T2EchoTimeMs
            : $"{source.Name} {source.Description}".Contains("T2", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The cells <paramref name="sources"/> would fill on <paramref name="pages"/>. <paramref name="stored"/> gives a cell's stored text
    /// (page, table, column, row), or null. When two analyses want the same cell the first wins (Adult Abdomen first, then the family
    /// order) and the other is named in the notes. A cell whose stored value already equals the new one is left out.
    /// </summary>
    public static PhantomFillPlan Plan(IReadOnlyList<PhantomFillSource> sources, IReadOnlyList<SuitePage> pages,
        Func<string, string, string, int, string?> stored, CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(stored);
        culture ??= CultureInfo.CurrentCulture;
        var planner = new Planner(pages, stored, culture);
        var ct = sources.Where(s => s.AnalyzerId == AcrCt464Analyzer.AnalyzerId)
            .OrderBy(s => s.Family == ProtocolFamily.AdultAbdomen ? -1 : (int)s.Family).ToList();
        foreach (var source in ct) planner.Ct(source, ReferenceEquals(source, ct[0]));
        var mr = sources.Where(s => s.AnalyzerId == AcrMriLargeAnalyzer.AnalyzerId).OrderBy(IsT2).ToList();
        foreach (var source in mr) planner.Mr(source, ReferenceEquals(source, mr[0]));
        if (mr.Count > 0) planner.MrManualNotes();
        planner.XRay(sources);
        foreach (var source in sources.Where(s => s.AnalyzerId == Olympus.PhantomQa.Fluoro.FluoroAnalyzer.AnalyzerId)) planner.Fluoro(source);
        foreach (var source in sources.Where(s => s.AnalyzerId == Olympus.PhantomQa.Us.UltrasoundAnalyzer.AnalyzerId)) planner.Ultrasound(source);
        foreach (var source in sources.Where(s => s.AnalyzerId == SpectralInsertAnalyzer.AnalyzerId)) planner.Spectral(source);
        foreach (var source in sources.Where(s => s.AnalyzerId == MrDistortionAnalyzer.AnalyzerId)) planner.Distortion(source);
        foreach (var other in sources.Where(s => s.AnalyzerId is not (AcrCt464Analyzer.AnalyzerId or AcrMriLargeAnalyzer.AnalyzerId
                     or Olympus.PhantomQa.Fluoro.FluoroAnalyzer.AnalyzerId or Olympus.PhantomQa.Us.UltrasoundAnalyzer.AnalyzerId
                     or SpectralInsertAnalyzer.AnalyzerId or MrDistortionAnalyzer.AnalyzerId) && !XRayAnalyzers.Contains(s.AnalyzerId)))
            planner.Notes.Add($"{other.Name}: this suite has no readings that analysis fills yet.");
        if (sources.Count > 0 && planner.Cells.Count == 0 && planner.Notes.Count == 0)
            planner.Notes.Add("Nothing to fill: this test's pages already hold these values, or have no place for them.");
        return new PhantomFillPlan(planner.Cells, planner.Notes);
    }

    /// <summary>The page row label of a CT protocol family ("High Resolution Chest" in the suite, "High-Resolution Chest" on screen).</summary>
    public static string RowLabel(ProtocolFamily family) => family switch
    {
        ProtocolFamily.AdultHead => "Adult Head",
        ProtocolFamily.AdultAbdomen => "Adult Abdomen",
        ProtocolFamily.PediatricHead => "Pediatric Head",
        ProtocolFamily.PediatricAbdomen => "Pediatric Abdomen",
        ProtocolFamily.HighResolutionChest => "High Resolution Chest",
        _ => family.ToString(),
    };

    /// <summary>Two row labels name the same row when they match ignoring case, spaces and hyphens.</summary>
    public static bool SameLabel(string? a, string? b) => Squash(a) == Squash(b);

    private static string Squash(string? s) => new((s ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private sealed partial class Planner(IReadOnlyList<SuitePage> pages, Func<string, string, string, int, string?> stored, CultureInfo culture)
    {
        public List<PhantomCellFill> Cells { get; } = new();
        public List<string> Notes { get; } = new();
        private readonly Dictionary<(string Page, string Table, int Row, string Column), string> _taken = new();

        public void Ct(PhantomFillSource s, bool first)
        {
            double? R(string key) => s.Readings.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            double? M(string key) => s.Measured.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            string family = RowLabel(s.Family);

            // CT number accuracy: the five module-1 inserts, on the family's row
            if (Table(CtNumbersTable) is { } numbers)
            {
                if (RowOf(numbers.Table, family) is { } row)
                    foreach (var (column, insert, what) in new[]
                             {
                                 ("water", "water", "Water insert"), ("poly", "polyethylene", "Polyethylene insert"), ("acrylic", "acrylic", "Acrylic insert"),
                                 ("teflon", "bone", "Bone (Teflon) insert"), ("air", "air", "Air insert"),
                             })
                        Add(s, numbers, row, column, R(PhantomReadings.Mean(insert)), "0.0", what + " mean");
                else NoRow(s, numbers, family);
            }

            // low contrast: the 25 mm rod and its background, on the family's row
            if (Table(ContrastTable) is { } contrast)
            {
                if (RowOf(contrast.Table, family) is { } row)
                {
                    Add(s, contrast, row, "obj", R(PhantomReadings.Mean(Olympus.Simulation.Truth.TruthRois.Rod)), "0.0", "25 mm rod mean");
                    Add(s, contrast, row, "bkg", R(PhantomReadings.Mean(Olympus.Simulation.Truth.TruthRois.RodBackground)), "0.0", "Background mean");
                    Add(s, contrast, row, "bsd", R(PhantomReadings.Sd(Olympus.Simulation.Truth.TruthRois.RodBackground)), "0.0", "Background SD");
                }
                else NoRow(s, contrast, family);
            }

            // spatial resolution: the limiting bar pattern, on the family's row (Adult Abdomen and High Resolution Chest only)
            if (Table(ResolutionTable) is { } resolution && M("resolution") is { } lp)
            {
                if (RowOf(resolution.Table, family) is { } row) Add(s, resolution, row, "lp", lp, "0.##", "Limiting resolution (bar patterns)");
                else NoRow(s, resolution, family);
            }

            // uniformity: the five module-3 ROIs, from the first analysis (Adult Abdomen when there is one)
            if (first && Table(UniformityTable) is { } uniformity)
                foreach (var (label, roi) in new[]
                         {
                             ("Center of Field", Olympus.Simulation.Truth.TruthRois.UniformityCentre), ("3 o'clock", Olympus.Simulation.Truth.TruthRois.Edge("3")),
                             ("6 o'clock", Olympus.Simulation.Truth.TruthRois.Edge("6")), ("9 o'clock", Olympus.Simulation.Truth.TruthRois.Edge("9")),
                             ("12 o'clock", Olympus.Simulation.Truth.TruthRois.Edge("12")),
                         })
                    if (RowOf(uniformity.Table, label) is { } row) Add(s, uniformity, row, "avg", R(PhantomReadings.Mean(roi)), "0.0", "Module 3 ROI mean");

            // image thickness: the nominal width and the wire count, only once confirmed by eye
            if (Table(ThicknessTable) is { } thickness && R(PhantomReadings.SliceThicknessMm) is { } nominal
                && s.Confirmed.TryGetValue("slice-width", out var width) && ThicknessRow(thickness, nominal) is { } trow)
            {
                if (!Same(Effective(thickness, trow, "sel"), nominal)) Add(s, thickness, trow, "sel", nominal, "0.##", "Slice thickness (header)");
                Add(s, thickness, trow, "meas", width, "0.##", "Wire count, confirmed by eye");
            }

            // CT number against kVp: the water insert at this series' kVp (one row per kVp)
            if (Table(KvpTable) is { } kvpTable && R(PhantomReadings.Kvp) is { } kvp && R(PhantomReadings.Mean("water")) is { } water
                && KvpRow(kvpTable, kvp) is { } krow)
            {
                if (!Same(Effective(kvpTable, krow, "kvp"), kvp)) Add(s, kvpTable, krow, "kvp", kvp, "0.##", "kVp (header)");
                if (string.IsNullOrWhiteSpace(stored(kvpTable.Page.Id, kvpTable.Table.Id, "technique", krow)) && s.Description.Length > 0)
                    AddText(s, kvpTable, krow, "technique", s.Description, "Series description");
                Add(s, kvpTable, krow, "water", water, "0.0", "Water insert mean");
            }

            // distance accuracy: the two module-3 beads
            if (Table(DistanceTable) is { } distance && R(PhantomReadings.BeadDistanceMm) is { } d && distance.Table.Rows.Labels is { Count: > 0 })
                Add(s, distance, 1, "meas", d, "0.##", "Module 3 bead distance");
        }

        public void Mr(PhantomFillSource s, bool first)
        {
            double? R(string key) => s.Readings.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
            bool t2 = IsT2(s);
            string protocol = t2 ? "ACR T2" : "ACR T1";

            // geometric accuracy: from the first (T1) series only, one direction per row
            if (first && Table(GeometryTable) is { } geometry)
            {
                foreach (var (label, key, what) in new[]
                         {
                             ("Sag. Localizer - Vertical", AcrMriLargeAnalyzer.LengthReading, "Length on the sagittal localizer"),
                             ("Slice 1 - Vertical", AcrMriLargeAnalyzer.DiameterReading(1, 90), "Slice 1 diameter, top–bottom"),
                             ("Slice 1 - Horizontal", AcrMriLargeAnalyzer.DiameterReading(1, 0), "Slice 1 diameter, left–right"),
                             ("Slice 5 - Vertical", AcrMriLargeAnalyzer.DiameterReading(5, 90), "Slice 5 diameter, top–bottom"),
                             ("Slice 5 - Horizontal", AcrMriLargeAnalyzer.DiameterReading(5, 0), "Slice 5 diameter, left–right"),
                             ("Slice 5 - UL to LR", AcrMriLargeAnalyzer.DiameterReading(5, 45), "Slice 5 diameter, upper left to lower right"),
                             ("Slice 5 - UR to LL", AcrMriLargeAnalyzer.DiameterReading(5, 135), "Slice 5 diameter, upper right to lower left"),
                         })
                    if (RowOf(geometry.Table, label) is { } row) Add(s, geometry, row, "measured", R(key), "0.0", what);
                if (R(AcrMriLargeAnalyzer.PhantomDiameterReading) is { } nominal && nominal < AcrMriPhantomSize.MediumBelowMm)
                    Notes.Add($"{s.Name}: the medium phantom (165 mm across, 134 mm long). The Geometry page judges against its own constants (the large phantom's 190 mm and 148 mm in the practice suite): check them before signing.");
                if (R(AcrMriLargeAnalyzer.LengthReading) is null)
                    Notes.Add($"{s.Name}: the localizer length needs the sagittal localizer: open it with this series in the viewer's QA tab, or enter it by hand.");
            }

            // slice thickness: the two ramp lengths on the protocol's row
            if (Table(SliceThicknessTable) is { } thickness)
            {
                if (RowOf(thickness.Table, protocol) is { } row)
                {
                    Add(s, thickness, row, "topLength", R(AcrMriLargeAnalyzer.RampTopReading), "0.0", "Top ramp length, slice 1");
                    Add(s, thickness, row, "bottomLength", R(AcrMriLargeAnalyzer.RampBottomReading), "0.0", "Bottom ramp length, slice 1");
                }
                else NoRow(s, thickness, protocol);
            }

            // slice position: the protocol's two rows are slices 1 and 11, in that order
            if (Table(SlicePositionTable) is { } position)
            {
                var rows = Enumerable.Range(1, position.Table.Rows.Labels?.Count ?? 0).Where(r => SameLabel(RowName(position.Table, r), protocol)).ToList();
                if (rows.Count >= 2)
                    foreach (var (slice, row) in new[] { (1, rows[0]), (11, rows[1]) })
                    {
                        if (R(AcrMriLargeAnalyzer.BarReading(slice, false)) is not { } left || R(AcrMriLargeAnalyzer.BarReading(slice, true)) is not { } right) continue;
                        string longer = right >= left ? "Right" : "Left";
                        // the default already says it: nothing to fill, but this series has the cell (a later series must not)
                        if (Effective(position, row, "longer") != longer) AddText(s, position, row, "longer", longer, $"Longer wedge bar, slice {slice}");
                        else _taken.TryAdd((position.Page.Id, position.Table.Id, row, "longer"), longer);
                        Add(s, position, row, "diff", Math.Abs(right - left), "0.0", $"Bar length difference, slice {slice}");
                    }
                else NoRow(s, position, protocol);
            }

            // SNR, ghosting and uniformity: the head coil's row 1 (T1) or 2 (T2), slice 7
            if (Table(CoilsTable) is { } coils)
            {
                int row = t2 ? 2 : 1;
                Add(s, coils, row, "sigMean", R(PhantomReadings.Mean(AcrMriLargeAnalyzer.UniformityLargeRoi)), "0.0", "Large ROI mean, slice 7");
                Add(s, coils, row, "sigMax", R(PhantomReadings.Mean(AcrMriLargeAnalyzer.UniformityHighRoi)), "0.0", "High-signal ROI mean, slice 7");
                Add(s, coils, row, "sigMin", R(PhantomReadings.Mean(AcrMriLargeAnalyzer.UniformityLowRoi)), "0.0", "Low-signal ROI mean, slice 7");
                foreach (var (prefix, side) in new[] { ("l", "Left"), ("r", "Right"), ("t", "Top"), ("b", "Bottom") })
                {
                    string roi = AcrMriLargeAnalyzer.GhostRoiId(side);
                    Add(s, coils, row, prefix + "Mean", R(PhantomReadings.Mean(roi)), "0.00", $"{side} ghosting ROI mean");
                    Add(s, coils, row, prefix + "Sd", R(PhantomReadings.Sd(roi)), "0.00", $"{side} ghosting ROI SD");
                }
            }
        }

        /// <summary>Says once which MRI readings stay by hand: the analysis confirms a single total, the pages want each direction and slice.</summary>
        public void MrManualNotes()
        {
            if (Table(("resolution", "holes")) is not null || Table(("lowContrast", "spokes")) is not null)
                Notes.Add("High-contrast resolution (per hole array) and low-contrast spokes (per slice) are read by eye: enter them on their pages.");
        }

        private (SuitePage Page, PageTable Table)? Table((string Page, string Table) id) =>
            pages.FirstOrDefault(p => p.Id == id.Page)?.Tables.FirstOrDefault(t => t.Id == id.Table) is { } table
                ? (pages.First(p => p.Id == id.Page), table)
                : null;

        private (SuitePage Page, PageTable Table)? Table(string id)
        {
            foreach (var page in pages.OrderBy(p => p.Id == "phantom" ? 0 : 1))
                if (page.Tables.FirstOrDefault(t => t.Id == id) is { } table) return (page, table);
            return null;
        }

        private static int? RowOf(PageTable table, string label) =>
            table.Rows.Labels?.FindIndex(l => SameLabel(l, label)) is { } i && i >= 0 ? i + 1 : null;

        private void NoRow(PhantomFillSource s, (SuitePage Page, PageTable Table) t, string family) =>
            Notes.Add($"{s.Name}: {t.Table.Label ?? t.Table.Id} has no {family} row.");

        private string? Effective((SuitePage Page, PageTable Table) t, int row, string column)
        {
            var text = stored(t.Page.Id, t.Table.Id, column, row);
            return string.IsNullOrWhiteSpace(text) ? Default(t.Table, row, column) : text;
        }

        private static string? Default(PageTable table, int row, string column) =>
            PageGrid.ValueText(table, column, row);

        private bool Same(string? text, double value) => Number(text) is { } n && Math.Abs(n - value) < 1e-6;

        private double? Number(string? text) =>
            double.TryParse(text, NumberStyles.Float, culture, out var v) || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : null;

        private bool Empty((SuitePage Page, PageTable Table) t, int row, string column) =>
            string.IsNullOrWhiteSpace(stored(t.Page.Id, t.Table.Id, column, row)) && !_taken.ContainsKey((t.Page.Id, t.Table.Id, row, column));

        /// <summary>The row whose width (stored, else default) is <paramref name="nominal"/>; else the first with no width and no measurement.</summary>
        private int? ThicknessRow((SuitePage Page, PageTable Table) t, double nominal)
        {
            int rows = t.Table.Rows.Labels?.Count ?? 0;
            for (int r = 1; r <= rows; r++)
                if (Same(Effective(t, r, "sel"), nominal)) return r;
            for (int r = 1; r <= rows; r++)
                if (Empty(t, r, "sel") && Empty(t, r, "meas") && Default(t.Table, r, "sel") is null) return r;
            return null;
        }

        /// <summary>The row already holding <paramref name="kvp"/>; else the first with no kVp and no water value.</summary>
        private int? KvpRow((SuitePage Page, PageTable Table) t, double kvp)
        {
            int rows = t.Table.Rows.Labels?.Count ?? 0;
            for (int r = 1; r <= rows; r++)
                if (Same(stored(t.Page.Id, t.Table.Id, "kvp", r), kvp) || _taken.TryGetValue((t.Page.Id, t.Table.Id, r, "kvp"), out var k) && Same(k, kvp)) return r;
            for (int r = 1; r <= rows; r++)
                if (Empty(t, r, "kvp") && Empty(t, r, "water")) return r;
            return null;
        }

        private void Add(PhantomFillSource s, (SuitePage Page, PageTable Table) t, int row, string column, double? value, string format, string what)
        {
            if (value is not { } v || !double.IsFinite(v)) return;
            AddText(s, t, row, column, v.ToString(format, culture), what);
        }

        private void AddText(PhantomFillSource s, (SuitePage Page, PageTable Table) t, int row, string column, string text, string what)
        {
            if (t.Table.Columns.FirstOrDefault(c => c.Id == column) is not { } def || def.Kind == PageColumn.Calculated) return;
            var key = (t.Page.Id, t.Table.Id, row, column);
            if (_taken.TryGetValue(key, out _))
            {
                // only the first analysis fills a cell; say which analysis lost it once per table and row
                string note = $"{s.Name}: {t.Table.Label ?? t.Table.Id}, {RowName(t.Table, row)} is filled from another series.";
                if (!Notes.Contains(note)) Notes.Add(note);
                return;
            }
            var old = stored(t.Page.Id, t.Table.Id, column, row);
            if (old is not null && (old == text || Same(old, Number(text) ?? double.NaN))) { _taken[key] = text; return; }
            bool isDefault = string.IsNullOrWhiteSpace(old) || old == Default(t.Table, row, column);
            _taken[key] = text;
            Cells.Add(new PhantomCellFill(t.Page.Id, t.Table.Id, t.Table.Label ?? t.Table.Id, row, RowName(t.Table, row), column, def.Label ?? column,
                text, string.IsNullOrWhiteSpace(old) ? null : old, isDefault, s.Name, what));
        }

        private static string RowName(PageTable table, int row) =>
            table.Rows.Labels is { } labels && row <= labels.Count ? labels[row - 1] : row.ToString(CultureInfo.CurrentCulture);
    }
}
