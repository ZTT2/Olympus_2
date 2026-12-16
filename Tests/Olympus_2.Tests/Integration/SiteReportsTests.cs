using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>What a site reports in the app (QoL D2): unit changes (Q29), a unit that is down (Q76) and a visit rating (Q48).</summary>
public class SiteReportsTests
{
    private static readonly DateTime Today = DateTime.Today;
    private static readonly DateTime Now = Today.AddHours(9);

    private static readonly ReportedUnit NewCt = new("CT", "Example", "Vision 2", "SN-NEW", "4");

    [Fact]
    public void A_reported_unit_changes_the_register_only_when_staff_accept_it()
    {
        using var seed = new ClientSiteSeed();
        var client = seed.AddAccount("jo", AccessLevels.Client);
        Assert.Throws<UnauthorizedAccessException>(() => ClientRequests.ReportUnitChange(seed.Site, SiteReportWrites.UnitAdded, null, NewCt, Today, null, Now));   // staff use the register

        seed.As(client);
        Assert.Throws<ArgumentException>(() => ClientRequests.ReportUnitChange(seed.Site, SiteReportWrites.UnitAdded, null, NewCt with { Make = " " }, Today, null, Now));
        Assert.Throws<ArgumentException>(() => ClientRequests.ReportUnitChange(seed.Site, SiteReportWrites.UnitRemoved, null, null, Today, null, Now));
        var replaced = ClientRequests.ReportUnitChange(seed.Site, SiteReportWrites.UnitReplaced, seed.Ct.id, NewCt, Today.AddDays(-3), "Installed on Friday", Now);
        var removed = ClientRequests.ReportUnitChange(seed.Site, SiteReportWrites.UnitRemoved, seed.Mr.id, null, Today.AddDays(-1), null, Now);
        Assert.Equal(2, EquipmentManager.GetUnits().Count);
        Assert.All(EquipmentManager.GetUnits(), u => Assert.False(u.IsRetired));
        Assert.Throws<UnauthorizedAccessException>(() => ClientRequests.AcceptUnitChange(replaced, client, Today));

        seed.As(seed.Admin);
        Assert.Throws<InvalidOperationException>(() => ClientRequests.Schedule(replaced, seed.Admin, Today));
        var result = ClientRequests.AcceptUnitChange(replaced, seed.Admin, Today);
        var unit = EquipmentManager.GetUnit(result.NewUnitId!.Value)!;
        Assert.Equal(("CT", "Example", "Vision 2", "SN-NEW", "4", seed.Site), (unit.Modality, unit.Make, unit.Model, unit.SerialNumber, unit.Room, unit.SiteID));
        Assert.Null(unit.AcceptanceTestDate);
        var old = EquipmentManager.GetUnit(seed.Ct.id!.Value)!;
        Assert.True(old.IsRetired);
        Assert.Equal((unit.id, Today.AddDays(-3)), (old.ReplacedByUnitID, old.RetiredDate));
        Assert.Equal(SiteReportWrites.Accepted, ClientRequests.Get(replaced)!.Status);
        Assert.Throws<InvalidOperationException>(() => ClientRequests.AcceptUnitChange(replaced, seed.Admin, Today));   // once

        Assert.Equal(seed.Mr.id, ClientRequests.AcceptUnitChange(removed, seed.Admin, Today).RetiredUnitId);
    }

    [Fact]
    public void A_unit_that_staff_added_already_is_found_by_its_serial_number_and_a_missing_one_gets_a_stand_in()
    {
        using var seed = new ClientSiteSeed();
        var client = seed.AddAccount("jo", AccessLevels.Client);
        seed.As(client);
        var known = ClientRequests.ReportUnitChange(seed.Site, SiteReportWrites.UnitAdded, null, NewCt, Today, null, Now);
        var unknown = ClientRequests.ReportUnitChange(seed.Site, SiteReportWrites.UnitAdded, null, NewCt with { SerialNumber = null, Room = null }, Today, null, Now);
        seed.As(seed.Admin);
        var mine = seed.AddUnit("SN-NEW", "CT", "Vision 2", "4");
        Assert.Equal(mine.id, ClientRequests.AcceptUnitChange(known, seed.Admin, Today).NewUnitId);
        var added = EquipmentManager.GetUnit(ClientRequests.AcceptUnitChange(unknown, seed.Admin, Today).NewUnitId!.Value)!;
        Assert.StartsWith("TBC-", added.SerialNumber);
    }

