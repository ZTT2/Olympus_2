using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.RadiationSafety;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// In-room scatter maps (B3.20): the air kerma around the table of a fluoroscopy, C-arm, portable or radiography room from measured readings or the NCRP 147
/// model, drawn as bands with isodose lines, with the staff positions and their values, and a poster for the room.
/// </summary>
public sealed class ScatterMapsTabViewModel : ComplianceTabViewModel
{
    public const string MeasuredText = "Measured readings", ModelText = "NCRP 147 model";

    private Dictionary<string, (int Id, int SiteId)> _units = [];
    private readonly Dictionary<int, ScatterMap> _byId = [];

    /// <summary>The rooms a scatter map is for: fluoroscopy rooms, C-arms and cath labs, portables and radiography rooms.</summary>
    internal static bool IsScatterUnit(string? modality) => Modalities.Normalize(modality) is Modalities.FluoroRoom or Modalities.FluoroCArm or Modalities.FluoroMiniCArm
        or Modalities.FluoroCathLab or Modalities.XRayPortable or Modalities.XRayRoom;

    public ScatterMapsTabViewModel() : base("Scatter Maps")
    {
        Fields.Add(new ComplianceField("Unit", FieldKind.Choice) { StartsEmpty = true, EmptyChoices = "No fluoroscopy, C-arm, portable or radiography unit at these sites." });
        Fields.Add(new ComplianceField("Title", hint: "The room, for example Cath lab 2."));
        Fields.Add(new ComplianceField("Source", FieldKind.Choice, [MeasuredText, ModelText]));
        Fields.Add(new ComplianceField("Room width (m)", hint: "Left to right on the poster."));
        Fields.Add(new ComplianceField("Room length (m)", hint: "Top to bottom on the poster."));
        Fields.Add(new ComplianceField("Patient position (m)", hint: "\"x, y\" from the room's top-left corner: the middle of the irradiated part of the patient."));
        Fields.Add(new ComplianceField("Workload distribution", FieldKind.Choice, ScatterMaps.Distributions) { StartsEmpty = true });
        Fields.Add(new ComplianceField("Patients per week", hint: "Optional: the poster then gives each staff position's weekly value."));
        Fields.Add(new ComplianceField("Reading unit", FieldKind.Choice, ScatterMaps.ReadingUnits));
        Fields.Add(new ComplianceField("Readings", FieldKind.LongText, hint: "Measured only: one per line, \"label: x, y: value\", all with the same technique and phantom."));
        Fields.Add(new ComplianceField("Staff positions", FieldKind.LongText, hint: "One per line, \"name: x, y\", for example Operator: 2.4, 3.1."));
        Fields.Add(new ComplianceField("Notes", hint: "For example the technique and phantom of the readings."));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Map the scatter around the table of a fluoroscopy, C-arm, portable or radiography room, from survey readings round a phantom or from the " +
                                   "NCRP Report No. 147 model, with where the staff stand. Values are unshielded air kerma: no apron, ceiling shield or table drape. The poster prints for the room.";

    public override string EmptyText => "No scatter maps yet. Add one below: the unit, the room's size, where the patient lies, and readings or the model.";

    protected override bool StaysOpenAfterSave => true;

    protected override IEnumerable<ComplianceRow> Read()
    {
        _units = SafetyChoices.Units(Sites, IsScatterUnit);
        Field("Unit").Choices = _units.Keys.ToList();
        _byId.Clear();
        foreach (var (map, _) in ScatterMaps.ForSites(Sites))
        {
            _byId[map.Id] = map;
            var unit = _units.FirstOrDefault(u => u.Value.Id == map.UnitId).Key ?? "Unit not in these sites";
            var source = map.IsMeasured ? map.Points.Count.Plural("reading") : $"NCRP 147, {map.Distribution}";
            var hasValues = ScatterMaps.ValueAt(map, map.CentreX + 1, map.CentreY) is not null;
            yield return new ComplianceRow(map.Id, map.Title, $"{unit} · {source} · {map.Staff.Count.Plural("staff position")}", hasValues ? "Ready" : "No readings",
                hasValues ? "Ok" : "Warn");
        }
    }

    private int Save(int id)
    {
        if (!_units.TryGetValue(Text("Unit"), out var unit)) throw new ArgumentException("Choose the unit.");
        var points = ScatterMaps.ParsePoints(Text("Readings"), out var problem);
        if (problem is not null) throw new ArgumentException(problem);
        var staff = ScatterMaps.ParseStaff(Text("Staff positions"), out problem);
        if (problem is not null) throw new ArgumentException(problem);
        var centre = ScatterMaps.ParseStaff("c: " + Text("Patient position (m)"), out problem) is [var c] && problem is null
            ? c
            : throw new ArgumentException("Type the patient position as \"x, y\" in metres from the room's top-left corner, for example 2.5, 3.");
        var source = Text("Source") == ModelText ? ScatterMaps.Model : ScatterMaps.Measured;
        if (source == ScatterMaps.Measured && points.Count == 0) throw new ArgumentException("Type at least one reading, or choose the NCRP 147 model.");
        return ScatterMaps.Save(id, unit.Id, Text("Title"), source, SafetyChoices.Number(Text("Room width (m)"), "The room width") ?? 0,
            SafetyChoices.Number(Text("Room length (m)"), "The room length") ?? 0, centre.X, centre.Y, Text("Workload distribution"),
            SafetyChoices.Number(Text("Patients per week"), "The patients per week"), Text("Reading unit"), points, staff, Text("Notes"));
    }

    protected override void Add() => Added = Save(0);

    protected override void Change(ComplianceRow row) => Save(row.Id);

    protected override void Remove(ComplianceRow row) => ScatterMaps.Delete(row.Id);

    protected override void Fill(ComplianceRow row)
    {
        var m = _byId[row.Id];
        Field("Unit").Text = _units.FirstOrDefault(u => u.Value.Id == m.UnitId).Key;
        Field("Title").Text = m.Title;
        Field("Source").Text = m.IsMeasured ? MeasuredText : ModelText;
        Field("Room width (m)").Text = SafetyChoices.Show(m.RoomWidth, "0.##");
        Field("Room length (m)").Text = SafetyChoices.Show(m.RoomLength, "0.##");
        Field("Patient position (m)").Text = string.Create(CultureInfo.InvariantCulture, $"{m.CentreX:0.##}, {m.CentreY:0.##}");
        Field("Workload distribution").Text = m.Distribution ?? "";
        Field("Patients per week").Text = SafetyChoices.Show(m.PatientsPerWeek, "0.#");
        Field("Reading unit").Text = m.ReadingUnit;
        Field("Readings").Text = ScatterMaps.PointsText(m.Points);
        Field("Staff positions").Text = ScatterMaps.StaffText(m.Staff);
        Field("Notes").Text = m.Notes;
        var png = ScatterMapPicture.Png(m);
        Panel = PanelFor(m, _units.FirstOrDefault(u => u.Value.Id == m.UnitId).Key, png);
    }

    /// <summary>The weekly value at a staff position in mGy, for the model with a workload (µGy per patient × patients ÷ 1000); null otherwise.</summary>
    internal static double? WeeklyMgy(ScatterMap map, double value) => !map.IsMeasured && map.PatientsPerWeek is > 0 and var n ? value * n / 1000 : null;

    internal CompliancePanel PanelFor(ScatterMap m, string? unitName, byte[]? png)
    {
        var lines = new List<ComplianceResult>();
        var levels = ScatterMaps.Levels(m);
        if (levels.Count == 0) lines.Add(new ComplianceResult("Nothing to map", m.IsMeasured ? $"Type readings at least {SafetyChoices.Show(ScatterMaps.MinDistance, "0.0")} m from the patient." : "Choose the workload distribution.", "", "Warn"));
        if (!m.IsMeasured && ScatterMaps.ForwardBackscatterRatio(m.Distribution) is { } ratio)
            lines.Add(new ComplianceResult("Beam-entry side", $"Forward and backscatter make it about {SafetyChoices.Show(ratio, "0.0")} times these side-scatter values (NCRP 147 Table 4.7).", "", "Neutral"));
        foreach (var s in ScatterMaps.StaffValues(m))
            lines.Add(new ComplianceResult(s.Position.Name, $"{SafetyChoices.Show(s.Distance, "0.0")} m from the patient" +
                (WeeklyMgy(m, s.Value) is { } week ? $", {SafetyChoices.Show(week, "0.##")} mGy per week unshielded" : ""), $"{ScatterMapPicture.Number(s.Value)} {m.ValueUnit}", "Info"));
        var lead = m.IsMeasured
            ? $"From {m.Points.Count.Plural("reading")} by the inverse square law from the patient, corrected by direction. Values in {m.ValueUnit}."
            : $"NCRP 147 Table 4.7 leakage and side-scatter air kerma per patient at 1 m ({SafetyChoices.Show(ScatterMaps.ModelAt1M(m.Distribution), "0.#")} µGy for {m.Distribution}), over the distance squared.";
        return new CompliancePanel($"{m.Title}: scatter map", lead + " Unshielded air kerma.", lines,
            [ActAsync("Poster PDF", () => SafetyChoices.SaveSheet("Save Scatter Map Poster", SafetySheet.FileName("Scatter map", DateTime.Today, m.Title), () => Sheet(m, unitName, png)))],
            SafetyChoices.Bitmap(png));
    }

    /// <summary>The poster: the map, the staff positions and how it was made.</summary>
    internal static Sheet Sheet(ScatterMap m, string? unitName, byte[]? png)
    {
        var staff = ScatterMaps.StaffValues(m).Select(s => SafetySheet.Row(s.Position.Name, SafetyChoices.Show(s.Distance, "0.0"), ScatterMapPicture.Number(s.Value),
            WeeklyMgy(m, s.Value) is { } w ? SafetyChoices.Show(w, "0.##") : "")).ToList();
        var sections = new List<SheetSection>();
        if (staff.Count > 0)
            sections.Add(new SheetSection("Where the staff stand", Columns: ["Position", "From patient (m)", m.ValueUnit, m.IsMeasured ? "" : "mGy per week"], Cells: staff));
        return new Sheet("Scatter map", m.Title, unitName, sections, png, Landscape: true, Notes:
        [
            m.IsMeasured
                ? $"Measured: {m.Points.Count.Plural("reading")} round the table ({m.Notes ?? "technique and phantom as recorded"}), each scaled by the inverse square law from the patient and interpolated by direction."
                : $"Modelled: NCRP Report No. 147 Table 4.7, leakage plus side-scatter air kerma per patient at 1 m for {m.Distribution}, over the distance squared.",
            "Unshielded air kerma: a lead apron, thyroid shield, ceiling-mounted shield and table drape lower the dose to staff. Step back: the dose falls with the square of the distance.",
            "The patient is the main source of scatter; it is highest on the side where the beam enters the patient (NCRP Report No. 168).",
            .. ScatterMaps.ForwardBackscatterRatio(m.Distribution) is { } ratio && !m.IsMeasured
                ? new[] { $"Toward the beam-entry side, forward and backscatter make the kerma about {SafetyChoices.Show(ratio, "0.0")} times the side-scatter values on this map (NCRP Report No. 147 Table 4.7)." }
                : []
        ]);
    }
}
