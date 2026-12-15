using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using SkiaSharp;
using static Olympus_2.Tests.TestSupport.TestUsers;
using DialogManager = ShadUI.DialogManager;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Q19: a visit's photos go under the test that was open when they were taken; the user checks, then files them.</summary>
public class SortPhotosTests
{
    private static readonly DateTime Day = new(2026, 12, 10);

    private static DateTime At(int hour, int minute) => Day.AddHours(hour).AddMinutes(minute);

    // ------------------------------------------------------------------ photos with a camera's notes

    /// <summary>A TIFF block with the time in the Exif directory (and, as decoys, a later file time and a place).</summary>
    private static byte[] Tiff(DateTime taken, bool little = true, string? zone = null)
    {
        var b = new List<byte>();
        void Short(int v) => b.AddRange(little ? [(byte)v, (byte)(v >> 8)] : new[] { (byte)(v >> 8), (byte)v });
        void Int(int v) { if (little) { Short(v & 0xFFFF); Short(v >> 16); } else { Short(v >> 16); Short(v & 0xFFFF); } }
        void Entry(int tag, int type, int count, int value) { Short(tag); Short(type); Int(count); Int(value); }
        var entries = zone is null ? 1 : 2;
        var exifAt = 8 + 2 + 2 * 12 + 4;
        var textAt = exifAt + 2 + entries * 12 + 4;
        b.AddRange(little ? "II"u8 : "MM"u8); Short(42); Int(8);
        Short(2); Entry(0x0132, 2, 20, textAt); Entry(0x8769, 4, 1, exifAt); Int(0);
        Short(entries); Entry(0x9003, 2, 20, textAt + 20);
        if (zone is not null) Entry(0x9011, 2, 7, textAt + 40);
        Int(0);
        b.AddRange(Encoding.ASCII.GetBytes("2030:01:01 00:00:00\0"));
        b.AddRange(Encoding.ASCII.GetBytes(taken.ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture) + "\0"));
        if (zone is not null) b.AddRange(Encoding.ASCII.GetBytes(zone + "\0"));
        return b.ToArray();
    }

    internal static string WritePhoto(string folder, string name, DateTime? taken, SKColor? colour = null)
    {
        using var bitmap = new SKBitmap(64, 48);
        bitmap.Erase(colour ?? SKColors.SteelBlue);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);
        var jpeg = data.ToArray();
        if (taken is { } t)
        {
            var block = "Exif\0\0"u8.ToArray().Concat(Tiff(t)).ToArray();
            jpeg = jpeg[..2].Concat(new byte[] { 0xFF, 0xE1, (byte)((block.Length + 2) >> 8), (byte)(block.Length + 2) }).Concat(block).Concat(jpeg[2..]).ToArray();
        }
        var path = Path.Combine(folder, name);
        System.IO.File.WriteAllBytes(path, jpeg);
        return path;
    }

    [Fact]
    public void The_time_taken_is_read_from_either_byte_order_and_not_from_a_damaged_block()
    {
        var at = new DateTime(2026, 12, 10, 9, 12, 40);
        Assert.Equal(at, PhotoTime.Read("xxExif\0\0"u8.ToArray().Concat(Tiff(at)).ToArray()));
        Assert.Equal(at, PhotoTime.Read("\0\0\0\0eXIf"u8.ToArray().Concat(Tiff(at, little: false)).ToArray()));   // PNG
        var zoned = PhotoTime.Read("Exif\0\0"u8.ToArray().Concat(Tiff(at, zone: "+02:00")).ToArray());
        Assert.Equal(new DateTimeOffset(at, TimeSpan.FromHours(2)).LocalDateTime, zoned);
        Assert.Null(PhotoTime.Read("Exif\0\0"u8.ToArray().Concat(Tiff(at)[..30]).ToArray()));
        Assert.Null(PhotoTime.Read("no notes here"u8));
        var bad = Tiff(at);
        bad[4] = bad[5] = bad[6] = bad[7] = 0xFF;   // the first directory is nowhere
        Assert.Null(PhotoTime.Read("Exif\0\0"u8.ToArray().Concat(bad).ToArray()));
    }

    [Fact]
    public void Only_pictures_and_folders_are_taken_from_a_drop()
    {
        using var folder = new TempFolder();
        Assert.NotNull(PhotoDrop.Accepted(["a.jpg", "b.HEIC", folder.Path], takesFolders: true));
        Assert.Null(PhotoDrop.Accepted(["a.jpg", "scan.dcm"], takesFolders: true));
        Assert.Null(PhotoDrop.Accepted([], takesFolders: true));
    }

    /// <summary>An imported past result (Q37) is not signed, but nothing may be added to it: it is no place for a photo.</summary>
    [Fact]
    public void An_imported_test_is_no_place_for_a_photo()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        PastResults.PastResultImportsTests.SignIn(1);
        Olympus_2.Models.Testing.PastResults.PastResultImports.Import(PastResults.PastResultImportsTests.Plan(unit, "2021-04-03"), PastResults.PastResultImportsTests.Source());
        var imported = Assert.Single(TestManager.GetSessions(unit.id!.Value)).Id!.Value;
        Assert.Empty(VisitTests.Read(site.SiteID!.Value, new DateTime(2021, 4, 3)).Tests);
        Assert.Throws<InvalidOperationException>(() => VisitPhotos.File([new(new VisitTest(imported, "CT 1", "kvp_acc", "kVp accuracy", false), "a.jpg", [1])], DateTime.UtcNow));
        Assert.Empty(RecordAttachments.For("TestSessions", imported));
        Assert.Empty(TestIssues.Get(unit.id, includeResolved: true));   // and none of its results is a finding to share with other units
    }

    // ------------------------------------------------------------------ which test was open

    private static readonly VisitTest Kvp = new(1, "CT 1", "kvp", "kVp accuracy", false);
    private static readonly VisitTest Hvl = new(1, "CT 1", "hvl", "Half-value layer", false);
    private static readonly VisitTest Other = new(2, "CT 2", "kvp", "kVp accuracy", false);

    [Fact]
    public void A_photo_belongs_to_the_test_open_at_that_moment()
    {
        var visit = new VisitTests(Day, [Kvp, Hvl], [new(Kvp, At(9, 0), At(9, 30), "Ann"), new(Hvl, At(9, 30), At(10, 0), "Ann")]);
        Assert.Equal(Kvp, visit.At(At(9, 15), "Ann").Test);
        Assert.Equal(Hvl, visit.At(At(9, 30), "Ann").Test);   // the moment of the change: the test just opened
        Assert.Equal((null, "No test was open on this computer at " + At(11, 0).ToString("t", CultureInfo.CurrentCulture)), visit.At(At(11, 0), "Ann"));
        Assert.Equal("Taken on 2026-12-09, not on the day of the visit", visit.At(At(9, 0).AddDays(-1), "Ann").Why);
        Assert.Equal("The photo does not say when it was taken", visit.At(null, "Ann").Why);
    }

    [Fact]
    public void With_two_people_testing_the_own_test_wins_and_a_stranger_is_asked()
    {
        var visit = new VisitTests(Day, [Kvp, Other], [new(Kvp, At(9, 0), At(10, 0), "Ann"), new(Other, At(9, 10), At(10, 0), "Bo")]);
        Assert.Equal(Kvp, visit.At(At(9, 30), "Ann").Test);
        Assert.Equal(Other, visit.At(At(9, 30), "Bo").Test);
        Assert.Equal((null, "Open then: kVp accuracy · CT 1 and kVp accuracy · CT 2"), visit.At(At(9, 30), "Cy"));
        var signed = new VisitTests(Day, [Kvp with { IsSigned = true }], [new(Kvp with { IsSigned = true }, At(9, 0), At(10, 0), "Ann")]);
        Assert.Equal((null, "kVp accuracy · CT 1 was open, but it is signed"), signed.At(At(9, 30), "Ann"));
    }

    // ------------------------------------------------------------------ a real visit

    internal static int Session(Units unit, bool signed = false)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "CT", TestDate = Day, Status = TestSession.Complete, TestType = "Annual survey", Physicist = "Dr Test",
            Results =
            {
                new TestResult { TestId = "kvp", TestName = "kVp accuracy", Method = "formula", Status = TestStatus.Pass, SortOrder = 1 },
                new TestResult { TestId = "hvl", TestName = "Half-value layer", Method = "formula", Status = TestStatus.Pass, SortOrder = 2 }
            }
        };
        TestManager.SaveSession(session);
        if (signed) Db.Execute("UPDATE TestSessions SET SignedDate = $d, SignedBy = 'Dr Test' WHERE ID = $id", ("$d", Day), ("$id", session.Id));
        return session.Id!.Value;
    }

    internal static void WasOpen(int session, string test, DateTime from, int minutes) => OpenTestTimes.Add(session,
        new[] { new TimeSpanEntry(test, from.ToUniversalTime(), minutes * 60) }, from.ToUniversalTime().AddMinutes(minutes));

    [AvaloniaFact]
    public async Task The_dialog_groups_the_photos_and_files_them_without_the_cameras_notes()
    {
        var (db, site, unit) = Setup();
        using (db)
        using (var folder = new TempFolder())
        {
            var id = Session(unit);
            WasOpen(id, "kvp", At(9, 0), 30);
            WasOpen(id, "hvl", At(9, 30), 30);
            var paths = new[]
            {
                WritePhoto(folder.Path, "c.jpg", At(9, 40)), WritePhoto(folder.Path, "a.jpg", At(9, 5)), WritePhoto(folder.Path, "b.jpg", At(9, 20)),
                WritePhoto(folder.Path, "late.jpg", At(13, 0)), WritePhoto(folder.Path, "plain.jpg", null)
            };
            System.IO.File.WriteAllText(Path.Combine(folder.Path, "broken.jpg"), "not a picture");

            var sort = new SortPhotosViewModel(new DialogManager(), site.Name!, VisitTests.Read(site.SiteID!.Value, Day));
            var window = new Avalonia.Controls.Window { Width = 1200, Height = 900, Content = new SortPhotosView { DataContext = sort } };
            window.Show();
            string[] Shown()
            {
                Dispatcher.UIThread.RunJobs();
                return window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToArray();
            }
            Assert.Contains("Drop the day's photos here", Shown());
            await sort.AddAsync([folder.Path]);

            string Time(int h, int m) => At(h, m).ToString("t", CultureInfo.CurrentCulture);
            Assert.Equal(new[] { "No test open", $"{Time(9, 5)} to {Time(9, 20)} · kVp accuracy", $"{Time(9, 40)} · Half-value layer" }, sort.Groups.Select(g => g.Title));
            Assert.Contains("No test open", Shown());
            Assert.Contains("File 3 photos", Shown());
            Assert.Contains("5 photos: 3 under a test, 2 without a test (not filed)", Shown());
            Assert.StartsWith("broken.jpg:", sort.Message);

            // A photo put under a test by hand joins it; the rest of the group is left out together.
            var late = sort.Groups[0].Photos.Single(p => p.FileName == "late.jpg");
            late.Place = sort.Places.Single(p => p.Test?.TestId == "hvl");
            sort.Groups[0].PlaceAll = PhotoPlace.LeaveOut;
            Assert.Equal("Left out", sort.Groups[^1].Title);
            Assert.Contains("File 4 photos", Shown());

            IUndoableAction? offered = null;
            var toast = UndoOffers.Toast;
            UndoOffers.Toast = a => offered = a;
            try { await sort.FileCommand.ExecuteAsync(null); }
            finally { UndoOffers.Toast = toast; }
            Assert.Equal("4 photos filed under 2 tests", offered!.Message);
            var filed = TestPhotos.For(id);
            Assert.Equal(new[] { "a.jpg", "b.jpg" }, filed["kvp"].Select(f => TestPhotos.DisplayName(f.FileName)));
            Assert.Equal(new[] { "c.jpg", "late.jpg" }, filed["hvl"].Select(f => TestPhotos.DisplayName(f.FileName)));
            var stored = RecordAttachments.Data(filed["kvp"][0].Id)!;
            Assert.Null(PhotoTime.Read(stored));   // the camera's notes are gone
            Assert.NotNull(PhonePhoto.Decode(stored));

            // Sorting the same photos again adds nothing by itself.
            var again = new SortPhotosViewModel(new DialogManager(), site.Name!, VisitTests.Read(site.SiteID!.Value, Day));
            await again.AddAsync(paths.Take(3).ToList());
            Assert.Equal(new[] { "Left out" }, again.Groups.Select(g => g.Title));
            Assert.False(again.FileCommand.CanExecute(null));

            Assert.True(offered.Undo());
            Assert.Empty(TestPhotos.For(id));
            window.Close();
        }
    }

    [Fact]
    public void Stretches_join_short_ones_go_and_old_ones_and_those_of_deleted_tests_leave()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var start = At(9, 0).ToUniversalTime();
            TimeSpanEntry Span(string test, int from, int seconds) => new(test, start.AddSeconds(from), seconds);
            var id = Session(unit);
            OpenTestTimes.Add(id, [Span("kvp", 0, 60), Span("hvl", 60, 3), Span("kvp", 63, 57), Span("hvl", 120, 30)], start);
            OpenTestTimes.Add(id, [Span("hvl", 151, 29)], start);   // the next save: the same stretch goes on
            (string, double, double)[] Stored(int session) => OpenTestTimes.For(session).Select(t => (t.TestId, (t.Start - start).TotalSeconds, (t.End - start).TotalSeconds)).ToArray();
            Assert.Equal(new[] { ("kvp", 0.0, 120.0), ("hvl", 120, 180) }, Stored(id));
            Assert.Equal(0, Db.Query("SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'OpenTestTimes'", r => r.GetInt32(0)).Single());

            var other = Session(unit);
            OpenTestTimes.Add(other, [Span("kvp", 0, 60)], start);
            TestManager.DeleteSession(other);
            Assert.Equal(2, Db.Query("SELECT COUNT(*) FROM OpenTestTimes", r => r.GetInt32(0)).Single());

            var later = Session(unit);
            OpenTestTimes.Add(later, [new TimeSpanEntry("kvp", start.AddDays(91), 60)], start.AddDays(91));
            Assert.Empty(OpenTestTimes.For(id));
            Assert.Single(OpenTestTimes.For(later));
        }
    }

    [AvaloniaFact]
    public void Without_times_of_this_computer_the_dialog_says_where_they_are()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            Session(unit);
            var sort = new SortPhotosViewModel(new DialogManager(), site.Name!, VisitTests.Read(site.SiteID!.Value, Day));
            Assert.StartsWith("This computer has no times for this day: they are kept only on the computer where the tests were done.", sort.Notice);
            Assert.True(sort.CanAddPhotos);
        }
    }

    [AvaloniaFact]
    public async Task A_wrong_camera_clock_is_corrected_for_the_photos_not_placed_by_hand()
    {
        var (db, site, unit) = Setup();
        using (db)
        using (var folder = new TempFolder())
        {
            WasOpen(Session(unit), "kvp", At(9, 0), 30);
            var sort = new SortPhotosViewModel(new DialogManager(), site.Name!, VisitTests.Read(site.SiteID!.Value, Day));
            await sort.AddAsync([WritePhoto(folder.Path, "a.jpg", At(8, 10)), WritePhoto(folder.Path, "b.jpg", At(8, 12), SKColors.Red)]);
            Assert.Equal("No test open", Assert.Single(sort.Groups).Title);
            sort.Groups[0].Photos[1].Place = PhotoPlace.LeaveOut;
            sort.ClockMinutes = "an hour";
            Assert.Equal("Enter whole minutes", sort.ClockError);
            sort.ClockMinutes = "60";
            Assert.Null(sort.ClockError);
            Assert.EndsWith("kVp accuracy", sort.Groups[0].Title);
            Assert.Equal("Left out", sort.Groups[1].Title);
            Assert.Equal("File 1 photo", sort.FileText);
        }
    }

    [AvaloniaFact]
    public async Task A_signed_test_takes_no_photos_even_when_it_is_signed_while_the_dialog_is_open()
    {
        var (db, site, unit) = Setup();
        using (db)
        using (var folder = new TempFolder())
        {
            var id = Session(unit);
            WasOpen(id, "kvp", At(9, 0), 30);
            var sort = new SortPhotosViewModel(new DialogManager(), site.Name!, VisitTests.Read(site.SiteID!.Value, Day));
            await sort.AddAsync([WritePhoto(folder.Path, "a.jpg", At(9, 10))]);
            Db.Execute("UPDATE TestSessions SET SignedDate = $d, SignedBy = 'Dr Test' WHERE ID = $id", ("$d", Day), ("$id", id));
            await sort.FileCommand.ExecuteAsync(null);
            Assert.Contains("signed", sort.Message);
            Assert.Empty(TestPhotos.For(id));
            Assert.True(sort.HasPhotos);

            var after = new SortPhotosViewModel(new DialogManager(), site.Name!, VisitTests.Read(site.SiteID!.Value, Day));
            Assert.False(after.CanAddPhotos);
            Assert.Equal("Every test of this day is signed, so no photos can be added.", after.Notice);

            GlobalConfig.currentUser = AddAccount("client", AccessLevels.Client);
            try { Assert.ThrowsAny<Exception>(() => SortPhotosViewModel.Open(new DialogManager(), site, Day, () => { })); }
            finally { SignInAsAdmin(); }
        }
    }

    // ------------------------------------------------------------------ the testing dialog keeps when each test was open

    [AvaloniaFact]
    public async Task Working_on_a_test_in_the_survey_is_enough_to_sort_a_photo_dropped_there()
    {
        var (db, site, unit) = Setup();
        using (db)
        using (var folder = new TempFolder())
        {
            var survey = new SiteSurveyViewModel(new DialogManager(), site);
            var editor = survey.Editor!;
            var tests = editor.Tests.Where(t => t.Inputs.Any(i => i.IsNumeric)).Take(2).ToList();
            var noon = DateTime.Today.AddHours(12);
            var now = noon.ToUniversalTime();
            editor.TimerClock = () => now;
            editor.ReadingFocused(tests[0].Inputs.First(i => i.IsNumeric).Readings[0]);
            now = now.AddMinutes(10);
            editor.ReadingFocused(tests[1].Inputs.First(i => i.IsNumeric).Readings[0]);
            now = now.AddMinutes(10);

            survey.OpenSortPhotos([WritePhoto(folder.Path, "a.jpg", noon.AddMinutes(4)), WritePhoto(folder.Path, "b.jpg", noon.AddMinutes(15))]);
            Assert.Null(survey.Message);
            var visit = VisitTests.Read(site.SiteID!.Value, DateTime.Today);
            Assert.Equal(new[] { tests[0].Definition.Id, tests[1].Definition.Id }, visit.Spans.Select(s => s.Test.TestId));
            var sort = new SortPhotosViewModel(new DialogManager(), site.Name!, visit);
            await sort.AddAsync(Directory.GetFiles(folder.Path));
            await sort.FileCommand.ExecuteAsync(null);
            editor.ShowFiledPhotos();
            Assert.Equal("a.jpg", Assert.Single(tests[0].Photos).Name);
            Assert.Equal("b.jpg", Assert.Single(tests[1].Photos).Name);

            // It is not time worked: no time entry, which would sync and which an older app would bill.
            Assert.Empty(TimeEntries.For("TestSessions", visit.Tests[0].SessionId));
        }
    }
}
