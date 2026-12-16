using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>Renewals, archived sites, voided credit notes and site groups with an agreement on the sync service (QoL D3).</summary>
public sealed partial class MoneyWritesTests
{
    [Fact]
    public async Task An_edit_on_an_older_version_does_not_undo_a_renewal()
    {
        await SetUpAsync();
        var uid = NewUid();
        var first = await _admin.PushOneAsync(Agreement(uid, _site));
        var renewed = Agreement(uid, _site, baseSeq: first.Seq, at: 10);
        renewed.Row!["EndDate"] = "2027-12-31";
        Accepted(await _admin.PushOneAsync(renewed));
        await _second.PushOneAsync(Agreement(uid, _site, "New title", first.Seq, 50));
        var row = (await LatestAsync(_admin, uid))!.Row!;
        Assert.Equal(("New title", "2027-12-31"), ((string?)row["Title"], (string?)row["EndDate"]));
    }

    [Fact]
    public async Task An_archived_site_gets_no_new_invoice_line_but_its_invoice_is_still_paid()
    {
        await SetUpAsync();
        string open = NewUid(), draft = NewUid();
        var issued = await _admin.PushOneAsync(Invoice(open, "Issued", [Line("100", site: _site2, day: "2026-11-05")]));
        Accepted(issued);
        var held = (await LatestAsync(_admin, _site2))!;
        var archived = Site(_site2, "South Clinic", held.Seq, Clock.At(5));
        archived.Row!["ArchivedDate"] = "2026-11-08";
        Accepted(await _admin.PushOneAsync(archived));
        Refused(ChangeReason.Invalid, await _second.PushOneAsync(Invoice(draft, "Draft", [Line("100", site: _site2, day: "2026-11-06")])));
        Refused(ChangeReason.Invalid, await _second.PushOneAsync(Invoice(draft, "Issued", [Line("100", site: _site2, day: "2026-11-06")])));
        Accepted(await _admin.PushOneAsync(Invoice(open, "Issued", [Line("100", site: _site2, day: "2026-11-05")], issued.Seq, 9, paid: "2026-11-12")));
    }

    [Fact]
    public async Task A_credit_note_is_not_voided_while_another_invoice_bills_its_visits()
    {
        await SetUpAsync();
        string a = NewUid(), credit = NewUid(), b = NewUid();
        Accepted(await _admin.PushOneAsync(Invoice(a, "Issued", [Line("100", site: _site, day: "2026-11-05")])));
        var given = await _admin.PushOneAsync(Invoice(credit, "Issued", [Line("100")], kind: "Credit", credits: a));
        Accepted(given);
        var again = await _admin.PushOneAsync(Invoice(b, "Issued", [Line("90", site: _site, day: "2026-11-05")]));
        Accepted(again);
        Refused(ChangeReason.Duplicate, await _admin.PushOneAsync(Invoice(credit, "Void", [Line("100")], given.Seq, 5, "Credit", a, voided: "2026-11-09", reason: "Wrong")));
        Accepted(await _admin.PushOneAsync(Invoice(b, "Void", [Line("90", site: _site, day: "2026-11-05")], again.Seq, 6, voided: "2026-11-09", reason: "Wrong")));
        Accepted(await _admin.PushOneAsync(Invoice(credit, "Void", [Line("100")], given.Seq, 7, "Credit", a, voided: "2026-11-09", reason: "Wrong")));
    }

    [Fact]
    public async Task A_receipt_is_one_picture_without_metadata_and_nothing_else()
    {
        await SetUpAsync();
        byte[] picture = [0xFF, 0xD8, 0xFF, 0xDA, 0, 2, 0x11, 0x22, 0xFF, 0xD9];
        PushChange With(byte[] receipt)
        {
            var change = Expense(NewUid(), _site, _physUid);
            change.Row!["Receipt"] = new JsonObject { ["blob"] = Convert.ToBase64String(receipt) };
            return change;
        }

        Accepted(await _phys.PushOneAsync(With(picture)));
        Forbidden(await _phys.PushOneAsync(With([0xFF, 0xD8, 0xFF, 0xE1, 0, 6, .. "Exif"u8, .. picture[2..]])));   // the place it was taken
        Forbidden(await _phys.PushOneAsync(With([.. picture, .. "GPS 61.2"u8])));                                  // something behind the picture
        Forbidden(await _phys.PushOneAsync(With("%PDF-1.7"u8.ToArray())));
        Forbidden(await _phys.PushOneAsync(With([0xFF, 0xD8, 0xFF, 0xDA, 0, 2, .. new byte[ReceiptRules.MaxBytes], 0xFF, 0xD9])));
    }

    [Fact]
    public async Task A_site_group_with_an_agreement_is_not_deleted()
    {
        await SetUpAsync();
        string group = NewUid(), agreement = NewUid();
        var held = await _admin.PushOneAsync(Up("HealthSystems", group, Row(("Name", "Example Health")), null, null));
        Accepted(held);
        var forGroup = Agreement(agreement, null);
        forGroup.Row!["HealthSystemID"] = Link(group);
        var sent = await _admin.PushOneAsync(forGroup);
        Accepted(sent);
        Refused(ChangeReason.StillLinked, await _admin.PushOneAsync(Del("HealthSystems", group, held.Seq)));
        Accepted(await _admin.PushOneAsync(Del(MoneyTables.Agreements, agreement, sent.Seq)));
        Accepted(await _admin.PushOneAsync(Del("HealthSystems", group, held.Seq)));
    }
}
