using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Notifications;

/// <summary>Send later on the app side (Q34): queue, move, cancel, and the fallback that sends at the next start when there is no service.</summary>
public class ScheduledSendsTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 9, 30, 0);

    [Fact]
    public void A_staff_account_queues_moves_and_cancels_and_a_client_cannot_queue()
    {
        using var db = TestDatabase.Create();
        var staff = TestUsers.AddAccount("later-phys", AccessLevels.Physicist);
        GlobalConfig.currentUser = staff;
        try
        {
            Assert.NotNull(ScheduledSends.Problem(" ", Now.AddDays(1), Now));
            Assert.NotNull(ScheduledSends.Problem("Hello", Now.AddMinutes(-1), Now));
            Assert.NotNull(ScheduledSends.Problem("Hello", null, Now));
            Assert.Equal(new DateTime(2026, 12, 9, 8, 30, 0), ScheduledSends.Parse("2026-12-09", "8:30", Now));
            Assert.Null(ScheduledSends.Parse("2026-12-09", "25:00", Now));

            var id = ScheduledSends.AddMessage(1, "Hello", Now.AddDays(1), Now);
            Assert.Single(ScheduledSends.Queue(staff.UserId!.Value));
            Assert.NotNull(ScheduledSends.Reschedule(staff.UserId.Value, id, Now.AddMinutes(-5), Now));
            Assert.Null(ScheduledSends.Reschedule(staff.UserId.Value, id, Now.AddDays(2), Now));
            Assert.Equal(Now.AddDays(2).ToUniversalTime(), ScheduledSends.Queue(staff.UserId.Value).Single().SendAtUtc);
            ScheduledSends.Cancel(staff.UserId.Value + 1000, id);   // another account changes nothing
            Assert.Single(ScheduledSends.Queue(staff.UserId.Value));
            ScheduledSends.Cancel(staff.UserId.Value, id);
            Assert.Empty(ScheduledSends.Queue(staff.UserId.Value));
            Assert.Equal("Cancelled", ScheduledSends.Recent(staff.UserId.Value).Single().State);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        GlobalConfig.currentUser = TestUsers.AddAccount("later-client", AccessLevels.Client);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => ScheduledSends.AddMessage(1, "Hello", Now.AddDays(1), Now));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Without_a_service_the_next_start_sends_what_is_due_once_and_with_a_service_it_leaves_it_to_the_service()
    {
        using var db = TestDatabase.Create();
        var staff = TestUsers.AddAccount("later-phys2", AccessLevels.Physicist);
        GlobalConfig.currentUser = staff;
        var service = ScheduledSends.HasService;
        try
        {
            var userId = staff.UserId!.Value;
            ScheduledSends.AddMessage(7, "First", Now.AddHours(1), Now);
            ScheduledSends.AddMessage(7, "Second", Now.AddDays(2), Now);
            var posted = new List<string>();
            ScheduledSends.HasService = () => true;
            Assert.Equal(0, ScheduledSends.RunDue(userId, Now.AddHours(2), (t, c, b) => { posted.Add(b); return 1; }));
            Assert.Empty(posted);

            ScheduledSends.HasService = () => false;
            Assert.Equal(0, ScheduledSends.RunDue(userId, Now.AddMinutes(30), (t, c, b) => { posted.Add(b); return 1; }));   // not yet due
            Assert.Equal(1, ScheduledSends.RunDue(userId, Now.AddHours(2), (t, c, b) => { posted.Add(b); return 1; }));
            Assert.Equal(0, ScheduledSends.RunDue(userId, Now.AddHours(3), (t, c, b) => { posted.Add(b); return 1; }));   // once
            Assert.Equal(["First"], posted);
            Assert.Equal("Second", ScheduledSends.Queue(userId).Single().Body);

            ScheduledSends.AddMessage(7, "Broken", Now.AddHours(5), Now);
            Assert.Equal(0, ScheduledSends.RunDue(userId, Now.AddHours(6), (t, c, b) => b == "Broken" ? throw new InvalidOperationException("The conversation is gone.") : 1));
            Assert.Contains(ScheduledSends.Recent(userId), s => s.State == "Failed" && s.Problem == "The conversation is gone.");
            Assert.Contains("this computer", ScheduledSends.WhoSends(false), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("even when this computer is off", ScheduledSends.WhoSends(true));
        }
        finally
        {
            ScheduledSends.HasService = service;
            GlobalConfig.currentUser = null;
        }
    }
}
