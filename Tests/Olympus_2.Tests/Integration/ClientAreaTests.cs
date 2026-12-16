using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// A contact that sees only its area (Q77) in the app: on a computer it shares with staff, every read and write holds the limit; and the editor of
/// an account sets it, keeps it and takes it away.
/// </summary>
public class ClientAreaTests
{
    private static readonly DateTime Today = DateTime.Today;

    [Fact]
    public void The_modality_names_of_the_service_are_the_apps()
    {
        Assert.Equal(Modalities.All.Order(), ModalityNames.All.Order());
        foreach (var name in Modalities.All) Assert.Equal([name], ModalityNames.Covered(name));
    }

    [Fact]
    public void A_limited_contact_sees_and_writes_only_about_its_modalities()
    {
        using var seed = new ClientSiteSeed();
        int ct = seed.Ct.id!.Value, mr = seed.Mr.id!.Value;
        int ctTest = seed.Session(seed.Ct, Today.AddDays(-20)), mrTest = seed.Session(seed.Mr, Today.AddDays(-20));
        int ctVisit = seed.Visit(null, ct, Today.AddDays(4)), mrVisit = seed.Visit(null, mr, Today.AddDays(5)), siteVisit = seed.Visit(seed.Site, null, Today.AddDays(6));
        var now = Today.AddHours(9);
        var plain = Conversations.StartAndSend(seed.Site, "Parking", ClientWrites.MessageConversation, null, null, "For everyone", null, null, now);
        var aboutCt = Conversations.StartAndSend(seed.Site, "CT couch", ClientWrites.MessageConversation, null, null, "About the CT", null, null, now, "CT");
        var aboutMr = Conversations.StartAndSend(seed.Site, "MR door", ClientWrites.MessageConversation, null, null, "About the MR", null, null, now, "MRI");
        var open = seed.AddAccount("open", AccessLevels.Client);
        var limited = seed.AddAccount("limited", AccessLevels.Client, ClientArea.Store(["CT"]));
        IReadOnlySet<int> sites = new HashSet<int> { seed.Site };

        seed.As(open);
        Assert.Equal(2, EquipmentManager.GetUnits().Count);
        Assert.Equal(3, ClientDashboard.Load(sites, null, Today).Visits.Count);
        Assert.Equal(3, Conversations.Read(sites).Conversations.Count);
        var mrRequest = ClientRequests.Add(seed.Site, mr, ClientRequests.Visit, null, null, "MR noise", now);

        seed.As(limited);
        Assert.Equal(ct, Assert.Single(EquipmentManager.GetUnits()).id);
        Assert.Null(EquipmentManager.GetUnit(mr));
        var page = ClientDashboard.Load(sites, null, Today);
        Assert.Equal(ct, Assert.Single(page.Units).Unit.id);
        Assert.Equal(ctTest, Assert.Single(page.Reports).SessionId);
        Assert.Equal([ctVisit], Assert.Single(page.Visits).TaskIds!);
        Assert.Empty(page.Requests!);
        Assert.Equal([aboutCt], Conversations.Read(sites).Conversations.Select(c => c.Id));

        // Nothing about the other unit can be written, however it is asked for.
        Assert.Throws<UnauthorizedAccessException>(() => ClientRequests.Add(seed.Site, mr, ClientRequests.Visit, null, null, null, now));
        Assert.Throws<UnauthorizedAccessException>(() => UnitDownMarks.MarkAsClient(mr, SiteReportWrites.Down, "Quench", now));
        Assert.Throws<UnauthorizedAccessException>(() => ReportDeliveries.AcknowledgeAsClient(mrTest, Today));
        Assert.Throws<UnauthorizedAccessException>(() => VisitAnswers.Answer([mrVisit], ClientWrites.VisitConfirmed, null, null, null, now));
        Assert.Throws<UnauthorizedAccessException>(() => VisitAnswers.Answer([siteVisit], ClientWrites.VisitConfirmed, null, null, null, now));
        Assert.Throws<UnauthorizedAccessException>(() => Conversations.SetModality(aboutMr, "CT", limited));
        ReportDeliveries.AcknowledgeAsClient(ctTest, Today);
        Assert.Equal(1, VisitAnswers.Answer([ctVisit], ClientWrites.VisitConfirmed, null, null, null, now));

        // Its own question about nothing in particular it does see, and the practice may widen a conversation to its modality.
        var own = Conversations.StartAndSend(seed.Site, "Question", ClientWrites.MessageConversation, null, null, "Who is on call?", null, null, now);
        Assert.Contains(own, Conversations.Read(sites).Conversations.Select(c => c.Id));
        seed.As(seed.Admin);
        Conversations.SetModality(plain, "CT", seed.Admin);
        Assert.Contains(AuditTrail.For("Conversation", plain.ToString()), e => e.Field == "Modality" && e.NewValue == "CT");

        // Preview as shows exactly that account's page, from the staff account.
        var preview = ClientDashboard.Load(sites, null, Today, limited);
        Assert.Equal(ct, Assert.Single(preview.Units).Unit.id);
        Assert.DoesNotContain(preview.Requests!, r => r.Id == mrRequest);
        seed.As(limited);
        Assert.Contains(plain, Conversations.Read(sites).Conversations.Select(c => c.Id));
    }

