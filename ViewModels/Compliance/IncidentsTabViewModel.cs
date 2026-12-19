using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.RadiationSafety;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// The radiation incident log (B3.18): incidents and near misses per site with the facts, a dose estimate and the dose report it came from, the reporting
/// clock of the rule it falls under, a checklist of steps, a letter draft and the RSO's close. An open incident's deadlines show in the Regulatory clock.
/// </summary>
public sealed class IncidentsTabViewModel : ComplianceTabViewModel
{
    public const string NoUnit = "No unit", NoReport = "No dose report";

    private readonly Func<DateTime> _now;
    private Dictionary<string, int> _sites = [];
    private Dictionary<string, (int Id, int SiteId)> _units = [];
    private Dictionary<string, int> _reports = [];
    private readonly Dictionary<int, RadiationIncident> _byId = [];

    public IncidentsTabViewModel(Func<DateTime>? now = null) : base("Incidents")
    {
        _now = now ?? (() => DateTime.Now);
        Fields.Add(new ComplianceField("Site", FieldKind.Choice) { StartsEmpty = true });
        Fields.Add(new ComplianceField("Unit", FieldKind.Choice));
        Fields.Add(new ComplianceField("Kind of event", FieldKind.Choice, RadiationIncidents.Kinds) { StartsEmpty = true });
        Fields.Add(new ComplianceField("What happened", hint: "A few words, no patient name or record number. It names the incident everywhere."));
        Fields.Add(new ComplianceField("Day of the event", FieldKind.Date));
        Fields.Add(new ComplianceField("Day discovered", FieldKind.Date));
        Fields.Add(new ComplianceField("Time discovered", hint: "24-hour, for example 14:30. The reporting clock starts at discovery."));
        Fields.Add(new ComplianceField("Facts", FieldKind.LongText, hint: "What happened, in order. No patient name, date of birth or record number."));
        Fields.Add(new ComplianceField("People told", hint: "For example referring physician, patient, RSO, with the day."));
        Fields.Add(new ComplianceField("Dose estimate", hint: "For example skin dose 4.2 Gy, fetal dose below 1 mGy, with the method."));
        Fields.Add(new ComplianceField("Dose report", FieldKind.Choice));
        Fields.Add(new ComplianceField("Reporting rule", FieldKind.Choice, RadiationIncidents.Rules.Select(r => r.Label).ToList()));
        Fields.Add(new ComplianceField("State rule citation", hint: "Only for State or other rule: the state's section, from Resources › Regulations."));
        Fields.Add(new ComplianceField("Hours to the first notice", hint: "Only for State or other rule. Empty when the rule asks for no quick notice."));
        Fields.Add(new ComplianceField("Days to the written report", hint: "Only for State or other rule."));
        Fields.Add(new ComplianceField("Root cause", FieldKind.LongText));
        Fields.Add(new ComplianceField("Corrective actions", FieldKind.LongText));
        Fields.Add(new ComplianceField("RSO who closes it", hint: "Needed to close: the RSO's name as signed on paper."));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Incidents and near misses at client sites, with the facts, the dose estimate and the reporting rule they fall under. " +
                                   "The clock counts from discovery; open deadlines show in the Regulatory clock on the Dashboard. Never type a patient's name here.";

    public override string EmptyText => "No incidents logged. Add one below when something happens: the site, what happened and when it was discovered.";

    protected override bool StaysOpenAfterSave => true;

    protected override string? DeleteQuestion(ComplianceRow row) => $"Delete the incident {row.Title}? An incident is evidence: only an administrator can, and it is gone for good.";

    protected override IEnumerable<ComplianceRow> Read()
    {
        _sites = SiteNames(null, Sites);
        Field("Site").Choices = _sites.Keys.ToList();
        _units = SafetyChoices.Units(Sites);
        Field("Unit").Choices = [NoUnit, .. _units.Keys];
        _reports = DoseReports.ForSites(Sites?.ToList())
            .Where(r => r.Id is not null)
            .ToDictionary(r => $"{r.ExamDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} · {r.ExamType} · report {r.Id}", r => r.Id!.Value);
        Field("Dose report").Choices = [NoReport, .. _reports.Keys];
        _byId.Clear();
        var now = _now();
        var names = _sites.ToDictionary(s => s.Value, s => s.Key);
        foreach (var incident in RadiationIncidents.ForSites(Sites))
        {
            _byId[incident.Id] = incident;
            var id = incident.Id;
            var next = RadiationIncidents.NextDue(incident);
            var (status, tone) = incident.IsClosed ? ("Closed", "Neutral")
                : next is null ? ("Open", "Info")
                : next.Due < now ? ("Overdue", "Bad")
                : (next.Due - now).TotalDays <= 2 ? ($"Due in {RadiationIncidents.Countdown(next.Due, now)}", "Warn")
                : ($"Due in {RadiationIncidents.Countdown(next.Due, now)}", "Info");
            var detail = string.Join(" · ", new[]
            {
                names.GetValueOrDefault(incident.SiteId), incident.Kind, "discovered " + incident.DiscoveredAt.ToString("d MMM yyyy HH:mm", CultureInfo.CurrentCulture),
                next is null ? null : $"{next.What} by {next.Due.ToString("d MMM HH:mm", CultureInfo.CurrentCulture)}"
            }.Where(s => !string.IsNullOrWhiteSpace(s)));
            IReadOnlyList<ComplianceAction> actions = incident.IsClosed && GlobalConfig.currentUser is { IsAdministrator: true }
                ? [Act("Reopen", () => RadiationIncidents.Reopen(id))]
                : [];
            yield return new ComplianceRow(id, $"{incident.Reference}: {incident.Summary}", detail, status, tone, Actions: actions);
        }
    }

    protected override string Summarise(IReadOnlyList<ComplianceRow> rows) =>
        rows.Count == 0 ? "" : $"{rows.Count(r => r.Status != "Closed")} open, {rows.Count(r => r.Status == "Closed")} closed";

    private (int Site, int? Unit) Where()
    {
        if (!_sites.TryGetValue(Text("Site"), out var site)) throw new ArgumentException("Choose the site.");
        if (!_units.TryGetValue(Text("Unit"), out var unit)) return (site, null);
        if (unit.SiteId != site) throw new ArgumentException("That unit is at another site. Choose a unit of the site, or No unit.");
        return (site, unit.Id);
    }

    private DateTime? Discovered()
    {
        if (Date("Day discovered") is not { } day) return null;
        var time = Text("Time discovered");
        if (time.Length == 0) return day.Date;
        return TimeSpan.TryParse(time, CultureInfo.InvariantCulture, out var at) && at >= TimeSpan.Zero && at < TimeSpan.FromDays(1)
            ? day.Date + at
            : throw new ArgumentException("Type the time discovered as hours and minutes, for example 14:30.");
    }

    private string RuleKey() => RadiationIncidents.Rules.FirstOrDefault(r => r.Label == Text("Reporting rule"))?.Key ?? RadiationIncidents.NoRuleKey;

    private int Save(int id)
    {
        var (site, unit) = Where();
        var days = SafetyChoices.Number(Text("Days to the written report"), "The days to the written report");
        return RadiationIncidents.Save(id, site, unit, Text("Kind of event"), Date("Day of the event"), Discovered(), Text("What happened"), Text("Facts"), Text("People told"),
            Text("Dose estimate"), _reports.TryGetValue(Text("Dose report"), out var report) ? report : null, RuleKey(), Text("State rule citation"),
            SafetyChoices.Number(Text("Hours to the first notice"), "The hours to the first notice"), days is { } d ? (int)Math.Round(d) : null,
            Text("Root cause"), Text("Corrective actions"));
    }

    protected override void Add() => Added = Save(0);

    protected override void Change(ComplianceRow row) => Save(row.Id);

    protected override void Remove(ComplianceRow row) => RadiationIncidents.Delete(row.Id);

    protected override void Fill(ComplianceRow row)
    {
        var i = _byId[row.Id];
        Field("Site").Text = _sites.FirstOrDefault(s => s.Value == i.SiteId).Key;
        Field("Unit").Text = _units.FirstOrDefault(u => u.Value.Id == i.UnitId).Key ?? NoUnit;
        Field("Kind of event").Text = i.Kind;
        Field("What happened").Text = i.Summary;
        Field("Day of the event").Date = i.EventDate;
        Field("Day discovered").Date = i.DiscoveredAt.Date;
        Field("Time discovered").Text = i.DiscoveredAt.ToString("HH:mm", CultureInfo.InvariantCulture);
        Field("Facts").Text = i.Facts;
        Field("People told").Text = i.PeopleTold;
        Field("Dose estimate").Text = i.DoseEstimate;
        Field("Dose report").Text = _reports.FirstOrDefault(r => r.Value == i.DoseReportId).Key ?? NoReport;
        Field("Reporting rule").Text = RadiationIncidents.Rules.FirstOrDefault(r => r.Key == i.RuleKey)?.Label ?? RadiationIncidents.Rules[0].Label;
        Field("State rule citation").Text = i.CustomCitation;
        Field("Hours to the first notice").Text = SafetyChoices.Show(i.CustomNoticeHours);
        Field("Days to the written report").Text = i.CustomReportDays?.ToString(CultureInfo.CurrentCulture);
        Field("Root cause").Text = i.RootCause;
        Field("Corrective actions").Text = i.Actions;
        Panel = PanelFor(i);
    }

    /// <summary>The rule, its deadlines with buttons to record each, the steps checklist, the letter and the close.</summary>
    internal CompliancePanel PanelFor(RadiationIncident i)
    {
        var now = _now();
        var today = now.Date;
        var id = i.Id;
        var rule = i.Rule;
        var lines = new List<ComplianceResult>();
        var state = Db.QueryFirst("SELECT State FROM Sites WHERE ID = $id", r => r.Str(0), ("$id", i.SiteId));
        var agency = RadiationIncidents.AgencyFor(state, IsMaterials(i.Kind));
        lines.Add(new ComplianceResult(rule.Label + (rule.Citation.Length > 0 ? $" ({rule.Citation})" : ""), rule.Note +
            (agency is null ? "" : $" The site's state agency: {agency}. In an Agreement State its own rule applies; check it under Resources › Regulations.")));
        foreach (var deadline in RadiationIncidents.Deadlines(i))
        {
            var first = deadline.What.StartsWith("First notice", StringComparison.Ordinal);
            var doneOn = first ? i.NotifiedDate : i.ReportSentDate;
            var (status, tone) = deadline.Done ? ($"Done {doneOn:d MMM}", "Ok") : deadline.Due < now ? ($"{RadiationIncidents.Countdown(deadline.Due, now)}", "Bad") : ($"{RadiationIncidents.Countdown(deadline.Due, now)} left", "Warn");
            ComplianceAction? action = i.IsClosed ? null
                : deadline.Done ? Act("Undo", () => Mark(id, first, null))
                : Act(first ? "Notified Today" : "Report Sent Today", () => Mark(id, first, today));
            lines.Add(new ComplianceResult(deadline.What, "Due " + deadline.Due.ToString("dddd d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture), status, tone, action));
        }

        if (!rule.HasClock) lines.Add(new ComplianceResult("No regulator's clock", "Keep the record and its actions; the RSO closes it."));
        foreach (var step in RadiationIncidents.Steps)
        {
            var done = i.StepsDone.Contains(step.Key);
            lines.Add(new ComplianceResult(step.Text, "", done ? "Done" : "To do", done ? "Ok" : "Neutral",
                i.IsClosed || step.Key == "rso" ? null : Act(done ? "Not Done" : "Done", () => RadiationIncidents.SetStep(id, step.Key, !done))));
        }

        if (i.DoseReportId is { } report) lines.Add(new ComplianceResult($"Dose report {report}", "Open it under Dosimetry for the full estimate."));
        IReadOnlyList<ComplianceAction> buttons = i.IsClosed
            ? [ActAsync("Copy Letter", () => CopyLetter(i)), ActAsync("Letter PDF", () => SaveLetter(i))]
            : [ActAsync("Copy Letter", () => CopyLetter(i)), ActAsync("Letter PDF", () => SaveLetter(i)), Act("Close as RSO", () => RadiationIncidents.Close(id, today, Text("RSO who closes it")))];
        var lead = i.IsClosed ? $"Closed {i.ClosedDate:d MMM yyyy} by {i.ClosedBy}." : "Record each notice and step as it is done. Closing needs every step and deadline done and the RSO's name in the form.";
        return new CompliancePanel($"{i.Reference}: reporting and steps", lead, lines, buttons);
    }

    /// <summary>An event with radioactive material (the state's materials program), not x-ray.</summary>
    private static bool IsMaterials(string kind) => kind is "Medical event (therapy or NM dose)" or "Lost or stolen source" or "Contamination or spill";

    private static void Mark(int id, bool first, DateTime? day)
    {
        if (first) RadiationIncidents.MarkNotified(id, day);
        else RadiationIncidents.MarkReportSent(id, day);
    }

    /// <summary>The letter draft to the agency (or the RSO when nothing is reportable): the facts, the dose estimate, the cause and the actions.</summary>
    internal static LetterDraft Letter(RadiationIncident i, string? siteName, string? agency)
    {
        var rule = i.Rule;
        var to = rule.Key == RadiationIncidents.NoRuleKey ? "Radiation Safety Officer" : agency ?? "Radiation control program";
        string Part(string heading, string? text) => string.IsNullOrWhiteSpace(text) ? "" : $"{heading}{Environment.NewLine}{text.Trim()}{Environment.NewLine}{Environment.NewLine}";
        var body = $"Re: {i.Reference}, {i.Kind}, {siteName}{Environment.NewLine}{Environment.NewLine}" +
                   $"This letter reports an event at {siteName}" + (rule.Citation.Length > 0 ? $" under {rule.Citation}" : "") + ". " +
                   $"It happened on {i.EventDate.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)} and was discovered on {i.DiscoveredAt.ToString("d MMMM yyyy 'at' HH:mm", CultureInfo.CurrentCulture)}." +
                   Environment.NewLine + Environment.NewLine +
                   Part("What happened", i.Facts ?? i.Summary) + Part("Who was told", i.PeopleTold) + Part("Dose estimate", i.DoseEstimate) +
                   Part("Root cause", i.RootCause) + Part("Corrective actions", i.Actions) +
                   "No patient is named in this letter; the facility keeps the patient's details and can provide them to the agency on request.";
        return new LetterDraft(to, null, $"Incident report {i.Reference}: {i.Summary}", body);
    }

    private LetterDraft LetterFor(RadiationIncident i)
    {
        var site = Db.QueryFirst("SELECT IFNULL(SiteName, FacilityName), State FROM Sites WHERE ID = $id", r => (Name: r.Str(0), State: r.Str(1)), ("$id", i.SiteId));
        return Letter(i, site.Name, RadiationIncidents.AgencyFor(site.State, IsMaterials(i.Kind)));
    }

    private async Task CopyLetter(RadiationIncident i)
    {
        if (ImageSeriesPicker.MainTopLevel()?.Clipboard is not { } clipboard) throw new InvalidOperationException("Could not reach the clipboard.");
        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, LetterDrafts.CopyText(LetterFor(i)));
    }

    private Task SaveLetter(RadiationIncident i) =>
        ExportService.SaveAsync(null, "Save Incident Letter", LetterDrafts.FileName("Incident letter", DateTime.Today, i.Reference), ExportService.PdfFile,
            () => Task.Run(() => LetterDrafts.Pdf(LetterFor(i), DateTime.Today, PracticeBrandManager.LoadLetterhead())));
}
