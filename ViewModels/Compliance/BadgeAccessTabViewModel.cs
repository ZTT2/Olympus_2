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
    private readonly Dictionary<string, int> _people = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly Dictionary<int, BadgeReader> _byId = [];

    public BadgeAccessTabViewModel() : base("Who reads badge doses")
    {
        Fields.Add(new ComplianceField("Physicist", FieldKind.Choice));
        Fields.Add(new ComplianceField("Site", FieldKind.Choice));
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
        foreach (var user in UserManager.GetUsers().Where(u => u.AccessLevel == AccessLevels.Physicist)) _people[user.DisplayName] = user.UserId ?? 0;
        Field("Physicist").Choices = _people.Keys.ToList();
        Field("Site").Choices = _sites.Keys.ToList();
        _byId.Clear();
        foreach (var (name, siteId) in _sites)
            foreach (var reader in BadgeReaders.For(me, siteId))
            {
                _byId[reader.Id] = reader;
                yield return new ComplianceRow(reader.Id, reader.Person, $"{name}" + (reader.Granted is { } d ? $", given {d:d MMM yyyy}" : "") + (string.IsNullOrWhiteSpace(reader.GrantedBy) ? "" : $" by {reader.GrantedBy}"), "Reads the doses", "Neutral", NoEdit: true);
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

    protected override string? DeleteQuestion(ComplianceRow row) => _byId.TryGetValue(row.Id, out var r) ? $"Take away the right of {r.Person} to read the badge doses of this site?" : null;

    protected override void Remove(ComplianceRow row)
    {
        var r = _byId.TryGetValue(row.Id, out var found) ? found : throw new InvalidOperationException("That right no longer exists.");
        BadgeReaders.Revoke(GlobalConfig.currentUser, r.SiteId, r.UserId);
    }

    protected override void Fill(ComplianceRow row) => throw new InvalidOperationException("A right is not changed. Take it away and give it again.");
}