    /// <summary>A save writes only what the user changed: a limit, or a status that staff gave with an answer, can come with a sync while an editor is open.</summary>
    [Fact]
    public void An_open_editor_does_not_bring_back_the_limit_or_the_status_it_was_opened_with()
    {
        using var seed = new ClientSiteSeed();
        seed.As(seed.Admin);
        var id = seed.AddAccount("jo", AccessLevels.Client, ClientArea.Store(["CT"])).UserId!.Value;
        var account = UserManager.GetUser(id)!;
        var unit = EquipmentManager.GetUnit(seed.Ct.id!.Value)!.Clone();
        Olympus_2.Data.Db.Execute("UPDATE Users SET ClientModalities = $m WHERE ID = $id", ("$m", ClientArea.Store(["MRI"])), ("$id", id));
        Olympus_2.Data.Db.Execute("UPDATE Units SET ServiceStatus = $s WHERE ID = $id", ("$s", UnitServiceStatus.OutOfService), ("$id", unit.id));

        account.PhoneNumber = "555 0177";
        UserManager.SaveAccount(account, null, [seed.Site], null, false);
        unit.Room = "9";
        Assert.True(EquipmentManager.EditUnit(unit));

        Assert.Equal(("555 0177", ClientArea.Store(["MRI"])), (UserManager.GetUser(id)!.PhoneNumber, UserManager.GetUser(id)!.ClientModalities));
        Assert.Equal(("9", UnitServiceStatus.OutOfService), (EquipmentManager.GetUnit(unit.id!.Value)!.Room, EquipmentManager.GetUnit(unit.id!.Value)!.ServiceStatus));

        // What the user does change is saved, from the same copies.
        account.ClientModalities = ClientArea.NoLimit;
        UserManager.SaveAccount(account, null, [seed.Site], null, false);
        Assert.Null(ClientAccess.AreaOf(UserManager.GetUser(id)));
        unit.ServiceStatus = null;
        Assert.True(EquipmentManager.EditUnit(unit));
        Assert.True(EquipmentManager.GetUnit(unit.id!.Value)!.IsInService);
    }

    [Fact]
    public void A_merged_unit_is_in_the_area_of_the_unit_that_stays()
    {
        using var seed = new ClientSiteSeed();
        seed.As(seed.Admin);
        var duplicate = seed.AddUnit("SN-MR-2", "MRI", "Signa", "2");   // the MR unit once more
        var test = seed.Session(duplicate, DateTime.Today.AddDays(-30));
        var limited = seed.AddAccount("jo", AccessLevels.Client, ClientArea.Store(["CT"]));
        bool Sees()
        {
            using var connection = Olympus_2.Data.Db.Open();
            var area = ClientAccess.AreaRowsOf(limited)!;
            var (tests, unit) = (area.Shows(connection, "TestSessions", test), area.Shows(connection, "Units", duplicate.id));
            Assert.Equal(tests, unit);
            return unit;
        }
        RecordMerges.Merge(MergeKind.Unit, seed.Mr.id!.Value, duplicate.id!.Value, new Dictionary<string, MergeTake>());
        Assert.False(Sees());
        // The unit that stays gets another modality; the duplicate keeps the old one, and what it holds goes along all the same.
        var kept = EquipmentManager.GetUnit(seed.Mr.id!.Value)!.Clone();
        kept.Modality = "CT";
        Assert.True(EquipmentManager.EditUnit(kept));
        Assert.True(Sees());
    }

