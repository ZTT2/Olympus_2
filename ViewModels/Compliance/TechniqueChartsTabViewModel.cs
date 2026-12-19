using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.RadiationSafety;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// The technique chart builder (B3.19): a radiography, dental or portable unit's chart rows (view, size, kV, mAs, SID, grid) with the entrance dose each
/// gives from the unit's measured output, the posted chart checked against it, Small and Large filled from Medium, and the chart printed for the room.
/// </summary>
public sealed class TechniqueChartsTabViewModel : ComplianceTabViewModel
{
    private Dictionary<string, (int Id, int SiteId)> _units = [];
    private readonly Dictionary<int, TechniqueChart> _byId = [];

    /// <summary>The units a technique chart is for: radiography rooms and portables, dental intraoral and panoramic, and fluoroscopy rooms' overhead tubes.</summary>
    internal static bool IsChartUnit(string? modality) => Modalities.Normalize(modality) is Modalities.XRayRoom or Modalities.XRayPortable or Modalities.DentalIntraoral
        or Modalities.DentalPanoramic or Modalities.FluoroRoom;

    public TechniqueChartsTabViewModel() : base("Technique Charts")
    {
        Fields.Add(new ComplianceField("Unit", FieldKind.Choice) { StartsEmpty = true, EmptyChoices = "No radiography, dental or portable unit at these sites." });
        Fields.Add(new ComplianceField("Title", hint: "The room and receptor, for example Room 2 table."));
        Fields.Add(new ComplianceField("Receptor", hint: "For example DR wall stand, CR cassette, PSP plate."));
        Fields.Add(new ComplianceField("Measured output", hint: "\"kV: mGy/mAs\" pairs, for example 70: 0.045; 80: 0.058; 100: 0.090. Empty: no doses yet (Use It below the chart takes the unit's last signed tube output)."));
        Fields.Add(new ComplianceField("Output distance (cm)", hint: $"Focus to chamber when the output was measured. Empty: {TechniqueCharts.DefaultOutputDistanceCm:0} cm."));
        Fields.Add(new ComplianceField("Backscatter factor", hint: $"Entrance surface dose ÷ incident air kerma. Empty: {TechniqueCharts.DefaultBackscatter} (IAEA TRS-457 range 1.3 to 1.4)."));
        Fields.Add(new ComplianceField("Rows", FieldKind.LongText, hint: "One per line: view | size | thickness cm | kV | mAs | SID cm | grid or no grid | posted kV | posted mAs. " +
                                                                          "Example: Chest PA | Medium | 23 | 110 | 2.5 | 180 | grid"));
        Fields.Add(new ComplianceField("Notes"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Build a unit's technique chart from its measured output: each row's entrance dose, the guidance level for the view, and the chart posted " +
                                   "in the room checked against the measurement. Fill Sizes adds Small and Large from each Medium row; the chart prints for the room.";

    public override string EmptyText => "No technique charts yet. Add one below: the unit, a title and the rows.";

    protected override bool StaysOpenAfterSave => true;

    protected override IEnumerable<ComplianceRow> Read()
    {
        _units = SafetyChoices.Units(Sites, IsChartUnit);
        Field("Unit").Choices = _units.Keys.ToList();
        _byId.Clear();
        foreach (var (chart, _) in TechniqueCharts.ForSites(Sites))
        {
            _byId[chart.Id] = chart;
            var id = chart.Id;
            var results = TechniqueCharts.Evaluate(chart);
            var flagged = results.Count(r => r.HasFlags);
            var (status, tone) = chart.Outputs.Count == 0 ? ("No output", "Warn") : flagged > 0 ? (flagged.Plural("row") + " to check", "Warn") : ("All rows fine", "Ok");
            var unit = _units.FirstOrDefault(u => u.Value.Id == chart.UnitId).Key ?? "Unit not in these sites";
            yield return new ComplianceRow(id, chart.Title, $"{unit} · {chart.Rows.Count.Plural("row")}" + (chart.Receptor is null ? "" : $" · {chart.Receptor}"), status, tone,
                Actions: [Act("Fill Sizes", () => FillSizes(id))]);
        }
    }

    private void FillSizes(int id)
    {
        var chart = TechniqueCharts.Get(id) ?? throw new InvalidOperationException("That chart no longer exists.");
        var rows = TechniqueCharts.FillSizes(chart.Rows);
        if (rows.Count == chart.Rows.Count) throw new InvalidOperationException("Nothing to fill: each Medium row with a thickness already has its Small and Large rows.");
        TechniqueCharts.Save(id, chart.UnitId, chart.Title, chart.Receptor, chart.Outputs, chart.OutputDistanceCm, chart.BackscatterFactor, rows, chart.Notes);
    }

    private int Save(int id)
    {
        if (!_units.TryGetValue(Text("Unit"), out var unit)) throw new ArgumentException("Choose the unit.");
        var outputs = TechniqueCharts.ParseOutputs(Text("Measured output"), out var problem);
        if (problem is not null) throw new ArgumentException(problem);
        var rows = TechniqueCharts.ParseRows(Text("Rows"), out problem);
        if (problem is not null) throw new ArgumentException(problem);
        return TechniqueCharts.Save(id, unit.Id, Text("Title"), Text("Receptor"), outputs,
            SafetyChoices.Number(Text("Output distance (cm)"), "The output distance") ?? TechniqueCharts.DefaultOutputDistanceCm,
            SafetyChoices.Number(Text("Backscatter factor"), "The backscatter factor") ?? TechniqueCharts.DefaultBackscatter, rows, Text("Notes"));
    }

    protected override void Add() => Added = Save(0);

    protected override void Change(ComplianceRow row) => Save(row.Id);

    protected override void Remove(ComplianceRow row) => TechniqueCharts.Delete(row.Id);

    protected override void Fill(ComplianceRow row)
    {
        var c = _byId[row.Id];
        Field("Unit").Text = _units.FirstOrDefault(u => u.Value.Id == c.UnitId).Key;
        Field("Title").Text = c.Title;
        Field("Receptor").Text = c.Receptor;
        Field("Measured output").Text = TechniqueCharts.OutputsText(c.Outputs);
        Field("Output distance (cm)").Text = SafetyChoices.Show(c.OutputDistanceCm, "0.#");
        Field("Backscatter factor").Text = SafetyChoices.Show(c.BackscatterFactor, "0.##");
        Field("Rows").Text = TechniqueCharts.RowsText(c.Rows);
        Field("Notes").Text = c.Notes;
        Panel = PanelFor(c, _units.FirstOrDefault(u => u.Value.Id == c.UnitId).Key);
    }

    /// <summary>Each row's doses and flags, the unit's last signed output to take, and the chart PDF.</summary>
    internal CompliancePanel PanelFor(TechniqueChart c, string? unitName)
    {
        var lines = new List<ComplianceResult>();
        if (MeasuredUnitValues.LastTubeOutput(c.UnitId) is { Kvp: { } kv } last)
        {
            var pair = $"{SafetyChoices.Show(kv, "0.#")}: {SafetyChoices.Show(last.Value, "0.####")}";
            // The test result has no distance: the output is only right at the distance it was measured at, so the person checks it, never a silent 100 cm.
            lines.Add(new ComplianceResult("Last signed tube output",
                $"{last.ValueText} ({last.SourceText}). The test doesn't keep its chamber distance: check it and type it in Output distance (cm).", "", "Neutral",
                TechniqueCharts.OutputsText(c.Outputs).Contains(pair, StringComparison.Ordinal) ? null
                    : new ComplianceAction("Use It", new RelayCommand(() => Field("Measured output").Text = string.Join("; ", new[] { Text("Measured output"), pair }.Where(s => s.Length > 0))))));
        }

        foreach (var r in TechniqueCharts.Evaluate(c))
        {
            var row = r.Row;
            var doses = r.EsdMgy is { } esd
                ? $"ESAK {SafetyChoices.Show(r.EsakMgy, "0.###")} mGy, ESD {SafetyChoices.Show(esd, "0.###")} mGy" + (r.GuidanceMgy is { } g ? $" (guidance {SafetyChoices.Show(g, "0.##")} mGy)" : "")
                : "No dose: " + string.Join(", ", r.Flags);
            if (r.PostedEsdMgy is { } posted) doses += $"; posted {SafetyChoices.Show(row.PostedKv, "0.#")} kV {SafetyChoices.Show(row.PostedMas)} mAs gives {SafetyChoices.Show(posted, "0.###")} mGy";
            lines.Add(new ComplianceResult($"{row.BodyPart}, {row.Size}: {Technique(row)}", doses, r.HasFlags ? string.Join("; ", r.Flags) : "Fine", r.HasFlags ? "Warn" : "Ok"));
        }

        return new CompliancePanel($"{c.Title}: doses at the chart techniques",
            $"From the output at {SafetyChoices.Show(c.OutputDistanceCm, "0.#")} cm by the inverse square law to the skin (SID − thickness), backscatter {SafetyChoices.Show(c.BackscatterFactor, "0.##")}. " +
            "Guidance levels are IAEA Safety Series No. 115's for an average adult; Large rows are not flagged.",
            lines, [ActAsync("Chart PDF", () => SafetyChoices.SaveSheet("Save Technique Chart", SafetySheet.FileName("Technique chart", DateTime.Today, c.Title), () => Sheet(c, unitName)))]);
    }

    private static string Technique(TechniqueRow row) =>
        $"{SafetyChoices.Show(row.Kv, "0.#")} kV, {SafetyChoices.Show(row.Mas)} mAs, SID {SafetyChoices.Show(row.SidCm, "0.#")} cm, {(row.Grid ? "grid" : "no grid")}" +
        (row.ThicknessCm is { } t ? $", {SafetyChoices.Show(t, "0.#")} cm" : "");

    /// <summary>The chart for the room: one table row per chart row with its entrance dose.</summary>
    internal static Sheet Sheet(TechniqueChart c, string? unitName)
    {
        var cells = TechniqueCharts.Evaluate(c).Select(r => SafetySheet.Row(r.Row.BodyPart, r.Row.Size, SafetyChoices.Show(r.Row.ThicknessCm, "0.#"), SafetyChoices.Show(r.Row.Kv, "0.#"),
            SafetyChoices.Show(r.Row.Mas), SafetyChoices.Show(r.Row.SidCm, "0.#"), r.Row.Grid ? "Yes" : "No", SafetyChoices.Show(r.EsdMgy, "0.##"))).ToList();
        return new Sheet("Technique chart", c.Title, string.Join(" · ", new[] { unitName, c.Receptor }.Where(s => !string.IsNullOrWhiteSpace(s))),
            [new SheetSection("Techniques", Columns: ["View", "Size", "Thickness (cm)", "kV", "mAs", "SID (cm)", "Grid", "ESD (mGy)"], Cells: cells)],
            Notes:
            [
                $"Entrance surface dose estimated from the measured output ({TechniqueCharts.OutputsText(c.Outputs)} mGy/mAs at {SafetyChoices.Show(c.OutputDistanceCm, "0.#")} cm) " +
                $"by the inverse square law to the skin, times a backscatter factor of {SafetyChoices.Show(c.BackscatterFactor, "0.##")}.",
                "Adjust for the patient; use the lowest technique that gives a diagnostic image." + (string.IsNullOrWhiteSpace(c.Notes) ? "" : " " + c.Notes)
            ], Landscape: false);
    }
}
