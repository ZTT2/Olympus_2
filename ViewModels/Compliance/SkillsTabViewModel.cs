using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>Team skills (Q97): who is qualified for which modality or test. Planning shows the qualified people with the reason; it never blocks a choice. Administrators fill it in.</summary>
public sealed class SkillsTabViewModel : ComplianceTabViewModel
{
    private readonly Func<DateTime> _today;
    private readonly Dictionary<string, int> _people = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly Dictionary<int, TeamSkill> _byId = [];

    public SkillsTabViewModel(Func<DateTime>? today = null) : base("Skills")
    {
        _today = today ?? (() => DateTime.Today);
        foreach (var user in UserManager.GetUsers().Where(u => u.CanUsePhysicistApplications)) _people[user.DisplayName] = user.UserId ?? 0;
        Fields.Add(new ComplianceField("Person", FieldKind.Choice, _people.Keys.OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase).ToList()));
        Fields.Add(new ComplianceField("Modality", FieldKind.Choice, ModalityGroup.All.Select(g => g.Name).ToList()));
        Fields.Add(new ComplianceField("Test", hint: "Leave empty to qualify the person for the whole modality."));
        Fields.Add(new ComplianceField("Qualified on", FieldKind.Date));
        Fields.Add(new ComplianceField("Signed off by"));
        Fields.Add(new ComplianceField("Review on", FieldKind.Date));
        Fields.Add(new ComplianceField("Notes"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Who is qualified for which modality, or for one test of it. When you plan a visit, Olympus suggests the qualified people and says why. It never stops you choosing someone else.";

    public override string EmptyText => "No skills entered, so planning suggests nobody and works as before. An administrator adds the first one below.";

    public override bool CanAdd => GlobalConfig.currentUser is { IsAdministrator: true };

    protected override IEnumerable<ComplianceRow> Read()
    {
        _byId.Clear();
        var today = _today();
        var names = _people.ToDictionary(p => p.Value, p => p.Key);
        foreach (var s in TeamSkills.All())
        {
            _byId[s.Id] = s;
            var due = s.IsDueForReview(today);
            yield return new ComplianceRow(s.Id, $"{names.GetValueOrDefault(s.UserId, "(former colleague)")}, {s.Modality}" + (s.TestKey.Length > 0 ? $", {s.TestKey}" : ""),
                (s.Qualified is { } q ? $"Qualified {q:d MMM yyyy}" : "No date") + (string.IsNullOrWhiteSpace(s.SignedOffBy) ? "" : $", signed off by {s.SignedOffBy}"),
                s.ReviewDate is { } r ? (due ? $"Review was due {r:d MMM yyyy}" : $"Review {r:d MMM yyyy}") : "No review day", due ? "Warn" : "Ok");
        }
    }

    private int PersonId() => _people.TryGetValue(Text("Person"), out var id) ? id : throw new ArgumentException("Choose the person.");

    protected override void Add() => TeamSkills.Save(PersonId(), Text("Modality"), Text("Test"), Date("Qualified on"), Text("Signed off by"), Date("Review on"), Text("Notes"));

    protected override void Change(ComplianceRow row) => Add();

    protected override void Remove(ComplianceRow row) => TeamSkills.Delete(row.Id);

    protected override void Fill(ComplianceRow row)
    {
        var s = _byId[row.Id];
        Field("Person").Text = _people.FirstOrDefault(p => p.Value == s.UserId).Key;
        Field("Modality").Text = s.Modality;
        Field("Test").Text = s.TestKey;
        Field("Qualified on").Date = s.Qualified;
        Field("Signed off by").Text = s.SignedOffBy;
        Field("Review on").Date = s.ReviewDate;
        Field("Notes").Text = s.Notes;
    }
}
