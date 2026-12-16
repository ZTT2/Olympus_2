using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>Manufacturer safety notices (Q43): typed by hand; Olympus finds the units that fit and shows what matched; the person confirms or excludes each unit and tracks the action.</summary>
public sealed class NoticesTabViewModel : ComplianceTabViewModel
{
    private readonly Dictionary<int, SafetyNotice> _byId = [];

    public NoticesTabViewModel() : base("Safety notices")
    {
        Fields.Add(new ComplianceField("Title"));
        Fields.Add(new ComplianceField("Reference", hint: "The manufacturer's notice number."));
        Fields.Add(new ComplianceField("Issuer"));
        Fields.Add(new ComplianceField("Notice date", FieldKind.Date));
        Fields.Add(new ComplianceField("Severity", FieldKind.Choice, SafetyNotices.Severities));
        Fields.Add(new ComplianceField("Make"));
        Fields.Add(new ComplianceField("Model", hint: "End with * to fit every model that starts with it. Leave empty for every model."));
        Fields.Add(new ComplianceField("Software", hint: "Separate several versions with ; or ,. Leave empty for any software."));
        Fields.Add(new ComplianceField("Action required"));
        Fields.Add(new ComplianceField("Details"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Type a manufacturer's notice with the make, model and software it names. Olympus lists the units that fit and says why. " +
                                   "You confirm or exclude each unit and track the action to the end. Nothing is fetched from the internet.";

    public override string EmptyText => "No notices yet. Type the first one below: its title, the make and, if it names them, the model and the software.";

    protected override IEnumerable<ComplianceRow> Read()
    {
        _byId.Clear();
        foreach (var line in SafetyNotices.Lines())
        {
            var n = line.Notice;
            _byId[n.Id] = n;
            var id = n.Id;
            var tone = n.IsClosed ? "Neutral" : line.Open > 0 ? (n.Severity == "Urgent recall" ? "Bad" : "Warn") : "Ok";
            var status = n.IsClosed ? "Closed" : line.Units == 0 ? "No unit fits" : $"{line.Open} open, {line.Done} done";
            IReadOnlyList<ComplianceAction> actions = n.IsClosed
                ? [Act("Reopen", () => SafetyNotices.SetClosed(id, false))]
                : [Act("Find Units", () => SafetyNotices.Refresh(id)), Act("Close", () => SafetyNotices.SetClosed(id, true))];
            yield return new ComplianceRow(id, n.Title, $"{n.Make}" + (string.IsNullOrWhiteSpace(n.Model) ? "" : $" {n.Model}") + (string.IsNullOrWhiteSpace(n.SoftwareText) ? "" : $", software {n.SoftwareText}") + $", {n.Severity}", status, tone, Actions: actions);
            if (n.IsClosed) continue;
            foreach (var unit in SafetyNotices.UnitsOf(id))
            {
                var unitId = unit.Id;
                IReadOnlyList<ComplianceAction> unitActions = unit.IsExcluded
                    ? [Act("Include", () => SafetyNotices.Decide(unitId, SafetyNotices.MatchedState))]
                    :
                    [
                        Act("Confirm", () => SafetyNotices.Decide(unitId, SafetyNotices.Confirmed)),
                        Act("Exclude", () => SafetyNotices.Decide(unitId, SafetyNotices.Excluded)),
                        Act("In Progress", () => SafetyNotices.SetAction(unitId, SafetyNotices.InProgress, null)),
                        Act("Done", () => SafetyNotices.SetAction(unitId, SafetyNotices.Done, null)),
                        Act("Not Needed", () => SafetyNotices.SetAction(unitId, SafetyNotices.NotNeeded, null))
                    ];
                yield return new ComplianceRow(unitId, $"{unit.SiteName}, {unit.UnitLabel}", unit.Reason + (unit.StillMatches ? "" : " (no longer fits)"), unit.StateText,
                    unit.IsExcluded ? "Neutral" : unit.IsOpen ? "Warn" : "Ok", true, unitActions, NoEdit: true);
            }
        }
    }

    protected override string Summarise(IReadOnlyList<ComplianceRow> rows) => rows.Count == 0 ? "" : $"{rows.Count(r => !r.IsChild)} notice{(rows.Count(r => !r.IsChild) == 1 ? "" : "s")}";

    private DateTime? When() => Date("Notice date");

    protected override void Add() => SafetyNotices.Save(0, Text("Reference"), Text("Title"), Text("Issuer"), When(), Text("Severity"), Text("Make"), Text("Model"), Text("Software"), Text("Action required"), Text("Details"));

    protected override void Change(ComplianceRow row) => SafetyNotices.Save(row.Id, Text("Reference"), Text("Title"), Text("Issuer"), When(), Text("Severity"), Text("Make"), Text("Model"), Text("Software"), Text("Action required"), Text("Details"));

    protected override void Remove(ComplianceRow row) => SafetyNotices.Delete(row.Id);

    protected override void Fill(ComplianceRow row)
    {
        var n = _byId[row.Id];
        Field("Title").Text = n.Title;
        Field("Reference").Text = n.Reference;
        Field("Issuer").Text = n.Issuer;
        Field("Notice date").Date = n.NoticeDate;
        Field("Severity").Text = n.Severity;
        Field("Make").Text = n.Make;
        Field("Model").Text = n.Model;
        Field("Software").Text = n.SoftwareText;
        Field("Action required").Text = n.ActionRequired;
        Field("Details").Text = n.Details;
    }
}
