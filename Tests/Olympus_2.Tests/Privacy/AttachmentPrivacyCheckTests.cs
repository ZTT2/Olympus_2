using Olympus_2.Services.Privacy;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Privacy;

/// <summary>
/// The patient-detail scan in front of "attach these files" (B3.29): what passes, what is held, and each choice. The Claude picture check
/// is a fake (its statics are only set in this class).
/// </summary>
public class AttachmentPrivacyCheckTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("olympus-b329-").FullName;
    private readonly List<IReadOnlyList<string>> _attached = [];

    public void Dispose()
    {
        AttachmentPrivacyCheck.PictureCheck = null;
        AttachmentPrivacyCheck.PictureCheckOn = null;
        Directory.Delete(_folder, true);
    }

    private string Write(string name, byte[] data)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    private bool _attachWorks = true;

    private AttachmentPrivacyCheck Check() => new((paths, _) =>
    {
        if (_attachWorks) _attached.Add(paths);
        return Task.FromResult(_attachWorks);
    });

    [Fact]
    public async Task Clean_files_pass_and_a_file_with_details_waits_for_a_choice()
    {
        var clean = Write("clean.txt", "kVp within 5 %"u8.ToArray());
        var flagged = Write("call.txt", "MRN: 1234567"u8.ToArray());
        var check = Check();

        var now = await check.ScreenAsync([clean, flagged], 1);

        Assert.Equal([clean], now);
        var row = Assert.Single(check.Held);
        Assert.True(check.HasHeld);
        Assert.Equal("MRN", row.Summary);
        Assert.Contains("not attached", check.Lead);
        Assert.Empty(_attached);   // nothing of the held file goes anywhere yet
    }

    [Fact]
    public async Task Each_choice_attaches_the_copy_the_original_or_nothing()
    {
        var check = Check();
        await check.ScreenAsync([Write("a.txt", "Patient name: Jane Doe"u8.ToArray()), Write("b.txt", "DOB 1950-01-02"u8.ToArray()),
            Write("c.txt", "Accession no. A1"u8.ToArray())], 1);
        var (a, b, c) = (check.Held[0], check.Held[1], check.Held[2]);

        await a.AttachCopyCommand.ExecuteAsync(null);
        var copy = Assert.Single(Assert.Single(_attached));
        Assert.Equal("a (redacted).txt", Path.GetFileName(copy));
        Assert.DoesNotContain("Jane", File.ReadAllText(copy));
        Assert.Equal("Patient name: Jane Doe", File.ReadAllText(Path.Combine(_folder, "a.txt")));   // the original is not changed

        await b.AttachOriginalCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(_folder, "b.txt"), _attached[1].Single());

        await c.LeaveCommand.ExecuteAsync(null);
        Assert.Equal(2, _attached.Count);
        Assert.False(check.HasHeld);
    }

    [Fact]
    public async Task A_picture_goes_to_Claude_only_when_the_check_is_turned_on()
    {
        var calls = 0;
        AttachmentPrivacyCheck.PictureCheck = (name, _, _) =>
        {
            calls++;
            return Task.FromResult(new PatientDetailScanResult(name, PatientDetailOutcome.Found, [new PatientDetailFinding("patient name", 0)], false, "Claude saw these."));
        };
        var picture = Write("screen.png", PatientDetailScanTests.Png());

        AttachmentPrivacyCheck.PictureCheckOn = false;
        var off = Check();
        Assert.Equal([picture], await off.ScreenAsync([picture], 1));
        Assert.Equal(0, calls);
        Assert.Null(off.Note);   // pictures are not listed as unchecked

        AttachmentPrivacyCheck.PictureCheckOn = true;
        var on = Check();
        Assert.Empty(await on.ScreenAsync([picture], 1));
        Assert.Equal(1, calls);
        var row = Assert.Single(on.Held);
        Assert.False(row.CanAttachCopy);
        Assert.Equal("Patient name", row.Summary);
    }

    [Fact]
    public async Task A_failed_Claude_check_attaches_the_picture_as_before()
    {
        AttachmentPrivacyCheck.PictureCheckOn = true;
        AttachmentPrivacyCheck.PictureCheck = (_, _, _) => throw new Olympus_2.Services.Assistant.ClaudeApiException("The Claude API could not be reached.");
        var picture = Write("screen.png", PatientDetailScanTests.Png());
        var check = Check();
        Assert.Equal([picture], await check.ScreenAsync([picture], 1));
        Assert.Equal("screen.png: Not checked by Claude: The Claude API could not be reached.", check.Note);
    }

    [Fact]
    public async Task A_held_file_stays_when_the_attach_fails_and_goes_under_its_new_name()
    {
        var check = Check();
        await check.ScreenAsync([Write("MRN 1234567.txt", "kVp 80"u8.ToArray())], 1);
        var row = Assert.Single(check.Held);
        Assert.Equal("attachment.txt", row.NewName);
        Assert.True(row.CanAttachCopy);

        _attachWorks = false;
        await row.AttachOriginalCommand.ExecuteAsync(null);
        Assert.Single(check.Held);

        _attachWorks = true;
        row.NewName = "MRN 99";
        await row.AttachCopyCommand.ExecuteAsync(null);
        Assert.Contains("still holds a patient detail", check.Note);
        row.NewName = "service";
        await row.AttachCopyCommand.ExecuteAsync(null);
        Assert.Equal("service.txt", Path.GetFileName(Assert.Single(Assert.Single(_attached))));
        Assert.Empty(check.Held);
    }

    [Fact]
    public async Task A_scan_for_a_record_no_longer_shown_gives_nothing_and_a_big_file_goes_straight_on()
    {
        var check = Check();
        var task = check.ScreenAsync([Write("a.txt", "MRN 1"u8.ToArray()), Write("b.txt", "ok"u8.ToArray())], 1);
        check.Clear();
        Assert.Empty(await task);
        Assert.Empty(check.Held);

        var big = Path.Combine(_folder, "big.txt");
        await using (var f = File.Create(big)) f.SetLength(Olympus.Sync.Contracts.SyncPayload.MaxBlobColumnBytes + 1);
        Assert.Equal([big], await Check().ScreenAsync([big], 1));
    }

    [Fact]
    public async Task A_held_pdf_gets_its_checked_copy_at_once()
    {
        var check = Check();
        await check.ScreenAsync([Write("x.pdf", PatientDetailScanTests.ReportPdf("MRN: 1234567"))], 1);
        var row = Assert.Single(check.Held);
        Assert.True(row.CanAttachCopy);
        Assert.Null(row.CopyWarning);
    }

    [Fact]
    public async Task A_scanned_pdf_passes_with_a_note()
    {
        var scan = Write("scan.pdf", PatientDetailScanTests.ReportPdf());
        var check = Check();
        Assert.Equal([scan], await check.ScreenAsync([scan], 1));
        Assert.Contains("scanned PDF", check.Note);
    }

    [Fact]
    public async Task A_picture_held_for_its_name_alone_is_renamed_and_still_checked_when_the_check_is_on()
    {
        var calls = 0;
        AttachmentPrivacyCheck.PictureCheck = (name, _, _) =>
        {
            calls++;
            return Task.FromResult(new PatientDetailScanResult(name, PatientDetailOutcome.Clean, [], false));
        };
        var picture = Write("MRN 1234567.png", PatientDetailScanTests.Png());

        AttachmentPrivacyCheck.PictureCheckOn = false;
        var off = Check();
        Assert.Empty(await off.ScreenAsync([picture], 1));
        var row = Assert.Single(off.Held);
        Assert.Equal("Attach Renamed", row.CopyText);
        Assert.Contains("pictures", row.Note);   // the content was not checked
        Assert.Equal(0, calls);

        AttachmentPrivacyCheck.PictureCheckOn = true;
        var on = Check();
        Assert.Empty(await on.ScreenAsync([picture], 1));
        Assert.Equal(1, calls);
        Assert.Null(Assert.Single(on.Held).Note);   // Claude checked the picture itself
    }

    [Fact]
    public void A_long_name_leaves_room_for_the_redacted_mark()
    {
        var name = AttachmentPrivacyCheck.CleanName(new string('a', 200), "x.pdf");
        Assert.EndsWith(".pdf", name);
        Assert.True(Olympus_2.Services.Privacy.PatientDetailRedaction.NameFor(name).Length <= 120);
    }
}
