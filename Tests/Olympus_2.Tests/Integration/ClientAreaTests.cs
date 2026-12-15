using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Testing;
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