    [Fact]
    public void A_sites_down_mark_shows_at_once_but_only_the_confirmed_one_pauses_the_due_date()
    {
        using var seed = new ClientSiteSeed();
        seed.Session(seed.Ct, Today.AddMonths(-14));   // overdue
        var client = seed.AddAccount("jo", AccessLevels.Client);
        DueItem Due() => TestSchedule.GetSchedule(EquipmentManager.GetUnits().Where(u => u.id == seed.Ct.id).ToList(), EquipmentManager.GetSites(), Today).Single();
        Assert.Equal(DueState.Overdue, Due().State);

        seed.As(client);
        Assert.Throws<ArgumentException>(() => UnitDownMarks.MarkAsClient(seed.Ct.id!.Value, SiteReportWrites.Down, " ", Now));
        Assert.Throws<InvalidOperationException>(() => UnitDownMarks.MarkAsClient(seed.Ct.id!.Value, SiteReportWrites.Back, null, Now));
        UnitDownMarks.MarkAsClient(seed.Ct.id!.Value, SiteReportWrites.Down, "No X-rays", Now);
        Assert.Throws<InvalidOperationException>(() => UnitDownMarks.MarkAsClient(seed.Ct.id!.Value, SiteReportWrites.Down, "Again", Now));

        seed.As(seed.Admin);
        var status = UnitDownMarks.Current()[seed.Ct.id!.Value];
        Assert.Equal(UnitDownState.ReportedDown, status.State);
        Assert.Contains("jo Example", status.Mark.Text);
        Assert.Contains("No X-rays", status.Mark.Text);
        Assert.Equal(DueState.Overdue, Due().State);   // the site can't hide an overdue test
        Assert.Throws<UnauthorizedAccessException>(() => UnitDownMarks.Answer(seed.Ct.id!.Value, SiteReportWrites.Confirmed, null, client, Now));

        UnitDownMarks.Answer(seed.Ct.id!.Value, SiteReportWrites.Confirmed, null, seed.Admin, Now.AddMinutes(5));
        Assert.Equal(UnitDownState.ConfirmedDown, UnitDownMarks.Current()[seed.Ct.id!.Value].State);
        Assert.Equal(DueState.Paused, Due().State);
        Assert.Contains("was due", Due().StateText);

        // The undo, and the way back.
        UnitDownMarks.Answer(seed.Ct.id!.Value, SiteReportWrites.NotDown, null, seed.Admin, Now.AddMinutes(6));
        Assert.Equal(DueState.Overdue, Due().State);
        Assert.Empty(UnitDownMarks.Current());
        seed.As(client);
        UnitDownMarks.MarkAsClient(seed.Ct.id!.Value, SiteReportWrites.Down, "No X-rays", Now.AddMinutes(7));
        UnitDownMarks.MarkAsClient(seed.Ct.id!.Value, SiteReportWrites.Back, "Tube changed", Now.AddMinutes(8));
        seed.As(seed.Admin);
        Assert.Equal(UnitDownState.ReportedBack, UnitDownMarks.Current()[seed.Ct.id!.Value].State);
        UnitDownMarks.Answer(seed.Ct.id!.Value, SiteReportWrites.Returned, null, seed.Admin, Now.AddMinutes(9));
        Assert.Empty(UnitDownMarks.Current());
        Assert.Equal(5 + 1, UnitDownMarks.For(seed.Ct.id!.Value).Count);
    }

    /// <summary>Staff take the unit out of service weeks after the answer: that is their own new decision, and no question to them.</summary>
    [Theory]
    [InlineData(30, false)]
    [InlineData(0, true)]
    public void A_unit_that_staff_set_out_of_service_long_after_the_answer_asks_nothing(int daysLater, bool asks)
    {
        using var seed = new ClientSiteSeed();
        var client = seed.AddAccount("jo", AccessLevels.Client);
        var unit = seed.Ct.id!.Value;
        var answered = DateTime.Now.AddDays(-daysLater);
        seed.As(client);
        UnitDownMarks.MarkAsClient(unit, SiteReportWrites.Down, "No X-rays", answered.AddHours(-1));
        seed.As(seed.Admin);
        UnitDownMarks.Answer(unit, SiteReportWrites.NotDown, null, seed.Admin, answered);
        Assert.Equal(1, EquipmentManager.SetUnitsServiceStatus([unit], UnitServiceStatus.OutOfService));

        Assert.Equal(asks, UnitDownMarks.Current().ContainsKey(unit));
        if (asks) UnitDownMarks.Answer(unit, SiteReportWrites.Confirmed, null, seed.Admin, DateTime.Now);
        else Assert.Throws<InvalidOperationException>(() => UnitDownMarks.Answer(unit, SiteReportWrites.Confirmed, null, seed.Admin, DateTime.Now));
    }

