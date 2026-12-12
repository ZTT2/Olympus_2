using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// The testing dialog's extras: time entries and the test timer (TST.03), room conditions (TST.06), the result margin (TST.16), test
/// photo names (TST.02), the review flag and earlier attempts kept with a result (TST.05, TST.16), and a follow-up opened at once (TST.01).
/// </summary>
public sealed class TestingDialogExtrasTests
{
    private static readonly DateTime T0 = new(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Time_tracker_times_each_part_and_drains_once()
    {
        var tracker = new TimeTracker();
        tracker.Seed([("Image quality", 600)]);
        tracker.Switch("Dose", T0);
        tracker.Switch("Image quality", T0.AddSeconds(90));
        tracker.Pause(T0.AddSeconds(150));

        Assert.False(tracker.IsRunning);
        Assert.Equal(600 + 90 + 60, tracker.Total(T0.AddHours(1)));
        var byPart = tracker.ByPart(T0.AddSeconds(150)).ToDictionary(p => p.Part, p => p.Seconds);
        Assert.Equal(90, byPart["Dose"]);
        Assert.Equal(660, byPart["Image quality"]);

        var drained = tracker.Drain(T0.AddSeconds(150));
        Assert.Equal(2, drained.Count);
        Assert.Empty(tracker.Drain(T0.AddSeconds(200)));
        Assert.Equal(750, tracker.Total(T0.AddSeconds(200)));
    }

    [Fact]
    public void Time_entries_round_trip_and_give_the_typical_minutes()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        var first = SaveSession("Timed one");
        var second = SaveSession("Timed two");

        Assert.Equal(2, TimeEntries.Add("TestSessions", first, [new TimeSpanEntry("Dose", T0, 600), new TimeSpanEntry("Image quality", T0, 1200)]));
        Assert.Equal(1, TimeEntries.Add("TestSessions", second, [new TimeSpanEntry(null, T0, 2400), new TimeSpanEntry("Dose", T0, 0)]));

        var stored = TimeEntries.For("TestSessions", first);
        Assert.Equal(2, stored.Count);
        Assert.Equal(1800, stored.Sum(e => e.Seconds));
        Assert.Equal(35, TimeEntries.TypicalMinutes("TestSessions", [first, second]));
        Assert.Equal("1 h 05 min", TimeEntries.Text(3900));
        Assert.Equal("12 min", TimeEntries.Text(720));

        TestManager.DeleteSession(first);
        Assert.Empty(TimeEntries.For("TestSessions", first));
    }

    [Fact]
    public void Room_conditions_work_out_ktp_and_round_trip_with_the_session()
    {
        var room = new RoomConditions(22, 101.325, 45);
        Assert.Equal(1.0, room.Ktp!.Value, 6);
        Assert.Equal((273.15 + 25) / (273.15 + 22) * 101.325 / 100, new RoomConditions(25, 100, null).Ktp!.Value, 9);
        Assert.Null(new RoomConditions(22, null, null).Ktp);
        Assert.NotEmpty(new RoomConditions(22, 760, null).Problems());
        Assert.Equal(room, RoomConditions.FromJson(room.ToJson()));

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        var id = SaveSession("Room", s => s.RoomConditions = new RoomConditions(21.5, 99.8, null));

        var loaded = TestManager.GetSession(id)!;
        Assert.Equal(new RoomConditions(21.5, 99.8, null), loaded.RoomConditions);
    }

    [Theory]
    [InlineData(4.8, 0.0, 5.0, true)]    // 4 % of the range from the maximum
    [InlineData(2.5, 0.0, 5.0, false)]   // the middle of the range
    [InlineData(10.5, 10.0, null, true)] // 5 % above a one-sided minimum
    [InlineData(6.0, 0.0, 5.0, false)]   // outside: a failure, not marginal
    public void Marginal_results_are_within_ten_percent_of_a_limit(double value, double? min, double? max, bool marginal)
    {
        var status = value > (max ?? double.MaxValue) || value < (min ?? double.MinValue) ? TestStatus.Fail : TestStatus.Pass;
        Assert.Equal(marginal, ResultMargin.IsMarginal(status, value, min, max));
    }

