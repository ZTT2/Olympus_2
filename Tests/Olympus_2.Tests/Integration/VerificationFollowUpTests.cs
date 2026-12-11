using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Phase 7 groundwork: failed barriers of completed shielding verifications open follow-ups, the floorplan's marker
/// layer picks markers and walls, and the sign dialog signs any record.
/// </summary>
public class VerificationFollowUpTests
{
    internal static (int UnitId, ShieldingDesign Design) AddDesign(TestDatabase db, string serial = "SN-1")
    {
        var (_, unit) = db.AddSiteAndUnit("Test Hospital", serial);
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers =
            {
                new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in", RequiredLeadEquivalent = 0.9 },
                new ShieldingBarrier { Name = "Floor", Material = "Concrete", Thickness = "6 in" }
            }
        });
        return (unit.id!.Value, ShieldingManager.GetDesign(id)!);
    }

    /// <summary>The North wall fails (98 % transmission through 1/16 in lead at Cs-137).</summary>
    private static ShieldingVerification FailingVerification(int unitId, ShieldingDesign design, string status)
    {
        var v = new ShieldingVerification
        {
            DesignId = design.DesignID!.Value, UnitId = unitId, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
            SourceName = "Cs-137", SourceNuclide = "Cs-137", SourceActivity = 10, SourceActivityUnit = ActivityUnits.MicroCurie,
            SourceReferenceDate = new DateTime(2020, 1, 1), Background = 0.1, Status = status,
            Barriers = ShieldingVerificationManager.BarriersFromDesign(design)
        };
        v.Points.Add(new ShieldingVerificationPoint
            { BarrierKey = "w1", Label = "N1", SourceDistance = 0.3, DetectorDistance = 0.05, OpenReading = 100, ShieldedReading = 98 });
        ShieldingVerificationCalculator.Evaluate(v, design);
        Assert.Equal(VerificationResults.Fail, v.Barriers[0].Result);
        return v;
    }

    [Fact]
    public void Completing_a_verification_opens_a_follow_up_for_each_failed_barrier_once()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var v = FailingVerification(unitId, design, VerificationStatuses.Complete);
        ShieldingVerificationManager.Save(v);

        var issue = Assert.Single(TestIssues.Get());
        Assert.Equal(unitId, issue.UnitId);
        Assert.Equal(0, issue.SessionId);
        Assert.Equal("Shielding verification · North · short 1.38 mm Pb", issue.TestName);   // SHD.11: the shortfall is in the name
        Assert.Contains("Add at least 1.4 mm Pb", TestIssues.VerificationShortfall(issue.Id));
        Assert.Equal(TestIssues.VerificationTestId(v.Id!.Value, "w1"), issue.TestId);
        Assert.Single(TestIssues.Get(unitId));

        // Signed and amended: still failing, still one follow-up.
        ShieldingVerificationManager.Sign(v.Id.Value, "T. Physicist", "MS", DateTime.UtcNow);
        var signed = ShieldingVerificationManager.Get(v.Id.Value)!;
        signed.AmendmentReason = "Corrected the surveyor's name";
        signed.Surveyor = "T. Physicist, MS";
        ShieldingVerificationManager.Save(signed);
        Assert.Single(TestIssues.Get());
    }

    [Fact]
    public void Drafts_open_no_follow_ups_and_deleted_verifications_drop_out_of_the_list()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var draft = FailingVerification(unitId, design, VerificationStatuses.Draft);
        ShieldingVerificationManager.Save(draft);
        Assert.Empty(TestIssues.Get());

        var complete = FailingVerification(unitId, design, VerificationStatuses.Complete);
        ShieldingVerificationManager.Save(complete);
        Assert.Single(TestIssues.Get());

        ShieldingVerificationManager.Delete(complete.Id!.Value);
        Assert.Empty(TestIssues.Get(includeResolved: true));
    }

    [Fact]
    public void Older_follow_up_tables_get_the_verification_column()
    {
        var path = Path.Combine(TestEnvironment.Root, $"legacy_issues_{Guid.NewGuid():N}.db");
        var previous = GlobalConfig.dbLocation_test;
        GlobalConfig.dbLocation_test = path;
        try
        {
            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = """
                                  CREATE TABLE TestIssues (ID INTEGER PRIMARY KEY AUTOINCREMENT, SessionID INTEGER NOT NULL, TestID TEXT NOT NULL,
                                      TestName TEXT NOT NULL, Severity TEXT NOT NULL DEFAULT 'Major', NotifiedDate TEXT, Responsible TEXT,
                                      OpenedDate TEXT NOT NULL, ResolvedDate TEXT, Resolution TEXT, RetestSessionID INTEGER, UNIQUE (SessionID, TestID));
                                  """;
                cmd.ExecuteNonQuery();
            }

            TestIssues.CreateTables();
            TestIssues.CreateTables(); // idempotent
            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                Assert.True(Db.HasColumn(c, "TestIssues", "VerificationID"));
            }
        }
        finally
        {
            GlobalConfig.dbLocation_test = previous;
            SqliteConnection.ClearAllPools();
        }
    }

    [AvaloniaFact]
    public void Read_only_canvas_picks_markers_and_reports_clicked_walls()
    {
        var model = new FloorplanModel();
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" };
        model.Walls.Add(wall);
        var tag = new object();
        FloorplanPick? picked = null;
        var canvas = new FloorplanCanvas
        {
            Model = model, IsReadOnly = true,
            Markers = new[] { new FloorplanMarker(1, 0, "1", FloorplanMarkerState.Fail, tag) },
            PickCommand = new RelayCommand<FloorplanPick>(p => picked = p)
        };
        var window = TestWindows.Show(canvas, 800, 600);

        Point At(double x, double y) => canvas.TranslatePoint(canvas.WorldToScreen(new Point(x, y)), window)!.Value;

        window.MouseDown(At(1, 0), MouseButton.Left);
        window.MouseUp(At(1, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(tag, canvas.SelectedMarkerTag);
        Assert.Null(picked);

        window.MouseDown(At(4, 0), MouseButton.Left);
        window.MouseUp(At(4, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(picked);
        Assert.Same(wall, picked!.Wall);
        Assert.Equal(4, picked.World.X, 1);

        window.MouseDown(At(3, 3), MouseButton.Left);
        window.MouseUp(At(3, 3), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(picked!.Wall);
        Assert.NotNull(window.CaptureRenderedFrame());
        window.Close();
    }

    [AvaloniaFact]
    public void Sign_dialog_signs_any_record_and_needs_name_and_credentials()
    {
        (string By, string Credentials)? signed = null;
        var vm = new SignTestViewModel(new DialogManager(), "Sign Verification", "Rad Room · Fail", "T. Physicist",
            (by, cred) => signed = (by, cred)) { SignedBy = "T. Physicist", Credentials = "" };
        Assert.Equal("Sign Verification", vm.Title);
        vm.SignCommand.Execute(null);
        Assert.True(vm.HasValidationMessage);
        Assert.Null(signed);

        vm.Credentials = "DABR";
        vm.SignCommand.Execute(null);
        Assert.Equal(("T. Physicist", "DABR"), signed);
    }
}