    /// <summary>An archived site keeps its signed reports for the client (Q75), in its area only; the search box reads units of archived sites too.</summary>
    [Fact]
    public void The_limit_holds_for_an_archived_site_and_for_the_search_box()
    {
        using var seed = new ClientSiteSeed();
        seed.As(seed.Admin);
        seed.Session(seed.Ct, DateTime.Today.AddDays(-30), acknowledged: true);
        seed.Session(seed.Mr, DateTime.Today.AddDays(-30), acknowledged: true);
        var limited = seed.AddAccount("jo", AccessLevels.Client, ClientArea.Store(["CT"]));
        var sites = new HashSet<int> { seed.Site };
        for (var round = 0; round < 2; round++)
        {
            foreach (var signedIn in new[] { limited, seed.Admin })   // the contact, and staff who preview its pages
            {
                seed.As(signedIn);
                Assert.Equal([seed.Ct.id], ClientDashboard.Load(sites, null, DateTime.Today, limited).Reports.Select(r => r.Unit.id));
                Assert.Equal([seed.Ct.id], SignedReportArchive.Read(limited).Select(r => r.Unit.id));
            }

            seed.As(limited);
            Assert.DoesNotContain(GlobalSearch.BuildIndex().Entries, e => e.Hit.UnitId == seed.Mr.id);
            seed.As(seed.Admin);
            if (round == 0) SiteArchive.Archive(seed.Site, "Closed", DateTime.Now);
        }
    }

    [Fact]
    public void The_editor_sets_keeps_and_takes_away_the_limit_and_the_audit_trail_names_the_modalities()
    {
        using var seed = new ClientSiteSeed();
        var contact = seed.AddAccount("jo", AccessLevels.Client);

        ModalityLimitViewModel Limit() => new(UserManager.GetUser(contact.UserId)!.ClientModalities);
        Assert.Null(Limit().ToStored());

        var limit = Limit();
        limit.IsLimited = true;
        Assert.NotNull(limit.Problem);
        limit.Choices.Single(c => c.Name == "CT").IsSelected = true;
        Assert.Null(limit.Problem);
        var edited = UserManager.GetUser(contact.UserId)!;
        edited.ClientModalities = limit.ToStored();
        UserManager.SaveAccount(edited, null, [seed.Site], null, false);
        Assert.Equal("CT", ClientAccess.AreaText(UserManager.GetUser(contact.UserId)!));
        Assert.Contains(AuditTrail.For("User", contact.UserId!.Value.ToString()), e => e.Field == "ClientModalities" && e.NewValue == "CT");

        // A save from a place that does not know the limit leaves it.
        edited.ClientModalities = null;
        edited.PhoneNumber = "555-0199";
        UserManager.SaveAccount(edited, null, [seed.Site], null, false);
        Assert.Equal("CT", ClientAccess.AreaText(UserManager.GetUser(contact.UserId)!));

        limit = Limit();
        Assert.True(limit.IsLimited);
        limit.IsLimited = false;
        edited.ClientModalities = limit.ToStored();
        UserManager.SaveAccount(edited, null, [seed.Site], null, false);
        Assert.Equal(ClientAccess.EveryModality, ClientAccess.AreaText(UserManager.GetUser(contact.UserId)!));
        Assert.Equal(ClientArea.NoLimit, UserManager.GetUser(contact.UserId)!.ClientModalities);
    }
}
