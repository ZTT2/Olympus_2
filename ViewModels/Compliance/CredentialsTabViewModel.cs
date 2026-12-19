using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>Credentials (Q41): each person sees their own; administrators see the team. The warning shows 90 days ahead.</summary>
public sealed class CredentialsTabViewModel : ComplianceTabViewModel
{
    private readonly Func<DateTime> _today;
    private readonly Dictionary<int, CredentialRow> _byId = [];
    private readonly Dictionary<string, int> _people = new(StringComparer.CurrentCultureIgnoreCase);

    public CredentialsTabViewModel(Func<DateTime>? today = null) : base("Credentials")
    {
        _today = today ?? (() => DateTime.Today);
        var me = GlobalConfig.currentUser;
        if (me is { IsAdministrator: true })
            foreach (var user in UserManager.GetUsers().Where(Credentials.Holds)) _people[user.DisplayName] = user.UserId ?? 0;
        else if (me is not null) _people[me.DisplayName] = me.UserId ?? 0;
        Fields.Add(new ComplianceField("Person", FieldKind.Choice, _people.Keys.ToList()));
        Fields.Add(new ComplianceField("Kind", FieldKind.Choice, Credentials.Kinds.Select(k => k.Text).ToList()));
        Fields.Add(new ComplianceField("Title"));
        Fields.Add(new ComplianceField("Issuer"));
        Fields.Add(new ComplianceField("State"));
        Fields.Add(new ComplianceField("Number", hint: "Only you and administrators can read it."));
        Fields.Add(new ComplianceField("Issued", FieldKind.Date));
        Fields.Add(new ComplianceField("Expires", FieldKind.Date));
        Fields.Add(new ComplianceField("Notes"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Board certifications, state registrations and licences, with the days left. " +
                                   "Each person sees their own; administrators see the team. A warning shows 90 days before an expiry.";

    public override string EmptyText => "No credentials yet. Add your first one below: the kind, the title and the day it expires.";

    public override bool CanAdd => Credentials.Holds(GlobalConfig.currentUser);

    private QualificationLetterPanelViewModel? _letter;

    public override QualificationLetterPanelViewModel? LetterPanel => _letter ??= new QualificationLetterPanelViewModel(_today);

    protected override IEnumerable<ComplianceRow> Read()
    {
        LetterPanel!.SetSites(SiteNames(null, Sites));
        var today = _today();
        _byId.Clear();
        foreach (var row in Credentials.For(GlobalConfig.currentUser))
        {
            _byId[row.Id] = row;
            var status = row.StatusOn(today);
            var tone = status switch { CredentialStatus.Expired => "Bad", CredentialStatus.ExpiringSoon => "Warn", CredentialStatus.Current => "Ok", _ => "Neutral" };
            var detail = $"{row.Person}, {row.KindText}" + (string.IsNullOrWhiteSpace(row.Issuer) ? "" : $", {row.Issuer}");
            yield return new ComplianceRow(row.Id, row.Title, detail, row.ExpiryText(today), tone);
        }
    }

    private int PersonId() => _people.TryGetValue(Text("Person"), out var id) ? id : throw new ArgumentException("Choose the person.");

    private string KindKey() => Credentials.Kinds.FirstOrDefault(k => k.Text == Text("Kind")).Key ?? "Other";

    protected override void Add() => Credentials.Save(0, PersonId(), KindKey(), Text("Title"), Text("Issuer"), Text("State"), Text("Number"), Date("Issued"), Date("Expires"), Text("Notes"), GlobalConfig.currentUser!);

    protected override void Change(ComplianceRow row) => Credentials.Save(row.Id, PersonId(), KindKey(), Text("Title"), Text("Issuer"), Text("State"), Text("Number"), Date("Issued"), Date("Expires"), Text("Notes"), GlobalConfig.currentUser!);

    protected override void Remove(ComplianceRow row) => Credentials.Delete(row.Id, GlobalConfig.currentUser!);

    protected override void Fill(ComplianceRow row)
    {
        var c = _byId[row.Id];
        Field("Person").Text = _people.FirstOrDefault(p => p.Value == c.UserId).Key;
        Field("Kind").Text = c.KindText;
        Field("Title").Text = c.Title;
        Field("Issuer").Text = c.Issuer;
        Field("State").Text = c.State;
        Field("Number").Text = c.Number;
        Field("Issued").Date = c.Issued;
        Field("Expires").Date = c.Expiry;
        Field("Notes").Text = c.Notes;
    }
}
