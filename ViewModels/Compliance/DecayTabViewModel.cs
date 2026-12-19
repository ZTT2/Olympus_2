using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.RadiationSafety;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// The decay-in-storage log of client sites (B3.16; 10 CFR 35.92): each sealed container with its nuclide, the planning day after the chosen number of
/// half-lives, the release survey at its surface against background, and its disposal once the labels are removed.
/// </summary>
public sealed class DecayTabViewModel : ComplianceTabViewModel
{
    private readonly Func<DateTime> _today;
    private Dictionary<string, int> _sites = [];
    private readonly Dictionary<int, DecayItem> _byId = [];

    public DecayTabViewModel(Func<DateTime>? now = null) : base("Waste Decay")
    {
        _today = now is null ? () => DateTime.Today : () => now().Date;
        Fields.Add(new ComplianceField("Site", FieldKind.Choice) { StartsEmpty = true });
        Fields.Add(new ComplianceField("Container", hint: "The label or number on the container's tag."));
        Fields.Add(new ComplianceField("Nuclide", FieldKind.Choice, Nuclides()) { StartsEmpty = true, EmptyChoices = "The radionuclide table is empty. Load it under Settings first." });
        Fields.Add(new ComplianceField("Sealed", FieldKind.Date));
        Fields.Add(new ComplianceField("Hold for half-lives", hint: $"Planning only; the survey decides. Empty: {DecayInStorage.DefaultHoldHalfLives}."));
        Fields.Add(new ComplianceField("Release survey date", FieldKind.Date));
        Fields.Add(new ComplianceField("Survey meter", hint: "Name and serial number, on its most sensitive scale (10 CFR 35.92(a)(1))."));
        Fields.Add(new ComplianceField("Background reading"));
        Fields.Add(new ComplianceField("Surface reading", hint: "At the container's surface, nothing shielding it."));
        Fields.Add(new ComplianceField("Reading unit", FieldKind.Choice, DecayInStorage.ReadingUnits));
        Fields.Add(new ComplianceField("Surveyed by"));
        Fields.Add(new ComplianceField("Notes"));
        foreach (var field in Fields) field.Clear();
    }

