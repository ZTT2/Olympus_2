using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Scan a unit label (QC.18): a scanned unit QR label opens that unit's checks on Daily QC (scan box, value box or the search
/// box's Record today's QC action), only for a unit the account sees, and the large keypad types into the value box in use.
/// </summary>
public class QcLabelScanTests : IDisposable
{
    private readonly string _folder = Path.Combine(TestEnvironment.Root, "qc-label-scan-" + Guid.NewGuid().ToString("N"));

    public QcLabelScanTests() => ListViewMemory.Store = new ListViewStore(() => Path.Combine(_folder, ListViewStore.FileName));

    public void Dispose()
    {
        ListViewMemory.Store = null;
        GlobalConfig.currentUser = null;
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private sealed record Seed(User Tech, int North, Units First, Units Second, Units Elsewhere);

    private static string LabelOf(Units unit) =>
        RecordLinks.Format(RecordLinkKind.Unit, Db.Query("SELECT Uid FROM Units WHERE ID = $id", r => r.GetString(0), ("$id", unit.id!.Value)).Single());

    private static Seed SeedSites(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (north, first) = db.AddSiteAndUnit("North Clinic", "SN-1");
        EquipmentManager.AddUnit(new Units { SiteID = north.SiteID, Make = "Siemens", Model = "Somatom", Modality = Modalities.XRayRoom, SerialNumber = "SN-2", Room = "4" });
        var second = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-2");
        var (_, elsewhere) = db.AddSiteAndUnit("South Clinic", "SN-S");
        foreach (var unit in new[] { first, second, elsewhere })
            QualityControl.AddCheck(new QcCheck
                { UnitId = unit.id!.Value, Name = "CT number of water", LowLimit = -7, HighLimit = 7, Units = "HU", WorkingDays = QcWorkingDays.EveryDay });
        var id = UserManager.AddUser(new User { Username = "tech", FirstName = "Dana", AccessLevel = AccessLevels.Client, CanEnterDailyQc = true }, "test-pass");
        ClientAccess.SetSites(id, [north.SiteID!.Value]);
        return new Seed(UserManager.GetUser(id)!, north.SiteID!.Value, first, second, elsewhere);
    }

    [AvaloniaFact]
    public void A_scanned_label_shows_only_its_units_checks_until_show_all_units()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        GlobalConfig.currentUser = seed.Tech;
        var page = new DailyQcViewModel();
        Assert.Equal(2, page.Groups.Count);
        var focused = new List<DailyQcRow?>();
        page.FocusRequested += focused.Add;

        page.ScanText = LabelOf(seed.Second);
        page.ScanCommand.Execute(null);

        var group = Assert.Single(page.Groups);
        Assert.Equal(seed.Second.id, group.Unit.id);
        Assert.True(page.IsUnitFocused);
        Assert.StartsWith("Showing only", page.FocusedUnitText);
        Assert.Equal(string.Empty, page.ScanText);
        Assert.Same(group.Rows[0], page.ActiveRow);
        Assert.Equal([null], focused);                                       // the cursor goes to the first value box

        page.ShowAllUnitsCommand.Execute(null);
        Assert.Equal(2, page.Groups.Count);
        Assert.False(page.IsUnitFocused);
    }

    [AvaloniaFact]
    public void A_label_typed_into_a_value_box_is_a_scan_not_a_value()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        GlobalConfig.currentUser = seed.Tech;
        var page = new DailyQcViewModel();
        var row = page.Groups[0].Rows[0];

        row.Input = LabelOf(seed.Second);
        page.RecordCommand.Execute(row);

        Assert.Null(row.Latest);                                              // nothing recorded
        Assert.Equal(seed.Second.id, Assert.Single(page.Groups).Unit.id);
    }

    [AvaloniaFact]
    public void A_label_of_another_sites_unit_or_other_text_is_refused_with_a_reason()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        GlobalConfig.currentUser = seed.Tech;
        var page = new DailyQcViewModel();

        page.ScanText = LabelOf(seed.Elsewhere);
        page.ScanCommand.Execute(null);
        Assert.Equal(QcLabelScan.NotFound, page.ScanProblem);
        Assert.Equal(2, page.Groups.Count);

        page.ScanText = "SN-1";
        page.ScanCommand.Execute(null);
        Assert.Equal(QcLabelScan.NotALabel, page.ScanProblem);
    }

    [AvaloniaFact]
    public void The_search_box_offers_record_todays_qc_first_for_a_technologist_and_second_for_staff()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var link = RecordLinks.Parse(LabelOf(seed.First))!;

        var techHit = RecordLinks.Resolve(link, seed.Tech)!;
        var techResults = QcLabelScan.Results(techHit, seed.Tech);
        Assert.Equal(SearchActionKind.RecordQc, techResults[0].Action?.Kind);
        Assert.Equal((seed.North, seed.First.id), (techResults[0].Action!.SiteId, techResults[0].Action!.UnitId));
        Assert.StartsWith("Record today's QC: ", techResults[0].Title);
        Assert.Same(techHit, techResults[1]);

        var physicist = new User { UserId = 9001, Username = "phys", AccessLevel = AccessLevels.Physicist };
        var staffHit = RecordLinks.Resolve(link, physicist)!;
        var staffResults = QcLabelScan.Results(staffHit, physicist);
        Assert.Same(staffHit, staffResults[0]);
        Assert.Equal(SearchActionKind.RecordQc, staffResults[1].Action?.Kind);

        var plainClient = new User { UserId = 9002, Username = "viewer", AccessLevel = AccessLevels.Client };
        Assert.Single(QcLabelScan.Results(staffHit, plainClient));            // a client without Daily QC: the unit only
    }

    [AvaloniaFact]
    public void The_large_keypad_types_into_the_value_box_in_use_records_and_is_remembered()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        GlobalConfig.currentUser = seed.Tech;
        var page = new DailyQcViewModel();
        Assert.False(page.LargeKeypad);
        page.LargeKeypad = true;
        var first = page.Groups[0].Rows[0];
        var next = page.Groups[1].Rows[0];
        page.UseRow(first);

        foreach (var key in new[] { "1", DailyQcViewModel.DecimalKey, DailyQcViewModel.DecimalKey, "5", "9", "back", "-" })
            page.PressKeyCommand.Execute(key);
        Assert.Equal($"-1{DailyQcViewModel.DecimalKey}5", first.Input);       // one decimal separator; back removes the 9
        Assert.Equal(first.Input, page.KeypadValue);

        page.PressKeyCommand.Execute("enter");
        Assert.Equal(-1.5, first.Latest?.Value);
        Assert.Same(next, page.ActiveRow);                                    // on to the next check

        Assert.True(new DailyQcViewModel().LargeKeypad);                      // kept for the account on this computer
    }
}
