using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The QC page's parts of the Daily QC findings: one tone per meaning (DQC-08), plain words for a site technologist
/// (DQC-05), the review state as a pill (DQC-06) and Ask my physicist to set up checks on a unit with none (DQC-09).
/// </summary>
public class QcPlainWordsTests
{
    private sealed record Seed(User Tech, int North, int UnitId, int EmptyUnitId);

    private static Seed SeedSite(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (north, unit) = db.AddSiteAndUnit("North Clinic", "SN-PW");
        EquipmentManager.AddUnit(new Units
        {
            SiteID = north.SiteID, Modality = Modalities.CT, Make = "Siemens", Model = "Force", SerialNumber = "SN-PW-EMPTY", Room = "2",
            Department = "Radiology"
        });
        var empty = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-PW-EMPTY").id!.Value;
        QualityControl.AddCheck(new QcCheck
            { UnitId = unit.id!.Value, Name = "CT number of water", LowLimit = -7, HighLimit = 7, Units = "HU", WorkingDays = QcWorkingDays.EveryDay });
        var id = UserManager.AddUser(new User { Username = "tech.pw", FirstName = "Dana", AccessLevel = AccessLevels.Client, CanEnterDailyQc = true }, "test-pass");
        ClientAccess.SetSites(id, [north.SiteID!.Value]);
        return new Seed(UserManager.GetUser(id)!, north.SiteID!.Value, unit.id!.Value, empty);
    }

    private static QualityControlViewModel Open(Seed seed)
    {
        GlobalConfig.currentUser = seed.Tech;
        var page = new QualityControlViewModel();
        page.SelectedSite = page.Sites.Single(s => s.SiteID == seed.North);
        return page;
    }

    [Fact]
    public void The_unit_and_check_tones_follow_one_colour_per_meaning()
    {
        var unit = new Units { id = 1, Modality = Modalities.CT };
        var row = new QcUnitRow(unit, 2, 0, 0);
        Assert.Equal(StatusBadgeCell.Info, row.StatusTone);
        row.SetCounts(1, 1, 0);
        Assert.Equal(StatusBadgeCell.Warn, row.StatusTone);
        row.SetCounts(0, 1, 1);
        Assert.Equal(StatusBadgeCell.Bad, row.StatusTone);
        row.SetCounts(0, 0, 0);
        Assert.Equal(StatusBadgeCell.Ok, row.StatusTone);
    }

    [AvaloniaFact]
    public void A_technologist_sees_plain_words_and_the_review_state_as_a_pill()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSite(db);
            var page = Open(seed);
            Assert.Same(QcWords.Technologist, page.Words);
            Assert.Equal("No checks set up yet", page.GridUnits.Single(u => u.Unit.Unit.id == seed.EmptyUnitId).StatusText);
            Assert.Equal(StatusBadgeCell.Info, page.GridUnits.Single(u => u.Unit.Unit.id == seed.UnitId).Rows.Single().StatusTone);

            page.SelectedUnit = page.Units.Single(u => u.Unit.id == seed.UnitId);
            var check = page.SelectedCheck!;
            check.Value = "2";
            check.RecordCommand.Execute(null);

            Assert.Equal(StatusBadgeCell.Ok, check.StatusTone);
            var history = Assert.Single(page.History);
            Assert.Equal((DailyQcWords.Waiting, StatusBadgeCell.Info), (history.ReviewText, history.ReviewTone));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_technologist_on_a_unit_with_no_checks_asks_the_physicist_with_the_note_prefilled()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSite(db);
            var page = Open(seed);
            page.GridUnits.Single(u => u.Unit.Unit.id == seed.EmptyUnitId).OpenCommand.Execute(null);
            Assert.True(page.ShownUnitHasNoChecks);

            page.AskForChecksCommand.Execute(null);

            Assert.NotNull(page.LastRequest);
            Assert.StartsWith("Please set up daily QC for Siemens Force", page.LastRequest!.Request.Note);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Staff_keep_the_physicists_words_and_do_not_ask()
    {
        using var db = TestDatabase.Create();
        try
        {
            var seed = SeedSite(db);
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == seed.North);
            Assert.Same(QcWords.Staff, page.Words);
            Assert.Equal("No checklist", page.GridUnits.Single(u => u.Unit.Unit.id == seed.EmptyUnitId).StatusText);

            page.GridUnits.Single(u => u.Unit.Unit.id == seed.EmptyUnitId).OpenCommand.Execute(null);
            page.AskForChecksCommand.Execute(null);
            Assert.Null(page.LastRequest);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
