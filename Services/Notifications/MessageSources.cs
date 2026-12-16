using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services.Notifications;

/// <summary>
/// What the bell's message and request notifications (item 30, D309) and the Messages page are built from, for one account: the
/// conversations of its visible sites, their requests and told follow-ups, the sites (their primary physicist routes a message,
/// D309) and units, the staff accounts, and the practice's answer time in working days (option 11).
/// </summary>
public sealed record MessageSources(
    MessageData Data,
    IReadOnlyList<ClientRequest> Requests,
    IReadOnlyList<TestIssue> FollowUps,
    IReadOnlyDictionary<int, int> FollowUpSites,
    IReadOnlyDictionary<int, Sites> Sites,
    IReadOnlyDictionary<int, Units> Units,
    User Me,
    IReadOnlyList<User> Staff,
    int AnswerDays,
    MessageMarks? Marks = null)
{
    public bool IsClient => ClientAccess.IsClient(Me);

    /// <summary>The account's own flags, unread marks, muted rows and drafts on this computer (MSG.08, MSG.12, MSG.13).</summary>
    public MessageMarks MarksOrEmpty => Marks ?? new MessageMarks();

    /// <summary>The rows of the Messages page for this account.</summary>
    public IReadOnlyList<ConversationEntry> Entries() =>
        ConversationList.Build(Data, Requests, FollowUps, FollowUpSites, Me.UserId, IsClient);

    /// <summary>The site's name ("site" when unknown).</summary>
    public string SiteName(int siteId) => Sites.GetValueOrDefault(siteId)?.Name ?? "site";

    /// <summary>True when the staff account gets the bell for a row (its assignee, else the site's primary physicist, else everyone).</summary>
    public bool IsForMe(ConversationEntry entry) =>
        IsClient || ConversationList.IsForStaff(entry.AssignedUserId, Sites.GetValueOrDefault(entry.SiteId)?.Owner, Me, Staff) || CoverMarkOf(entry) is not null;

    /// <summary>The same routing for something about a site that is no conversation (a unit its site marked down, Q76).</summary>
    public bool IsForMe(int siteId) => !IsClient
        && (ConversationList.IsForStaff(null, Sites.GetValueOrDefault(siteId)?.Owner, Me, Staff) || Cover.MarkFor(Sites.GetValueOrDefault(siteId)?.Owner) is not null);

    /// <summary>The colleagues the account covers for (Q16).</summary>
    public Models.Planning.CoverSet Cover { get; init; } = Models.Planning.CoverSet.None;

    /// <summary>"Cover for Dana Reyes" when the row is a covered colleague's (assigned to them, or at their site and assigned to nobody), else null.</summary>
    public string? CoverMarkOf(ConversationEntry entry) => entry.AssignedUserId is { } assigned ? Cover.MarkFor(assigned)
        : Cover.MarkFor(Sites.GetValueOrDefault(entry.SiteId)?.Owner);

    /// <summary>Reads everything for <paramref name="me"/> (any thread; throws on a database error).</summary>
    public static MessageSources Read(User me, MessageMarkStore? marks = null)
    {
        marks ??= MessageMarkStore.Default;
        ArgumentNullException.ThrowIfNull(me);
        var visible = ClientAccess.VisibleSiteIds(me);
        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is { } id && (visible is null || visible.Contains(id)))
            .GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First());
        var units = EquipmentManager.GetUnits().Where(u => u.id is not null && u.SiteID is { } site && sites.ContainsKey(site) && ClientAccess.InArea(me, u.Modality))
            .GroupBy(u => u.id!.Value).ToDictionary(g => g.Key, g => g.First());
        // Told follow-ups of a test (not of a verification or a QC record): the ones a client account sees (option 12).
        var followUps = TestIssues.Get(includeResolved: true)
            .Where(i => i.NotifiedDate is not null && i.SessionId != 0 && units.ContainsKey(i.UnitId)).ToList();
        var followUpSites = followUps.ToDictionary(i => i.Id, i => units[i.UnitId].SiteID!.Value);
        var staff = ClientAccess.IsClient(me) ? [] : UserManager.GetUsers().Where(u => u.CanUsePhysicistApplications).ToList();
        return new MessageSources(Conversations.Read(visible, me), ClientRequests.ForSites(visible, me), followUps, followUpSites, sites, units, me, staff,
            MessageAnswerTime.Days(), me.UserId is { } id ? marks.Load(id) : null) { Cover = Models.Planning.WorkCoverStore.For(me, DateTime.Today) };
    }
}
