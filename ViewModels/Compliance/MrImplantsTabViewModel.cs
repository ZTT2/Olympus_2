using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.RadiationSafety;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// MR Conditional implant checks (B3.17): an implant's labelled conditions compared with every MR unit of the site, and a note for the MR safety officer.
/// Olympus never says a patient may be scanned: it lists what matches, what to check and the scan settings the labelling asks for.
/// </summary>
public sealed class MrImplantsTabViewModel : ComplianceTabViewModel
{
    private Dictionary<string, int> _sites = [];
    private readonly Dictionary<int, MrImplantCheck> _byId = [];

    public MrImplantsTabViewModel() : base("MR Implants")
    {
        Fields.Add(new ComplianceField("Site", FieldKind.Choice) { StartsEmpty = true });
        Fields.Add(new ComplianceField("Implant", hint: "The device, for example a cardiac pacing system or a cochlear implant. Never the patient."));
        Fields.Add(new ComplianceField("Manufacturer"));
        Fields.Add(new ComplianceField("Model number"));
        Fields.Add(new ComplianceField("Static field strengths", hint: "In tesla, as the labelling says, for example 1.5; 3 (a decimal comma works too)."));
        Fields.Add(new ComplianceField("Maximum spatial field gradient", hint: "As the labelling gives it, in the unit chosen below. Empty: none given (the check then says Check)."));
        Fields.Add(new ComplianceField("Gradient unit", FieldKind.Choice, MrImplantChecks.SfgUnits, hint: "1 T/m = 100 G/cm. Saved as T/m."));
        Fields.Add(new ComplianceField("Whole-body SAR limit", hint: "W/kg; empty when not given."));
        Fields.Add(new ComplianceField("Head SAR limit", hint: "W/kg; empty when not given."));
        Fields.Add(new ComplianceField("B1+rms limit", hint: "µT; empty when not given."));
        Fields.Add(new ComplianceField("Operating mode", FieldKind.Choice, MrImplantChecks.Modes));
        Fields.Add(new ComplianceField("Magnet type", FieldKind.Choice, MrImplantChecks.Bores));
        Fields.Add(new ComplianceField("Other conditions", FieldKind.LongText, hint: "Scan time, landmark, coil, temperature rise, wait time after implant: as the labelling says."));
        Fields.Add(new ComplianceField("Labelling source", hint: "The document and its date or revision, for example the MRI manual rev. C."));
        Fields.Add(new ComplianceField("Checked", FieldKind.Date));
        Fields.Add(new ComplianceField("Checked by"));
        Fields.Add(new ComplianceField("Notes"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Type an implant's MR Conditional conditions from its labelling. Olympus compares them with every MR unit at the site " +
                                   "(field strength, spatial field gradient, magnet type from the unit's model) and makes a note for the MR safety officer. It never clears a patient.";

    public override string EmptyText => "No implant checks yet. Add one below: the site, the implant and the field strengths its labelling allows.";

    protected override bool StaysOpenAfterSave => true;

    protected override IEnumerable<ComplianceRow> Read()
    {
        _sites = SiteNames(null, Sites);
        Field("Site").Choices = _sites.Keys.ToList();
        _byId.Clear();
        var names = _sites.ToDictionary(s => s.Value, s => s.Key);
        var magnets = new Dictionary<int, List<MagnetFacts>>();
        foreach (var check in MrImplantChecks.ForSites(Sites))
        {
            _byId[check.Id] = check;
            if (!magnets.TryGetValue(check.SiteId, out var atSite)) magnets[check.SiteId] = atSite = MrImplantChecks.MagnetsAt(check.SiteId);
            var verdicts = atSite.Select(m => MrImplantChecks.Compare(check, m)).ToList();
            var (status, tone) = verdicts.Count == 0 ? ("No MR unit", "Neutral")
                : verdicts.Any(v => v.Overall == ConditionResult.Ok) ? ($"{verdicts.Count(v => v.Overall == ConditionResult.Ok)} of {verdicts.Count} within", "Ok")
                : verdicts.Any(v => v.Overall == ConditionResult.Check) ? ("Check", "Warn")
                : ("None within", "Bad");
            var detail = string.Join(" · ", new[]
            {
                names.GetValueOrDefault(check.SiteId), check.Manufacturer, check.ModelNumber, string.Join(" or ", check.Teslas.Select(t => SafetyChoices.Show(t) + " T")),
                "checked " + check.CheckedDate.ToString("d MMM yyyy", CultureInfo.CurrentCulture)
            }.Where(s => !string.IsNullOrWhiteSpace(s)));
            yield return new ComplianceRow(check.Id, check.Implant, detail, status, tone);
        }
    }

    private int Save(int id)
    {
        if (!_sites.TryGetValue(Text("Site"), out var site)) throw new ArgumentException("Choose the site.");
        return MrImplantChecks.Save(id, site, Text("Implant"), Text("Manufacturer"), Text("Model number"), Text("Static field strengths"),
            MrImplantChecks.ToTeslaPerMetre(SafetyChoices.Number(Text("Maximum spatial field gradient"), "The spatial field gradient"), Text("Gradient unit")), SafetyChoices.Number(Text("Whole-body SAR limit"), "The whole-body SAR"),
            SafetyChoices.Number(Text("Head SAR limit"), "The head SAR"), SafetyChoices.Number(Text("B1+rms limit"), "The B1+rms limit"), Text("Operating mode"), Text("Magnet type"),
            Text("Other conditions"), Text("Labelling source"), Date("Checked"), Text("Checked by"), Text("Notes"));
    }

    protected override void Add() => Added = Save(0);

    protected override void Change(ComplianceRow row) => Save(row.Id);

    protected override void Remove(ComplianceRow row) => MrImplantChecks.Delete(row.Id);

    protected override void Fill(ComplianceRow row)
    {
        var c = _byId[row.Id];
        Field("Site").Text = _sites.FirstOrDefault(s => s.Value == c.SiteId).Key;
        Field("Implant").Text = c.Implant;
        Field("Manufacturer").Text = c.Manufacturer;
        Field("Model number").Text = c.ModelNumber;
        Field("Static field strengths").Text = string.Join("; ", c.Teslas.Select(t => SafetyChoices.Show(t)));
        Field("Maximum spatial field gradient").Text = SafetyChoices.Show(c.MaxSfgTPerM);
        Field("Gradient unit").Text = MrImplantChecks.TeslaPerMetre;
        Field("Whole-body SAR limit").Text = SafetyChoices.Show(c.WholeBodySar);
        Field("Head SAR limit").Text = SafetyChoices.Show(c.HeadSar);
        Field("B1+rms limit").Text = SafetyChoices.Show(c.B1Rms);
        Field("Operating mode").Text = c.OperatingMode;
        Field("Magnet type").Text = c.BoreType;
        Field("Other conditions").Text = c.OtherConditions;
        Field("Labelling source").Text = c.LabelSource;
        Field("Checked").Date = c.CheckedDate;
        Field("Checked by").Text = c.CheckedBy;
        Field("Notes").Text = c.Notes;
        var siteName = _sites.FirstOrDefault(s => s.Value == c.SiteId).Key;
        var verdicts = MrImplantChecks.MagnetsAt(c.SiteId).Select(m => MrImplantChecks.Compare(c, m)).ToList();
        Panel = PanelFor(c, verdicts, siteName);
    }

    private static string Tone(ConditionResult result) => result switch { ConditionResult.Ok => "Ok", ConditionResult.Check => "Warn", _ => "Bad" };

    /// <summary>Each magnet's verdict and lines, the scan settings, and the note.</summary>
    internal CompliancePanel PanelFor(MrImplantCheck c, IReadOnlyList<MagnetVerdict> verdicts, string? siteName)
    {
        var lines = new List<ComplianceResult>();
        if (verdicts.Count == 0) lines.Add(new ComplianceResult("No MR unit at this site", "Add the site's MR units, with their reference model, to compare.", "", "Neutral"));
        foreach (var v in verdicts)
        {
            lines.Add(new ComplianceResult(v.Unit, v.Model is null ? "No reference model: choose one on the unit to compare." : v.Model, v.OverallText, Tone(v.Overall)));
            lines.AddRange(v.Lines.Select(l => new ComplianceResult("    " + l.Condition, $"{l.Magnet}. {l.Why}", l.Result.ToString(), Tone(l.Result))));
        }

        lines.AddRange(MrImplantChecks.ScanSettings(c).Select(s => new ComplianceResult("Scan setting", s)));
        return new CompliancePanel($"{c.Implant} against the site's magnets", "The MR safety officer decides. Keep within every scan setting below; RF limits are set at the scanner.",
            lines, [ActAsync("Note PDF", () => SafetyChoices.SaveSheet("Save MR Implant Note", SafetySheet.FileName("MR implant note", DateTime.Today, siteName, c.Implant),
                () => Sheet(c, verdicts, siteName)))]);
    }

    /// <summary>The note for the MR safety officer.</summary>
    internal static Sheet Sheet(MrImplantCheck c, IReadOnlyList<MagnetVerdict> verdicts, string? siteName)
    {
        var implant = new List<SheetLine>
        {
            new("Implant", null, c.Implant), new("Manufacturer", null, c.Manufacturer ?? ""), new("Model number", null, c.ModelNumber ?? ""),
            new("Static field", null, string.Join(" or ", c.Teslas.Select(t => SafetyChoices.Show(t) + " T"))),
            new("Maximum spatial field gradient", null, c.MaxSfgTPerM is { } g ? MrImplantChecks.Sfg(g) : "Not given"),
            new("Operating mode", null, c.OperatingMode), new("Magnet type", null, c.BoreType), new("Labelling source", null, c.LabelSource ?? "")
        };
        var sections = new List<SheetSection> { new("Labelled conditions", implant.Where(l => l.Result is { Length: > 0 }).ToList()) };
        foreach (var v in verdicts)
            sections.Add(new SheetSection($"{v.Unit}: {v.OverallText}",
                v.Lines.Select(l => new SheetLine(l.Condition, $"{l.Magnet}. {l.Why}", l.Result switch { ConditionResult.Ok => "Ok", ConditionResult.Check => "Check", _ => "No" })).ToList()));
        if (verdicts.Count == 0) sections.Add(new SheetSection("Magnets", [new SheetLine("No MR unit is recorded at this site.")]));
        sections.Add(new SheetSection("Scan settings the labelling asks for", MrImplantChecks.ScanSettings(c).Select(s => new SheetLine(s)).ToList()));
        sections.Add(new SheetSection("Review", [new SheetLine("Checked", null, $"{c.CheckedDate.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}, {c.CheckedBy}"),
            new SheetLine("MR safety officer decision", "Signature and date", "")]));
        return new Sheet("MR Conditional implant note", c.Implant, siteName, sections, Notes:
        [
            "This note compares the labelling as typed with the magnets' data; it does not clear a patient. The MR safety officer and the supervising radiologist decide.",
            "Terms: ASTM F2503; FDA, Testing and Labeling Medical Devices for Safety in the MR Environment (2021). Operating modes: IEC 60601-2-33 (Normal: whole-body SAR ≤ 2 W/kg, " +
            "head SAR ≤ 3.2 W/kg; First Level: whole-body SAR ≤ 4 W/kg). 1 T/m = 100 G/cm. Magnet data: the unit's reference model, from the vendor's MR safety document."
        ]);
    }
}
