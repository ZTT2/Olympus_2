using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>Regulator inspections (Q96): each inspection and its citations, with the day the response is due. An open citation joins the Regulatory clock on the Dashboard.</summary>
public sealed class InspectionsTabViewModel : ComplianceTabViewModel
{
    private readonly Func<DateTime> _today;
    private Dictionary<string, int> _sites = [];
    private readonly Dictionary<int, Inspection> _byId = [];

    public InspectionsTabViewModel(Func<DateTime>? today = null) : base("Inspections")
    {
        _today = today ?? (() => DateTime.Today);
        Fields.Add(new ComplianceField("Site", FieldKind.Choice) { StartsEmpty = true });
        Fields.Add(new ComplianceField("Inspection date", FieldKind.Date));
        Fields.Add(new ComplianceField("Agency"));
        Fields.Add(new ComplianceField("Inspector"));
        Fields.Add(new ComplianceField("Scope"));
        Fields.Add(new ComplianceField("Outcome"));
        Fields.Add(new ComplianceField("Notes"));
        Fields.Add(new ComplianceField("Citation reference", hint: "Fill the citation fields to add a citation to the inspection you add, or choose Add Citation on a line."));
        Fields.Add(new ComplianceField("Citation text"));
        Fields.Add(new ComplianceField("Response due", FieldKind.Date));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Inspections by a regulator and the citations they gave, with the day each response is due and the proof you sent. " +
                                   "An open citation shows in the Regulatory clock on the Dashboard until you close it.";

    public override string EmptyText => "No inspections yet. Add the first one below: the site and the day of the inspection.";

    protected override IEnumerable<ComplianceRow> Read()
    {
        _sites = SiteNames(null, Sites);
        Field("Site").Choices = _sites.Keys.ToList();
        if (string.IsNullOrEmpty(Field("Site").Text) && _sites.Count == 1) Field("Site").Text = _sites.Keys.First();
        _byId.Clear();
        var today = _today();
        foreach (var inspection in RegulatorInspections.All(Sites))
        {
            _byId[inspection.Id] = inspection;
            var id = inspection.Id;
            yield return new ComplianceRow(id, inspection.Title, string.Join(", ", new[] { inspection.Inspector, inspection.Scope, inspection.Outcome }.Where(s => !string.IsNullOrWhiteSpace(s))),
                inspection.OpenCitations == 0 ? (inspection.Citations == 0 ? "No citations" : "All closed") : $"{inspection.OpenCitations} open", inspection.OpenCitations > 0 ? "Warn" : "Ok",
                Actions: [Act("Add Citation", () => RegulatorInspections.SaveCitation(0, id, Text("Citation reference"), Text("Citation text"), Date("Response due"), null))]);
            foreach (var c in RegulatorInspections.CitationsOf(id))
            {
                var cid = c.Id;
                IReadOnlyList<ComplianceAction> actions = c.Status == RegulatorInspections.ClosedStatus
                    ? [Act("Reopen", () => RegulatorInspections.SetStatus(cid, RegulatorInspections.OpenStatus, null))]
                    : [Act("Response Sent", () => RegulatorInspections.SetStatus(cid, RegulatorInspections.RespondedStatus, today)), Act("Close", () => RegulatorInspections.SetStatus(cid, RegulatorInspections.ClosedStatus, today))];
                var tone = c.Status == RegulatorInspections.ClosedStatus ? "Neutral" : c.DaysLeft(today) is < 0 ? "Bad" : c.Status == RegulatorInspections.OpenStatus ? "Warn" : "Info";
                yield return new ComplianceRow(-cid, (string.IsNullOrWhiteSpace(c.Reference) ? "Citation" : c.Reference!) + ": " + c.Description, c.ResponseDue is { } d ? $"Response due {d:d MMM yyyy}" : "No response day", c.StatusText(today), tone, true, actions, true, false);
            }
        }
    }

    private int SiteId() => _sites.TryGetValue(Text("Site"), out var id) ? id : throw new ArgumentException("Choose the site.");

    protected override void Add()
    {
        var id = RegulatorInspections.SaveInspection(0, SiteId(), Date("Inspection date"), Text("Agency"), Text("Inspector"), Text("Scope"), Text("Outcome"), Text("Notes"));
        if (Text("Citation text").Length > 0) RegulatorInspections.SaveCitation(0, id, Text("Citation reference"), Text("Citation text"), Date("Response due"), null);
    }

    protected override void Change(ComplianceRow row) =>
        RegulatorInspections.SaveInspection(row.Id, SiteId(), Date("Inspection date"), Text("Agency"), Text("Inspector"), Text("Scope"), Text("Outcome"), Text("Notes"));

    protected override void Remove(ComplianceRow row)
    {
        if (row.Id < 0) RegulatorInspections.DeleteCitation(-row.Id);
        else RegulatorInspections.DeleteInspection(row.Id);
    }

    protected override void Fill(ComplianceRow row)
    {
        var i = _byId[row.Id];
        Field("Site").Text = _sites.FirstOrDefault(s => s.Value == i.SiteId).Key;
        Field("Inspection date").Date = i.Date;
        Field("Agency").Text = i.Agency;
        Field("Inspector").Text = i.Inspector;
        Field("Scope").Text = i.Scope;
        Field("Outcome").Text = i.Outcome;
        Field("Notes").Text = i.Notes;
    }
}
