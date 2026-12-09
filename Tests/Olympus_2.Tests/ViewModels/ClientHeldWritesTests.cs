using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// A client's Acknowledge and Withdraw wait 10 s with Undo before they are saved (CDB-09, <see cref="ClientHeldWrites"/>): the
/// toast says what was done, the row shows as done meanwhile, Undo drops the write, and the write runs once the time is up.
/// </summary>
public class ClientHeldWritesTests
{
    private static readonly DateTime Today = new(2026, 12, 9);

    private static ClientDashboardData Data() => ClientDashboardData.Empty with
    {
        Reports = [new ClientReport(5, new Units { id = 1, SiteID = 10 }, "North", Today, "Pass", Today.AddDays(-2), null)],
        Requests =
        [
            new ClientRequest(8, 10, null, ClientRequests.Visit, null, null, null, ClientWrites.Open, 3, "Client", Today, null, null, null,
                null)
        ]
    };

    [Fact]
    public void A_held_acknowledgement_shows_as_done_and_is_saved_when_the_time_is_up()
    {
        using var scope = new PendingDeletesScope();
        var saved = 0;
        var shown = 0;
        ClientHeldWrites.Hold(ClientHeldWrites.Acknowledgements, 5, "The acknowledgement", "Acknowledged the report",
            commit: () => saved++, show: () => shown++);

        Assert.Equal(1, shown);
        var offer = Assert.Single(scope.Offers);
        Assert.Equal("Acknowledged the report", offer.Message);
        var report = Assert.Single(ClientHeldWrites.Apply(Data(), Today).Reports);
        Assert.False(report.CanAcknowledge);
        Assert.Equal(Today, report.AcknowledgedDate);

        scope.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(0, saved);
        scope.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, saved);
        Assert.True(Assert.Single(ClientHeldWrites.Apply(Data(), Today).Reports).CanAcknowledge);   // the next read shows the saved row
        Assert.False(offer.Undo());
        Assert.Equal("The acknowledgement was already saved.", offer.TooLateMessage);
    }

    [Fact]
    public void Undo_drops_a_held_withdrawal_and_shows_the_request_open_again()
    {
        using var scope = new PendingDeletesScope();
        var saved = 0;
        var shown = 0;
        ClientHeldWrites.Hold(ClientHeldWrites.Withdrawals, 8, "The withdrawal", "Withdrew the request",
            commit: () => saved++, show: () => shown++);
        Assert.False(Assert.Single(ClientHeldWrites.Apply(Data(), Today).Requests!).IsOpen);

        Assert.True(Assert.Single(scope.Offers).Undo());
        Assert.Equal(2, shown);
        Assert.True(Assert.Single(ClientHeldWrites.Apply(Data(), Today).Requests!).IsOpen);
        scope.Deletes.FlushAll();
        Assert.Equal(0, saved);
    }

    [Fact]
    public void Leaving_the_page_saves_a_held_write_at_once()
    {
        using var scope = new PendingDeletesScope();
        var saved = 0;
        ClientHeldWrites.Hold(ClientHeldWrites.Acknowledgements, 5, "The acknowledgement", "Acknowledged the report", () => saved++, () => { });
        scope.Deletes.FlushAll();
        Assert.Equal(1, saved);
    }

    [Fact]
    public void A_held_acknowledgement_shows_on_the_test_reports_row()
    {
        using var scope = new PendingDeletesScope();
        var delivery = new ReportDelivery(5, Today.AddDays(-2), null);
        Assert.Null(ClientHeldWrites.Apply(delivery, 5, Today).AcknowledgedDate);
        ClientHeldWrites.Hold(ClientHeldWrites.Acknowledgements, 5, "The acknowledgement", "Acknowledged the report", () => { }, () => { });
        Assert.Equal(Today, ClientHeldWrites.Apply(delivery, 5, Today).AcknowledgedDate);
        Assert.Null(ClientHeldWrites.Apply(delivery with { SessionId = 6 }, 6, Today).AcknowledgedDate);
    }

    [Fact]
    public void A_delete_keeps_its_own_toast_text()
    {
        using var scope = new PendingDeletesScope();
        scope.Deletes.Schedule("Units", 7, "unit XR-101", () => { }, () => { });
        Assert.Equal("Deleted unit XR-101", Assert.Single(scope.Offers).Message);
    }
}
