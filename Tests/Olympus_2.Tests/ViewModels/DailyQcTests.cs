using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Daily QC page (wave 7, DQC-01..10): a site technologist's Today list of its site's checks, recorded in place with plain
/// words and one colour per meaning, the review state of each record, a rejected value at the top, and requests to the physicist.
/// </summary>
public class DailyQcTests
{
    private sealed record Seed(User Admin, User Tech, int North, Units NorthUnit, Units EmptyUnit, int Water, int Artifacts);

    private static Seed SeedSite(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var (north, unit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (_, empty) = db.AddSiteAndUnit("North Clinic 2", "SN-E");
        // Every day, so the checks are due whatever day the tests run.
        var water = QualityControl.AddCheck(new QcCheck
            { UnitId = unit.id!.Value, Name = "CT number of water", LowLimit = -7, HighLimit = 7, Units = "HU", WorkingDays = QcWorkingDays.EveryDay });
        var artifacts = QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Name = "Image artifacts", WorkingDays = QcWorkingDays.EveryDay });
        var id = UserManager.AddUser(new User { Username = "tech", FirstName = "Dana", AccessLevel = AccessLevels.Client, CanEnterDailyQc = true }, "test-pass");
        ClientAccess.SetSites(id, [north.SiteID!.Value]);
        return new Seed(admin, UserManager.GetUser(id)!, north.SiteID!.Value, unit, empty, water, artifacts);
    }

    private static DailyQcRow Row(DailyQcViewModel page, string name) => page.Groups.SelectMany(g => g.Rows).Single(r => r.Name == name);

    [AvaloniaFact]
    public void Today_lists_the_sites_checks_by_unit_with_plain_words_and_one_tone_per_meaning()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSite(db);
            GlobalConfig.currentUser = seed.Tech;
            var page = new DailyQcViewModel();
            Assert.False(page.Loading.HasError);
            Assert.False(page.CanPickSite);                                       // one site: no picker
            Assert.Contains("Today's checks for North Clinic", page.Lead);
            var group = Assert.Single(page.Groups);
            Assert.Equal(2, group.Rows.Count);
            var water = Row(page, "CT number of water");
            Assert.Equal("-7 to 7 HU", water.RangeText);
            Assert.Equal(("Due today", StatusBadgeCell.Info), (water.StatusText, water.StatusTone));
            Assert.True(water.NeedsValue);
            Assert.Equal(DailyQcWords.NoRange, Row(page, "Image artifacts").RangeText);
            Assert.Equal("0 of 2", page.DoneText);
            Assert.Equal("2", page.DueText);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Record_updates_the_row_and_the_totals_in_place_and_asks_for_the_next_box()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSite(db);
            GlobalConfig.currentUser = seed.Tech;
            var page = new DailyQcViewModel();
            var groups = page.Groups;
            var focused = new List<DailyQcRow?>();
            page.FocusRequested += focused.Add;
            var water = Row(page, "CT number of water");

            water.Input = "abc";
            page.RecordCommand.Execute(water);
            Assert.Equal("Type a number.", water.Problem);                     // nothing recorded

            water.Input = "1.5";
            page.RecordCommand.Execute(water);
            Assert.Same(groups, page.Groups);                                    // no reload: the same rows
            Assert.False(water.NeedsValue);
            Assert.Equal(("Done", StatusBadgeCell.Ok), (water.StatusText, water.StatusTone));
            Assert.Equal(("Waiting for review", StatusBadgeCell.Info), (water.ReviewText, water.ReviewTone));
            Assert.Equal("1 of 2", page.DoneText);
            Assert.Equal([water], focused);

            var artifacts = Row(page, "Image artifacts");
            artifacts.Input = "No rings";                                        // no range: the text is a note
            page.RecordCommand.Execute(artifacts);
            Assert.Equal(DailyQcWords.Logged, artifacts.StatusText);
            Assert.Equal("2 of 2", page.DoneText);
            Assert.Equal("No rings", QualityControl.History(seed.Artifacts).Single().Notes);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_value_outside_the_range_is_bad_and_names_the_next_step()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSite(db);
            GlobalConfig.currentUser = seed.Tech;
            var page = new DailyQcViewModel();
            var water = Row(page, "CT number of water");
            water.Input = "9.4";
            page.RecordCommand.Execute(water);
            Assert.True(water.IsOutside);
            Assert.Equal((DailyQcWords.Outside, StatusBadgeCell.Bad), (water.StatusText, water.StatusTone));
            Assert.StartsWith("9.4 HU is outside -7 to 7 HU", water.OutsideMessage);
            Assert.True(water.NeedsValue);                                       // record it again
            Assert.Equal("1", page.OutsideText);
            Assert.True(DailyQcViewModel.CanAsk);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_rejected_value_shows_at_the_top_until_it_is_recorded_again()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSite(db);
            GlobalConfig.currentUser = seed.Tech;
            var record = QualityControl.Record(seed.Water, DateTime.Today.AddDays(-1), 12.1, null);
            GlobalConfig.currentUser = seed.Admin;
            QualityControl.Review(record.Id, QualityControl.Rejected, "Phantom not centred", DateTime.Now);

            GlobalConfig.currentUser = seed.Tech;
            var page = new DailyQcViewModel();
            Assert.NotNull(page.RejectedNotice);
            Assert.Contains("Phantom not centred", page.RejectedNotice);
            var mine = Assert.Single(page.Records);
            Assert.Equal(("Rejected", StatusBadgeCell.Bad), (mine.ReviewText, mine.ReviewTone));
            Assert.Equal((DailyQcWords.Outside, StatusBadgeCell.Bad), (mine.ResultText, mine.ResultTone));

            var water = Row(page, "CT number of water");
            water.Input = "0.8";
            page.RecordCommand.Execute(water);
            Assert.Null(page.RejectedNotice);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_unit_without_checks_offers_to_ask_the_physicist_and_the_summary_counts_today()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSite(db);
            ClientAccess.SetSites(seed.Tech.UserId!.Value, [seed.North, seed.EmptyUnit.SiteID!.Value]);
            GlobalConfig.currentUser = seed.Tech;
            var page = new DailyQcViewModel();
            Assert.True(page.CanPickSite);
            page.SelectedSite = page.Sites.Single(s => s.SiteID == seed.EmptyUnit.SiteID);
            var group = Assert.Single(page.Groups);
            Assert.False(group.HasChecks);
            Assert.StartsWith("No checks set up for", group.EmptyTitle);

            var data = QcToday.Load(null, seed.North, DateTime.Today);
            Assert.Equal("QC today: 0 of 2 done", QcToday.SummaryText(data.Units));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Only_a_site_technologist_opens_Daily_QC_from_the_sidebar()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSite(db);
            GlobalConfig.currentUser = seed.Tech;
            var home = new HomeViewModel(new PageFactory(name => name == ApplicationPageNames.DailyQc
                ? new DailyQcViewModel { PageName = name }
                : new PageViewModel { PageName = name }));
            home.GoToDailyQcCommand.Execute(null);
            Assert.Equal(ApplicationPageNames.DailyQc, home.CurrentPageName);

            GlobalConfig.currentUser = seed.Admin;
            var staff = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            staff.GoToDailyQcCommand.Execute(null);
            Assert.NotEqual(ApplicationPageNames.DailyQc, staff.CurrentPageName);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
