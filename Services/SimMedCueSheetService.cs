using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Models.SimMed;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// The instructor's cue sheet of a scenario as a PDF (SMD.19): one page with the patient, the difficulty, every phase with what
/// it does to the patient, how it moves on, what the team should do (with the usual dose of each drug) and what to say, and the
/// answers the patient may be asked for. For rooms where the screen is shared.
/// </summary>
public static class SimMedCueSheetService
{
    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";

    /// <summary>The lines of one phase on the sheet: entry, triggers, expected actions (with doses) and the cue. Pure, for tests.</summary>
    public static IReadOnlyList<(string Label, string Text)> PhaseLines(Scenario scenario, int index)
    {
        var p = scenario.Phases[index];
        var lines = new List<(string, string)> { ("On entry", ScenarioText.Entry(p.OnEntry)), ("Moves on", ScenarioText.Triggers(scenario, index)) };
        if (p.Expected.Count > 0)
            lines.Add(("Expected", string.Join("; ", p.Expected.Select(e => $"{SimActions.Name(e.ActionKey)} by {SimRunReview.Clock(e.BySeconds)}{Dose(e.ActionKey, scenario.Patient)}"))));
        if (!string.IsNullOrWhiteSpace(p.Cue)) lines.Add(("Say", p.Cue.Trim()));
        return lines;
    }

    /// <summary>" (usual dose 0.5 mg)" for a drug action, the dose worked out for the patient's weight; empty for other actions.</summary>
    public static string Dose(string actionKey, SimPatient patient)
    {
        if (SimDrugs.Find(actionKey) is not { CanBolus: true } d || d.ReferenceBolus <= 0) return string.Empty;
        var unit = DoseUnits.Label(d.BolusUnit);
        var amount = d.ReferenceBolus.ToString("0.###", CultureInfo.CurrentCulture);
        if (!DoseUnits.IsPerKg(d.BolusUnit)) return $" (usual dose {amount} {unit})";
        var total = (d.ReferenceBolus * patient.WeightKg).ToString("0.##", CultureInfo.CurrentCulture);
        return $" (usual dose {amount} {unit}, {total} {unit.Replace("/kg", "", StringComparison.Ordinal)} for {patient.WeightKg:0.#} kg)";
    }

    public static byte[] GeneratePdf(Scenario scenario, ReportLetterhead letterhead)
    {
        TestReportService.Configure();
        using var ms = new MemoryStream();
        var p = scenario.Patient;
        Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.5f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontSize(9).FontColor(Ink).FontFamily("Lato"));
                page.Header().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
                {
                    col.Item().Text("SIM MED · INSTRUCTOR CUE SHEET").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                    col.Item().Text(scenario.Name).FontSize(13).SemiBold();
                    col.Item().Text($"{p.Name}, {p.AgeYears} y, {p.WeightKg.ToString("0.#", CultureInfo.CurrentCulture)} kg" +
                                    (string.IsNullOrWhiteSpace(p.PresentingComplaint) ? "" : " · " + p.PresentingComplaint) +
                                    (string.IsNullOrWhiteSpace(p.Allergies) ? "" : " · Allergies: " + p.Allergies) +
                                    $" · Difficulty: {scenario.Difficulty ?? SimDifficulty.Standard}").FontColor(Muted);
                });
                page.Content().PaddingVertical(8).Column(col =>
                {
                    col.Spacing(8);
                    if (!string.IsNullOrWhiteSpace(scenario.Brief)) col.Item().Text(scenario.Brief);
                    for (var i = 0; i < scenario.Phases.Count; i++)
                    {
                        var index = i;
                        col.Item().BorderLeft(2).BorderColor(Rule).PaddingLeft(6).Column(phase =>
                        {
                            phase.Item().Text($"{index + 1}. {scenario.Phases[index].Name}").SemiBold().FontSize(10);
                            phase.Item().Table(t =>
                            {
                                t.ColumnsDefinition(d =>
                                {
                                    d.ConstantColumn(60);
                                    d.RelativeColumn();
                                });
                                foreach (var (label, text) in PhaseLines(scenario, index))
                                {
                                    t.Cell().PaddingVertical(1).Text(label).FontColor(Muted);
                                    t.Cell().PaddingVertical(1).Text(text);
                                }
                            });
                        });
                    }
                    if (scenario.Questions is { Count: > 0 } questions)
                    {
                        col.Item().PaddingTop(4).Text("IF THE TEAM ASKS").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                        foreach (var q in questions) col.Item().Text(t =>
                        {
                            t.Span(q.Question + " ").SemiBold();
                            t.Span(q.Answer);
                        });
                    }
                });
                page.Footer().Text("A simulated patient: teaching values, not dosing guidance.").FontSize(7).FontColor(Muted);
            }))
            .WithMetadata(new DocumentMetadata
            {
                Title = $"Sim Med cue sheet: {scenario.Name}", Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)"
            })
            .GeneratePdf(ms);
        return ms.ToArray();
    }
}
