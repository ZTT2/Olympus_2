using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>Site staff training (Q46): who is trained for which QC checklist. Until a site has a record, QC sign-off offers everybody as before.</summary>
public sealed class TrainingTabViewModel : ComplianceTabViewModel
{
    private readonly Func<DateTime> _today;
    private Dictionary<string, int> _sites = [];
    private readonly Dictionary<int, TrainingRecord> _byId = [];

    public TrainingTabViewModel(Func<DateTime>? today = null) : base("Training")
    {
        _today = today ?? (() => DateTime.Today);
        Fields.Add(new ComplianceField("Site", FieldKind.Choice) { StartsEmpty = true });
        Fields.Add(new ComplianceField("Person"));
        Fields.Add(new ComplianceField("Checklist", FieldKind.Choice, [TrainingLog.AllChecklists, "Daily QC", "Weekly QC"]));
        Fields.Add(new ComplianceField("Trained on", FieldKind.Date));
        Fields.Add(new ComplianceField("Trainer"));
        Fields.Add(new ComplianceField("Lapses on", FieldKind.Date));
        Fields.Add(new ComplianceField("Notes"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Who at a site was trained for which QC checklist, by whom and when it lapses. " +
                                   "Once a site has one record, QC sign-off offers only people with current training, and shows the others with the reason. A site with no record offers everybody, as before.";

    public override string EmptyText => "No training records yet. Add the first one below. Until then, every site offers everybody at QC sign-off.";

    protected override IEnumerable<ComplianceRow> Read()
    {
        _sites = SiteNames(null, Sites);
        Field("Site").Choices = _sites.Keys.ToList();
        if (string.IsNullOrEmpty(Field("Site").Text) && _sites.Count == 1) Field("Site").Text = _sites.Keys.First();
        var today = _today();
        _byId.Clear();
        foreach (var (name, siteId) in _sites)
        {
            var names = TrainingLog.ChecklistNames(siteId);
            Field("Checklist").Choices = names;
            foreach (var r in TrainingLog.ForSite(siteId))
            {
                _byId[r.Id] = r;
                var tone = r.StateOn(today) switch { TrainingState.Lapsed => "Bad", TrainingState.LapsesSoon => "Warn", _ => "Ok" };
                yield return new ComplianceRow(r.Id, $"{r.PersonName}, {r.Checklist}", $"{name}, trained {r.Trained:d MMM yyyy}" + (string.IsNullOrWhiteSpace(r.Trainer) ? "" : $" by {r.Trainer}"), r.StateText(today), tone);
            }
        }
    }

    private int SiteId() => _sites.TryGetValue(Text("Site"), out var id) ? id : throw new ArgumentException("Choose the site.");

    protected override void Add() => TrainingLog.Save(0, SiteId(), Text("Person"), null, Text("Checklist"), Date("Trained on"), Text("Trainer"), Date("Lapses on"), Text("Notes"));

    protected override void Change(ComplianceRow row) => TrainingLog.Save(row.Id, SiteId(), Text("Person"), _byId[row.Id].UserId, Text("Checklist"), Date("Trained on"), Text("Trainer"), Date("Lapses on"), Text("Notes"));

    protected override void Remove(ComplianceRow row) => TrainingLog.Delete(row.Id);

    protected override void Fill(ComplianceRow row)
    {
        var r = _byId[row.Id];
        Field("Site").Text = _sites.FirstOrDefault(s => s.Value == r.SiteId).Key;
        Field("Person").Text = r.PersonName;
        Field("Checklist").Text = r.Checklist;
        Field("Trained on").Date = r.Trained;
        Field("Trainer").Text = r.Trainer;
        Field("Lapses on").Date = r.Expires;
        Field("Notes").Text = r.Notes;
    }
}