    /// <summary>The answer came in, but the unit stayed Out of service (another edit won): the due date waits, so staff must look at it.</summary>
    [Theory]
    [InlineData(SiteReportWrites.NotDown)]
    [InlineData(SiteReportWrites.Returned)]
    public void A_unit_that_stays_out_of_service_after_an_answer_asks_for_one_again(string answer)
    {
        using var seed = new ClientSiteSeed();
        var client = seed.AddAccount("jo", AccessLevels.Client);
        var unit = seed.Ct.id!.Value;
        seed.As(client);
        UnitDownMarks.MarkAsClient(unit, SiteReportWrites.Down, "No X-rays", Now);
        seed.As(seed.Admin);
        if (answer == SiteReportWrites.Returned) UnitDownMarks.Answer(unit, SiteReportWrites.Confirmed, null, seed.Admin, Now.AddMinutes(1));
        UnitDownMarks.Answer(unit, answer, null, seed.Admin, Now.AddMinutes(2));
        Assert.Empty(UnitDownMarks.Current());
        Olympus_2.Data.Db.Execute("UPDATE Units SET ServiceStatus = $s WHERE ID = $id", ("$s", UnitServiceStatus.OutOfService), ("$id", unit));

        var waiting = UnitDownMarks.Current()[unit];
        Assert.Equal((UnitDownState.StillOutOfService, true), (waiting.State, waiting.NeedsAnswer));
        var row = Assert.Single(DownMarkRow.Read(new Dictionary<int, Units> { [unit] = EquipmentManager.GetUnit(unit)! }, new Dictionary<int, string>()));
        Assert.Contains("is it out of service?", row.Title);
        var dialog = new AnswerDownMarkViewModel(new ShadUI.DialogManager(), seed.Ct, waiting);
        Assert.Equal([SiteReportWrites.Returned, SiteReportWrites.Confirmed], dialog.Choices.Select(c => c.Answer));
        Assert.Contains("the register says that the unit is Out of service", dialog.MarkText);

        seed.As(client);   // the site reads the answer it got, not the practice's loose end
        Assert.DoesNotContain(UnitDownMarks.Current().Values, d => d.NeedsAnswer);
        seed.As(seed.Admin);
        UnitDownMarks.Answer(unit, SiteReportWrites.Returned, null, seed.Admin, Now.AddMinutes(3));
        Assert.True(EquipmentManager.GetUnit(unit)!.IsInService);
        Assert.Empty(UnitDownMarks.Current());
    }

    [Fact]
    public void A_contact_rates_a_visit_once_its_report_is_acknowledged_for_seven_days_and_the_sums_are_for_the_few()
    {
        using var seed = new ClientSiteSeed();
        var pat = seed.AddAccount("pat", AccessLevels.Physicist);
        var sam = seed.AddAccount("sam", AccessLevels.Physicist);
        var day = Today.AddDays(-20);
        int test = seed.Session(seed.Ct, day, physicist: pat.DisplayName), second = seed.Session(seed.Mr, day, acknowledged: true, physicist: pat.DisplayName);
        seed.Session(seed.Ct, Today.AddDays(-5), sent: false, physicist: sam.DisplayName);
        User jo = seed.AddAccount("jo", AccessLevels.Client), kim = seed.AddAccount("kim", AccessLevels.Client);

        seed.As(jo);
        Assert.Throws<InvalidOperationException>(() => VisitRatings.Rate(test, 5, null, Now));   // not acknowledged yet
        Assert.Throws<ArgumentOutOfRangeException>(() => VisitRatings.Rate(second, 6, null, Now));
        var rating = VisitRatings.Rate(second, 4, " On time ", Now);
        ReportDeliveries.AcknowledgeAsClient(test, Today);
        Assert.Equal(rating, VisitRatings.Rate(test, 5, "On time, clear report", Now.AddDays(2)));   // the same visit: the same rating
        Assert.Throws<InvalidOperationException>(() => VisitRatings.Rate(test, 1, null, Now.AddDays(8)));
        seed.As(kim);
        VisitRatings.Rate(test, 2, null, Now);

        Assert.Equal(("On time, clear report", 5), VisitRatings.Visible(jo).Select(r => (r.Comment, r.Stars)).Single());
        Assert.Equal(2, VisitRatings.Visible(pat, seed.Site).Count);
        Assert.Empty(VisitRatings.ByPhysicist(jo));
        Assert.Equal((2, 3.5), VisitRatings.ByPhysicist(pat).Select(p => (p.Ratings, p.Average)).Single());
        Assert.Empty(VisitRatings.ByPhysicist(sam));
        Assert.Equal(pat.DisplayName, Assert.Single(VisitRatings.ByPhysicist(seed.Admin)).Physicist);
        Assert.Throws<UnauthorizedAccessException>(() =>
        {
            seed.As(seed.Admin);
            VisitRatings.Rate(test, 5, null, Now);
        });
    }
}