    /// <summary>The nuclides that may be held for decay: half-life of 120 days or less (10 CFR 35.92(a)).</summary>
    private static List<string> Nuclides() => RadionuclideDataService.All.Where(n => n.HalfLifeHours > 0 && n.HalfLifeHours / 24 <= DecayInStorage.MaxHalfLifeDays)
        .Select(n => n.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

    public override string Lead => "Radioactive waste held for decay at client sites (10 CFR 35.92: half-life of 120 days or less). A container is released when a survey " +
                                   "at its surface can't tell it from background, and disposed of once its radiation labels are removed. Records are kept 3 years.";

    public override string EmptyText => "No containers held. Add one below when it is sealed: the site, its label, the nuclide and the day.";

    protected override bool StaysOpenAfterSave => true;

    protected override string? DeleteQuestion(ComplianceRow row) => $"Delete the container {row.Title}? It is a licence record: only an administrator can.";

    protected override IEnumerable<ComplianceRow> Read()
    {
        _sites = SiteNames(null, Sites);
        Field("Site").Choices = _sites.Keys.ToList();
        Field("Nuclide").Choices = Nuclides();
        _byId.Clear();
        var today = _today();
        var names = _sites.ToDictionary(s => s.Value, s => s.Key);
        foreach (var item in DecayInStorage.ForSites(Sites))
        {
            _byId[item.Id] = item;
            var id = item.Id;
            var halfLife = DecayInStorage.HalfLifeHours(item.Nuclide);
            var state = DecayInStorage.State(item, halfLife, today);
            var until = halfLife is { } h ? DecayInStorage.HoldUntil(item.SealedDate, h, item.HoldHalfLives) : (DateTime?)null;
            var (status, tone) = state switch
            {
                DecayState.Holding => (until is { } u ? $"Hold until {u.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : "Holding", "Info"),
                DecayState.ReadyToSurvey => ("Survey due", "Warn"),
                DecayState.Releasable => ("At background", "Ok"),
                DecayState.AboveBackground => ("Above background", "Bad"),
                _ => ($"Disposed {item.DisposedDate:d MMM yyyy}", "Neutral")
            };
            IReadOnlyList<ComplianceAction> actions = state == DecayState.Releasable ? [Act("Labels Removed, Dispose", () => DecayInStorage.Dispose(id, today, true))] : [];
            var detail = string.Join(" · ", new[] { names.GetValueOrDefault(item.SiteId), item.Nuclide, "sealed " + item.SealedDate.ToString("d MMM yyyy", CultureInfo.CurrentCulture) }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            yield return new ComplianceRow(id, item.Label, detail, status, tone, Actions: actions);
        }
    }

    protected override string Summarise(IReadOnlyList<ComplianceRow> rows) =>
        rows.Count == 0 ? "" : $"{rows.Count(r => !r.Status.StartsWith("Disposed", StringComparison.Ordinal))} held, {rows.Count(r => r.Status is "Survey due" or "At background")} to act on";

    private int Save(int id)
    {
        if (!_sites.TryGetValue(Text("Site"), out var site)) throw new ArgumentException("Choose the site.");
        var halfLives = SafetyChoices.Number(Text("Hold for half-lives"), "The half-lives to hold") is { } n ? (int)Math.Round(n) : DecayInStorage.DefaultHoldHalfLives;
        var saved = DecayInStorage.Save(id, site, Text("Container"), Text("Nuclide"), Date("Sealed"), halfLives, Text("Notes"));
        var background = SafetyChoices.Number(Text("Background reading"), "The background reading");
        var surface = SafetyChoices.Number(Text("Surface reading"), "The surface reading");
        var surveyTyped = Date("Release survey date") is not null || background is not null || surface is not null || Text("Survey meter").Length > 0;
        if (surveyTyped && (id == 0 || _byId.GetValueOrDefault(id)?.DisposedDate is null))
            DecayInStorage.Survey(saved, Date("Release survey date"), Text("Survey meter"), background, surface, Text("Reading unit"), Text("Surveyed by"));
        return saved;
    }

    protected override void Add() => Added = Save(0);

    protected override void Change(ComplianceRow row) => Save(row.Id);

    protected override void Remove(ComplianceRow row) => DecayInStorage.Delete(row.Id);

    protected override void Fill(ComplianceRow row)
    {
        var item = _byId[row.Id];
        Field("Site").Text = _sites.FirstOrDefault(s => s.Value == item.SiteId).Key;
        Field("Container").Text = item.Label;
        Field("Nuclide").Text = item.Nuclide;
        Field("Sealed").Date = item.SealedDate;
        Field("Hold for half-lives").Text = item.HoldHalfLives.ToString(CultureInfo.CurrentCulture);
        Field("Release survey date").Date = item.SurveyDate;
        Field("Survey meter").Text = item.Instrument;
        Field("Background reading").Text = SafetyChoices.Show(item.Background);
        Field("Surface reading").Text = SafetyChoices.Show(item.Surface);
        Field("Reading unit").Text = item.ReadingUnit;
        Field("Surveyed by").Text = item.SurveyedBy;
        Field("Notes").Text = item.Notes;
        Panel = PanelFor(item, _sites.FirstOrDefault(s => s.Value == item.SiteId).Key);
    }

    /// <summary>The hold, the activity left, the survey's verdict and the record's PDF.</summary>
    internal CompliancePanel PanelFor(DecayItem item, string? siteName)
    {
        var today = _today();
        var halfLife = DecayInStorage.HalfLifeHours(item.Nuclide);
        var lines = new List<ComplianceResult>();
        if (halfLife is { } h)
        {
            var until = DecayInStorage.HoldUntil(item.SealedDate, h, item.HoldHalfLives);
            var left = DecayInStorage.FractionLeft(item.HoldHalfLives);
            lines.Add(new ComplianceResult($"Hold {item.HoldHalfLives} half-lives of {SafetyChoices.Show(h / 24, "0.##")} days",
                $"Until {until.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}: {SafetyChoices.Show(left * 100, "0.###")} % of the activity left.",
                today >= until ? "Hold over" : $"{(until - today).Days} d left", today >= until ? "Ok" : "Info"));
        }
        else lines.Add(new ComplianceResult("Half-life not known", $"{item.Nuclide} is not in the radionuclide table: the planning day can't be worked out.", "Check", "Warn"));

        if (item.SurveyDate is { } surveyed && item.Background is { } bg && item.Surface is { } surface)
        {
            var at = DecayInStorage.AtBackground(bg, surface);
            lines.Add(new ComplianceResult($"Release survey {surveyed.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}",
                $"Surface {SafetyChoices.Show(surface)} {item.ReadingUnit}, background {SafetyChoices.Show(bg)} {item.ReadingUnit}, {item.Instrument}" +
                (at ? "" : ". Hold it longer and survey again."), at ? "At background" : "Above background", at ? "Ok" : "Bad"));
        }
        else lines.Add(new ComplianceResult("Release survey", "Not done yet. Type it in the form: meter, background and the surface reading.", "To do", "Neutral"));

        lines.Add(item.DisposedDate is { } disposed
            ? new ComplianceResult("Disposed", $"{disposed.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}, radiation labels removed.", "Done", "Ok")
            : new ComplianceResult("Disposal", "After a survey at background, remove or obliterate the radiation labels, then choose Labels Removed, Dispose (10 CFR 35.92(a)(2))."));
        return new CompliancePanel($"{item.Label}: decay and release", null, lines,
            [ActAsync("Record PDF", () => SafetyChoices.SaveSheet("Save Decay-in-Storage Record", SafetySheet.FileName("Decay in storage", today, siteName, item.Label), () => Sheet(item, siteName)))]);
    }

    /// <summary>The decay-in-storage record (10 CFR 35.2092: disposal day, meter, background, surface reading, who surveyed).</summary>
    internal static Sheet Sheet(DecayItem item, string? siteName)
    {
        string Day(DateTime? d) => d?.ToString("d MMMM yyyy", CultureInfo.CurrentCulture) ?? "Not yet";
        var lines = new List<SheetLine>
        {
            new("Container", null, item.Label), new("Nuclide", null, item.Nuclide), new("Sealed", null, Day(item.SealedDate)),
            new("Release survey", null, Day(item.SurveyDate)), new("Survey meter", null, item.Instrument ?? ""),
            new("Background", null, item.Background is { } b ? $"{SafetyChoices.Show(b)} {item.ReadingUnit}" : ""),
            new("Surface reading", null, item.Surface is { } s ? $"{SafetyChoices.Show(s)} {item.ReadingUnit}" : ""),
            new("Surveyed by", null, item.SurveyedBy ?? ""), new("Disposed", null, Day(item.DisposedDate)),
            new("Radiation labels removed", null, item.LabelsRemoved ? "Yes" : "No")
        };
        return new Sheet("Decay-in-storage record", item.Label, siteName, [new SheetSection("Record", lines)],
            Notes: ["10 CFR 35.92: held for decay and disposed of when a surface survey can't tell it from background, with the labels removed. Record kept 3 years (10 CFR 35.2092)."]);
    }
}
