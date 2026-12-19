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
/// Nuclear medicine wipe tests and area surveys at client sites (B3.16): the places with their readings, the action levels (the licence's, or the NRC model
/// procedure's suggested levels for the nuclide) and which points are over. A survey prints as a record for the site.
/// </summary>
public sealed class NmSurveysTabViewModel : ComplianceTabViewModel
{
    public const string WipeText = "Wipe test", AreaText = "Area survey", Restricted = "Restricted area", Unrestricted = "Unrestricted area";

    private Dictionary<string, int> _sites = [];
    private readonly Dictionary<int, NmSurvey> _byId = [];

    public NmSurveysTabViewModel() : base("NM Surveys")
    {
        Fields.Add(new ComplianceField("Site", FieldKind.Choice) { StartsEmpty = true });
        Fields.Add(new ComplianceField("Kind", FieldKind.Choice, [WipeText, AreaText]));
        Fields.Add(new ComplianceField("Survey date", FieldKind.Date));
        Fields.Add(new ComplianceField("Area", hint: "For example hot lab, injection room, waiting room."));
        Fields.Add(new ComplianceField("Area type", FieldKind.Choice, [Restricted, Unrestricted]));
        Fields.Add(new ComplianceField("Nuclide", hint: "For example Tc-99m. With the area type it suggests the action level for a wipe test."));
        Fields.Add(new ComplianceField("Instrument", hint: "The well counter or survey meter, with its serial number."));
        Fields.Add(new ComplianceField("Background", hint: "Wipe test: the background count in cpm. Area survey: the background reading."));
        Fields.Add(new ComplianceField("Counter efficiency", hint: "Wipe test only: counts per disintegration for the nuclide, as a fraction (for example 0.75)."));
        Fields.Add(new ComplianceField("Reading unit", FieldKind.Choice, NmSurveys.AreaUnits) { EmptyChoices = "" });
        Fields.Add(new ComplianceField("Action level", hint: "Wipe test in dpm/100 cm², area survey in the reading unit. Empty: the suggested level for the nuclide, when there is one."));
        Fields.Add(new ComplianceField("Points", FieldKind.LongText, hint: "One per line, \"place: reading\" or \"place: reading: action level\". Wipe readings are gross cpm."));
        Fields.Add(new ComplianceField("Surveyed by"));
        Fields.Add(new ComplianceField("Notes"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Wipe tests (removable contamination, net dpm per 100 cm²) and area surveys (dose rate) of the nuclear medicine areas at client sites. " +
                                   "Each point is checked against its action level; the licence's levels win over the suggested ones. Records are kept 3 years (10 CFR 35.2070).";

    public override string EmptyText => "No surveys yet. Add the first one below: the site, the day and one line per point.";

    protected override bool StaysOpenAfterSave => true;

    private readonly NmActionLevelsTabViewModel _levels = new();

    /// <summary>The practice's suggested wipe action levels, under the surveys.</summary>
    public override ComplianceTabViewModel? Below => _levels;

    protected override string? DeleteQuestion(ComplianceRow row) => $"Delete the survey {row.Title}? It is a licence record: only an administrator can.";

    protected override IEnumerable<ComplianceRow> Read()
    {
        _levels.Reload();
        _sites = SiteNames(null, Sites);
        Field("Site").Choices = _sites.Keys.ToList();
        _byId.Clear();
        var names = _sites.ToDictionary(s => s.Value, s => s.Key);
        foreach (var survey in NmSurveys.ForSites(Sites))
        {
            _byId[survey.Id] = survey;
            var over = survey.OverCount;
            var noLevel = survey.Results.Count(r => r.Level is null);
            var (status, tone) = over > 0 ? ($"{over} over", "Bad") : noLevel > 0 ? ("No action level", "Warn") : ("All below", "Ok");
            var detail = string.Join(" · ", new[] { names.GetValueOrDefault(survey.SiteId), survey.Area, survey.Nuclide, survey.Points.Count.Plural("point"), survey.SurveyedBy }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            yield return new ComplianceRow(survey.Id, $"{survey.KindText}, {survey.SurveyDate.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}", detail, status, tone);
        }
    }

    private int Save(int id)
    {
        if (!_sites.TryGetValue(Text("Site"), out var site)) throw new ArgumentException("Choose the site.");
        var points = NmSurveys.ParsePoints(Text("Points"), out var problem);
        if (problem is not null) throw new ArgumentException(problem);
        var kind = Text("Kind") == AreaText ? NmSurveys.Area : NmSurveys.Wipe;
        var level = SafetyChoices.Number(Text("Action level"), "The action level");
        if (level is null && kind == NmSurveys.Wipe) level = NmSurveys.SuggestedLevels(Text("Nuclide"), Text("Area type") != Unrestricted);
        return NmSurveys.Save(id, site, kind, Date("Survey date"), Text("Area"), Text("Nuclide"), Text("Instrument"), SafetyChoices.Number(Text("Background"), "The background"),
            SafetyChoices.Number(Text("Counter efficiency"), "The counter efficiency"), Text("Reading unit"), level, points, Text("Surveyed by"), Text("Notes"));
    }

    protected override void Add() => Added = Save(0);

    protected override void Change(ComplianceRow row) => Save(row.Id);

    protected override void Remove(ComplianceRow row) => NmSurveys.Delete(row.Id);

    protected override void Fill(ComplianceRow row)
    {
        var s = _byId[row.Id];
        Field("Site").Text = _sites.FirstOrDefault(x => x.Value == s.SiteId).Key;
        Field("Kind").Text = s.IsWipe ? WipeText : AreaText;
        Field("Survey date").Date = s.SurveyDate;
        Field("Area").Text = s.Area;
        Field("Nuclide").Text = s.Nuclide;
        Field("Instrument").Text = s.Instrument;
        Field("Background").Text = SafetyChoices.Show(s.Background);
        Field("Counter efficiency").Text = SafetyChoices.Show(s.Efficiency);
        Field("Reading unit").Text = s.IsWipe ? NmSurveys.AreaUnits[0] : s.ReadingUnit;
        Field("Action level").Text = SafetyChoices.Show(s.ActionLevel);
        Field("Points").Text = NmSurveys.PointsText(s.Points);
        Field("Surveyed by").Text = s.SurveyedBy;
        Field("Notes").Text = s.Notes;
        Panel = PanelFor(s, _sites.FirstOrDefault(x => x.Value == s.SiteId).Key);
    }

    /// <summary>Each point with its value and level, the method, and the PDF.</summary>
    internal CompliancePanel PanelFor(NmSurvey s, string? siteName)
    {
        var lines = s.Results.Select(r => new ComplianceResult(r.Point.Location,
            $"{SafetyChoices.Show(r.Value, "0.#")} {s.ResultUnit}" + (r.Level is { } l ? $" (level {SafetyChoices.Show(l, "0.#")})" : "") +
            (s.IsWipe ? $" from {SafetyChoices.Show(r.Point.Reading, "0.#")} cpm gross" : ""),
            r.Level is null ? "No level" : r.Over ? "Over" : "Below", r.Level is null ? "Warn" : r.Over ? "Bad" : "Ok")).ToList();
        var lead = s.IsWipe
            ? $"Net dpm per wipe = (gross cpm − background {SafetyChoices.Show(s.Background ?? 0)} cpm) ÷ efficiency {SafetyChoices.Show(s.Efficiency)}; a wipe covers 100 cm²."
            : $"Readings in {s.ReadingUnit}, compared as read (background {SafetyChoices.Show(s.Background ?? 0)}).";
        if (s.OverCount > 0) lead += " Points over the level: decontaminate, wipe again and record what was done in the notes; tell the RSO.";
        if (s.IsWipe && NmSurveys.SuggestedLevels(s.Nuclide, true) is { } restricted && NmSurveys.SuggestedLevels(s.Nuclide, false) is { } unrestricted)
            lead += $" The practice's levels for {s.Nuclide}: {SafetyChoices.Show(restricted, "#,0")} dpm/100 cm² restricted, {SafetyChoices.Show(unrestricted, "#,0")} unrestricted. " +
                    NmActionLevels.Note;
        return new CompliancePanel($"{s.KindText} results", lead, lines, [ActAsync("Survey PDF", () => SafetyChoices.SaveSheet("Save Survey Record",
            SafetySheet.FileName(s.KindText, s.SurveyDate, siteName, s.Area), () => Sheet(s, siteName)))]);
    }

    /// <summary>The survey record for the site (10 CFR 35.2070: date, instrument, results, who surveyed).</summary>
    internal static Sheet Sheet(NmSurvey s, string? siteName)
    {
        var header = new List<SheetLine>
        {
            new("Site", siteName), new("Area", s.Area), new("Nuclide", s.Nuclide), new("Instrument", s.Instrument),
            new("Background", s.Background is { } b ? $"{SafetyChoices.Show(b)} {(s.IsWipe ? "cpm" : s.ReadingUnit)}" : null),
            new("Surveyed by", s.SurveyedBy)
        };
        if (s.IsWipe) header.Add(new SheetLine("Counter efficiency", SafetyChoices.Show(s.Efficiency)));
        var cells = s.Results.Select(r => SafetySheet.Row(r.Point.Location, s.IsWipe ? SafetyChoices.Show(r.Point.Reading, "0.#") : "", SafetyChoices.Show(r.Value, "0.#"),
            r.Level is { } l ? SafetyChoices.Show(l, "0.#") : "None", r.Level is null ? "No level" : r.Over ? "OVER" : "Below")).ToList();
        string[] columns = s.IsWipe ? ["Place", "Gross cpm", "Net dpm/100 cm²", "Action level", "Result"] : ["Place", "", $"Reading ({s.ReadingUnit})", "Action level", "Result"];
        var notes = new List<string>
        {
            s.IsWipe ? "Net dpm per wipe = (gross cpm − background) ÷ counter efficiency; each wipe covers 100 cm²." : "Dose rate readings with the survey meter, compared as read.",
            "Action levels are the licence's; the practice's suggested levels are only a start (see NUREG-1556 Vol. 9, App. R). Record kept 3 years (10 CFR 35.2070)."
        };
        if (!string.IsNullOrWhiteSpace(s.Notes)) notes.Insert(0, "Notes: " + s.Notes);
        return new Sheet("Nuclear medicine " + s.KindText.ToLowerInvariant(), $"{s.KindText}, {s.SurveyDate.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}", siteName,
            [new SheetSection("Survey", header.Where(h => !string.IsNullOrWhiteSpace(h.Detail)).Select(h => new SheetLine(h.Text, null, h.Detail)).ToList()),
             new SheetSection(s.OverCount > 0 ? $"Points ({s.OverCount} over the action level)" : "Points", Columns: columns, Cells: cells)], Notes: notes);
    }
}