    [Fact]
    public void Test_photo_names_carry_the_test_id()
    {
        var stored = TestPhotos.NameFor("CT/noise:1", @"C:\photos\phantom.jpg");

        Assert.Equal("CT_noise_1~phantom.jpg", stored);
        Assert.Equal("CT_noise_1", TestPhotos.TestIdOf(stored));
        Assert.Equal("phantom.jpg", TestPhotos.DisplayName(stored));
        Assert.True(TestPhotos.Belongs(stored, "CT/noise:1"));
        Assert.False(TestPhotos.Belongs(stored, "CT/noise:2"));
    }

    [Fact]
    public void Review_flag_and_earlier_attempts_round_trip_and_hold_up_signing()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        var id = SaveSession("Flagged", s => s.Results.Add(new TestResult
        {
            TestId = "a", TestName = "Noise", Status = TestStatus.Pass, ResultValue = 4.9, LimitMax = 5,
            ReviewFlag = "Check the phantom position", EarlierAttempts = [4.95]
        }));

        var loaded = TestManager.GetSession(id)!;
        var result = Assert.Single(loaded.Results);
        Assert.Equal("Check the phantom position", result.ReviewFlag);
        Assert.Equal([4.95], result.EarlierAttempts);
        Assert.Contains("1 test is", TestManager.FlagBlocker(loaded));

        result.ReviewFlag = null;
        Assert.Null(TestManager.FlagBlocker(loaded));
    }

    [Fact]
    public void A_follow_up_opened_now_is_opened_once()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        var id = SaveSession("Follow-up now");

        var first = TestIssues.OpenForTest(id, "a", "Noise", TestIssues.Major, T0);
        var again = TestIssues.OpenForTest(id, "a", "Noise", TestIssues.Major, T0);

        Assert.Equal(first, again);
        Assert.Contains("a", TestIssues.OpenTestIds(id));
    }

    [Theory]
    [InlineData("twelve point one, twelve point three", "12.1|12.3")]
    [InlineData("one two point one next one two point three", "12.1|12.3")]
    [InlineData("12.1 12.3 12.2", "12.1|12.3|12.2")]
    [InlineData("1,250; minus three", "1250|-3")]
    [InlineData("12.4 mGy", "12.4")]
    public void A_dictated_row_splits_into_its_numbers(string heard, string expected)
    {
        var numbers = SpokenSequence.Parse(heard);

        Assert.NotNull(numbers);
        Assert.Equal(expected, string.Join("|", numbers!.Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }

    [Fact]
    public void A_dictated_row_with_a_word_that_is_no_number_is_refused() =>
        Assert.Null(SpokenSequence.Parse("twelve, phantom"));

    [Fact]
    public void A_dose_report_value_goes_to_the_displayed_reading_and_shows_the_difference()
    {
        var study = new Olympus_2.Models.Dosimetry.RdsrStudy
        {
            DlpTotalMgyCm = 410,
            Acquisitions = [new Olympus_2.Models.Dosimetry.RdsrAcquisition { CtdivolMgy = 12.4, DlpMgyCm = 410, Kvp = 120, PhantomCm = 32 }]
        };
        var values = DoseReportPrefill.Values(study);
        var ctdi = values.Single(v => v.Key == DoseReportPrefill.Ctdivol);
        PrefillTarget[] targets =
        [
            new("a", "CTDI · Measured CTDIvol", "CTDI Measured CTDIvol measured", "12.0"),
            new("b", "CTDI · Displayed CTDIvol", "CTDI Displayed CTDIvol displayed", null),
            new("c", "Noise · SD", "Noise SD sd", null)
        ];

        Assert.Equal(12.4, ctdi.Value);
        Assert.Contains(values, v => v.Key == DoseReportPrefill.Kvp && v.Value == 120);
        Assert.Equal("b", DoseReportPrefill.BestTarget(ctdi, targets)!.Key);
        Assert.Null(DoseReportPrefill.BestTarget(values.Single(v => v.Key == DoseReportPrefill.Phantom), targets));
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal("Typed 12, report 12.4 (+3.3%)", DoseReportPrefill.Diff("12.0", 12.4, culture));
        Assert.Equal("Empty, report 12.4", DoseReportPrefill.Diff(null, 12.4, culture));
        Assert.Equal("Same as typed", DoseReportPrefill.Diff("12.4", 12.4, culture));
    }

    private static int SaveSession(string name, Action<TestSession>? fill = null)
    {
        var session = new TestSession
        {
            UnitId = 1, UnitType = "CT", ProtocolName = name, Status = TestSession.Draft, TestDate = new DateTime(2026, 12, 1)
        };
        fill?.Invoke(session);
        TestManager.SaveSession(session);
        return session.Id!.Value;
    }
}
