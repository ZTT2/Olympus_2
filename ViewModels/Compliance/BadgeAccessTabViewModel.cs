using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// Who may read the badge doses of which site (Q45): the administrator's list under the badge results. A right is given to one physicist for one site, by an administrator, and goes
/// with a Revoke. A name on a site (its primary physicist) gives none. Only administrators see this list.
/// </summary>
public sealed class BadgeAccessTabViewModel : ComplianceTabViewModel
{
    private Dictionary<string, int> _sites = [];
    private readonly Dictionary<string, int> _people = new(StringComparer.CurrentCultureIgnoreCase);   // "Name (username)" to the account id
    private readonly Dictionary<int, BadgeReader> _byId = [];
    private readonly Dictionary<int, string> _siteOf = [];

    public BadgeAccessTabViewModel() : base("Who reads badge doses")
    {
        Fields.Add(new ComplianceField("Physicist", FieldKind.Choice) { StartsEmpty = true, EmptyChoices = "No physicist account to choose yet. Add a physicist account under Users first." });
        Fields.Add(new ComplianceField("Site", FieldKind.Choice) { StartsEmpty = true });
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "A physicist reads the badge doses of a site only after an administrator gives that person the right for that site. Being named as the site's primary physicist gives none. " +
                                   "After a merge of two sites the right stays on the site that stays.";

    public override string EmptyText => "Nobody has the right yet. Only administrators read badge doses now. Choose a physicist and a site below to give the right.";

    public override string? FormRefusal => GlobalConfig.currentUser is { IsAdministrator: true } ? null : BadgeReaders.Refusal;

    protected override IEnumerable<ComplianceRow> Read()
    {
        var me = GlobalConfig.currentUser;
        if (me is not { IsAdministrator: true }) yield break;
        _sites = SiteNames(null, Sites);
        _people.Clear();
        foreach (var user in UserManager.GetUsers().Where(u => u.AccessLevel == AccessLevels.Physicist)) _people[BadgeReaders.PersonText(user.FirstName, user.LastName, user.Username)] = user.UserId ?? 0;
        Field("Physicist").Choices = _people.Keys.ToList();
        Field("Site").Choices = _sites.Keys.ToList();
        _byId.Clear();
        _siteOf.Clear();
        foreach (var line in BadgeReaders.All(me).Where(l => l.SiteState is not null || _sites.ContainsValue(l.Reader.SiteId)))
        {
            var reader = line.Reader;
            _byId[reader.Id] = reader;
            _siteOf[reader.Id] = line.SiteName + (line.SiteState is null ? "" : $" ({line.SiteState})");
            yield return new ComplianceRow(reader.Id, reader.Person, _siteOf[reader.Id] + (reader.Granted is { } d ? $", given {d:d MMM yyyy}" : "") + (string.IsNullOrWhiteSpace(reader.GrantedBy) ? "" : $" by {reader.GrantedBy}"),
                line.SiteState is null ? "Reads the doses" : $"Site {line.SiteState}: take the right away", line.SiteState is null ? "Neutral" : "Warn", NoEdit: true);
        }
    }

    protected override string Summarise(IReadOnlyList<ComplianceRow> rows) => rows.Count == 0 ? "" : $"{rows.Count} right{(rows.Count == 1 ? "" : "s")} given";

    protected override void Add()
    {
        var person = _people.TryGetValue(Text("Physicist"), out var u) ? u : throw new ArgumentException("Choose the physicist.");
        var site = _sites.TryGetValue(Text("Site"), out var s) ? s : throw new ArgumentException("Choose the site.");
        BadgeReaders.Grant(GlobalConfig.currentUser, site, person);
    }

    protected override void Change(ComplianceRow row) => throw new InvalidOperationException("A right is not changed. Take it away and give it again.");

    protected override string? DeleteQuestion(ComplianceRow row) => _byId.TryGetValue(row.Id, out var r) ? $"Take away the right of {r.Person} to read the badge doses of {_siteOf.GetValueOrDefault(r.Id, "this site")}?" : null;

    protected override void Remove(ComplianceRow row)
    {
        var r = _byId.TryGetValue(row.Id, out var found) ? found : throw new InvalidOperationException("That right no longer exists.");
        BadgeReaders.Revoke(GlobalConfig.currentUser, r.SiteId, r.UserId);
    }

    protected override void Fill(ComplianceRow row) => throw new InvalidOperationException("A right is not changed. Take it away and give it again.");
}
