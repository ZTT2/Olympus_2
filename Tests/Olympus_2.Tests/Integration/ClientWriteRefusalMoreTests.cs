using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The rest of the data classes that call <see cref="ClientAccess.EnsureCanEdit"/> (or, for the restore and the demonstration data, <see cref="ClientAccess.EnsureAdministrator"/>): test equipment, QC, follow-ups,
/// site contacts, shielding verifications, reference data, the test interval, key images and the demonstration data. Each write is
/// run as a Client and must throw <see cref="UnauthorizedAccessException"/> and leave the stored rows as they were.
/// </summary>
public class ClientWriteRefusalMoreTests
{
    private sealed record Seeded(int SiteId, int UnitId, int InstrumentId, int CheckId, int IssueId, int ContactId,
        int VerificationId, int ModelId, ResourceItem Resource, int SeriesId, int SessionId, UnitReport Report);

    private static readonly string[] Tables =
    [
        "TestInstruments", "QcChecks", "QcRecords", "TestIssues", "SiteContacts", "ShieldingVerifications", "ReferenceUnitModels",
        "Resources", "Units", "TestSessions", "ImageAnnotations", "UnitReports"
    ];

    private static Seeded Seed(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit();
        var instrument = new TestInstrument { Name = "Chamber", Category = TestInstrument.SurveyMeterCategory, SerialNumber = "C-1" };
        InstrumentManager.Save(instrument);
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Name = "Daily output", Frequency = QcCheck.Daily });
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), scale: 3.0);
        var issue = TestIssues.Get(unit.id!.Value).First();
        var contactId = SiteContacts.Save(new SiteContact { SiteId = site.SiteID!.Value, Name = "Cara" });
        var designId = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers = { new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        var verification = new ShieldingVerification
        {
            DesignId = designId, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 7),
            Barriers = ShieldingVerificationManager.BarriersFromDesign(ShieldingManager.GetDesign(designId)!)
        };
        ShieldingVerificationManager.Save(verification);
        var modelId = TestingTestData.AddReferenceModel(ModalityGroup.CT, Modalities.CT, "GE", "Revolution");
        var resource = new ResourceItem { Modality = ModalityGroup.CT, SubType = "Publication", Title = "NCRP 147", Url = "https://example.org" };
        ReferenceDataManager.AddResource(resource);
        var seriesId = ImageSeriesManagerTests.Register(unit.id.Value);
        var reportFile = Path.Combine(TestEnvironment.Root, $"report-{Guid.NewGuid():N}.pdf");
        File.WriteAllText(reportFile, "%PDF-1.4");
        var report = new UnitReport { UnitID = unit.id, Title = "Annual survey" };
        UnitReportManager.AddReport(report, reportFile);
        return new Seeded(site.SiteID.Value, unit.id.Value, instrument.Id!.Value, checkId, issue.Id, contactId, verification.Id!.Value,
            modelId, resource, seriesId, session.Id!.Value, report);
    }

    private static Dictionary<string, Action> Writes(Seeded s) => new()
    {
        ["InstrumentManager.Save"] = () => InstrumentManager.Save(new TestInstrument { Name = "Client meter" }),
        ["InstrumentManager.Delete"] = () => InstrumentManager.Delete(s.InstrumentId),
        ["QualityControl.AddCheck"] = () => QualityControl.AddCheck(new QcCheck { UnitId = s.UnitId, Name = "Client check" }),
        ["QualityControl.UpdateCheck"] = () => QualityControl.UpdateCheck(new QcCheck { Id = s.CheckId, UnitId = s.UnitId, Name = "Renamed by client" }),
        ["QualityControl.Retire"] = () => QualityControl.Retire(s.CheckId),
        ["QualityControl.Record"] = () => QualityControl.Record(s.CheckId, new DateTime(2026, 3, 2), 1.0, "Client"),
        ["TestIssues.Update"] = () => TestIssues.Update(s.IssueId, TestIssues.Critical, "Client", null),
        ["TestIssues.Resolve"] = () => TestIssues.Resolve(s.IssueId, "Fixed by client", DateTime.Now),
        ["TestIssues.LinkRetest"] = () => TestIssues.LinkRetest(s.SessionId, s.SessionId),
        ["UnitReportManager.AddReport"] = () => UnitReportManager.AddReport(new UnitReport { UnitID = s.UnitId, Title = "By client" }, s.Report.ResolvedFile!),
        ["UnitReportManager.DeleteReport"] = () => UnitReportManager.DeleteReport(s.Report),
        ["SiteContacts.Save"] = () => SiteContacts.Save(new SiteContact { SiteId = s.SiteId, Name = "Client contact" }),
        ["SiteContacts.Delete"] = () => SiteContacts.Delete(s.ContactId),
        ["ShieldingVerificationManager.Save"] = () =>
        {
            var v = ShieldingVerificationManager.Get(s.VerificationId)!;
            v.Surveyor = "Client";
            ShieldingVerificationManager.Save(v);
        },
        ["ShieldingVerificationManager.Sign"] = () => ShieldingVerificationManager.Sign(s.VerificationId, "Client Clara", "MS", DateTime.Today),
        ["ShieldingVerificationManager.Delete"] = () => ShieldingVerificationManager.Delete(s.VerificationId),
        ["ReferenceDataManager.AddReferenceModel"] = () => ReferenceDataManager.AddReferenceModel(
            new ReferenceModel { Modality = ModalityGroup.CT, Make = "Client", Model = "Model" }),
        ["ReferenceDataManager.UpdateReferenceModel"] = () =>
        {
            var m = ReferenceDataManager.GetReferenceModel(s.ModelId)!;
            m.Notes = "Changed by client";
            ReferenceDataManager.UpdateReferenceModel(m);
        },
        ["ReferenceDataManager.DeleteReferenceModel"] = () => ReferenceDataManager.DeleteReferenceModel(s.ModelId),
        ["ReferenceDataManager.AddResource"] = () => ReferenceDataManager.AddResource(
            new ResourceItem { Modality = ModalityGroup.CT, SubType = "Publication", Title = "Client", Url = "https://example.org/c" }),
        ["ReferenceDataManager.UpdateResource"] = () =>
        {
            s.Resource.Title = "Renamed by client";
            ReferenceDataManager.UpdateResource(s.Resource);
        },
        ["ReferenceDataManager.DeleteResource"] = () => ReferenceDataManager.DeleteResource(s.Resource),
        ["ReferenceDataManager.CopyIntoLibrary"] = () => ReferenceDataManager.CopyIntoLibrary("missing.pdf", ModalityGroup.CT),
        ["ImageSeriesManager.SetKeyImage"] = () => ImageSeriesManager.SetKeyImage(s.SeriesId, 0,
            SavedAnnotationMapper.KeyImage(s.SeriesId, 0, new WindowLevel(40, 400), true)),
        ["TestSchedule.SetInterval"] = () => TestSchedule.SetInterval(Modalities.XRayRoom, 6),
        ["DemoDataService.Add"] = () => DemoDataService.Add(new DateTime(2026, 11, 6), includeImages: false),
        ["DemoDataService.Remove"] = () => DemoDataService.Remove(),
        ["BackupService.Restore"] = () => BackupService.Restore(NotThere, DateTime.Now),
        ["BackupService.RestoreAssets"] = () => BackupService.RestoreAssets(NotThere),
        ["RecordRecovery.Restore"] = () => RecordRecovery.Restore(NotThere, NoRecord),
        ["CalendarTaskRepository.Approve"] = () => CalendarTaskRepository.Approve(1,
            new User { UserId = 99, Username = "client.more", FirstName = "Clara", AccessLevel = AccessLevels.Client })
    };

    public static TheoryData<string> WriteNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in Writes(new Seeded(0, 0, 0, 0, 0, 0, 0, 0, new ResourceItem(), 0, 0, new UnitReport())).Keys) data.Add(name);
        return data;
    }

    private static List<long> RowCounts() => Tables.Select(t => (long)Db.CountRows(t)).ToList();

    [Theory]
    [MemberData(nameof(WriteNames))]
    public void A_client_cannot_make_this_write_and_the_rows_stay_as_they_were(string write)
    {
        using var db = TestDatabase.Create();
        var seeded = Seed(db);
        var before = RowCounts();

        GlobalConfig.currentUser = new User { UserId = 99, Username = "client.more", FirstName = "Clara", AccessLevel = AccessLevels.Client };
        try
        {
            Assert.Throws<UnauthorizedAccessException>(Writes(seeded)[write]);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal(before, RowCounts());
        Assert.Equal("NCRP 147", ReferenceDataManager.GetResources(ModalityGroup.CT).Single(r => r.Id == seeded.Resource.Id).Title);
    }

    private static string NotThere => Path.Combine(TestEnvironment.Root, "no-such-backup.db");

    private static RecoveryComparison NoRecord => new(new RecoverableRecord(RecoveryKind.Unit, "uid", "Unit", "", RecoveryState.Deleted), [], [], null, "");

    /// <summary>The service-level writes and <see cref="UserManager.SaveAccount"/>, which need an administrator: a physicist is refused as well as a client.</summary>
    private static Dictionary<string, Action> AdministratorWrites() => new()
    {
        ["BackupService.Restore"] = () => BackupService.Restore(NotThere, DateTime.Now),
        ["BackupService.RestoreAssets"] = () => BackupService.RestoreAssets(NotThere),
        ["RecordRecovery.Restore"] = () => RecordRecovery.Restore(NotThere, NoRecord),
        ["DemoDataService.Add"] = () => DemoDataService.Add(new DateTime(2026, 11, 6), includeImages: false),
        ["DemoDataService.Remove"] = () => DemoDataService.Remove(),
        ["UserManager.SaveAccount"] = () => UserManager.SaveAccount(
            new User { Username = "by.physicist", FirstName = "Pat", AccessLevel = AccessLevels.Physicist }, "first-pass", [], null, false)
    };

    public static TheoryData<string> AdministratorWriteNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in AdministratorWrites().Keys) data.Add(name);
        return data;
    }

    [Theory]
    [MemberData(nameof(AdministratorWriteNames))]
    public void A_physicist_cannot_restore_or_change_the_demonstration_data_and_the_rows_stay_as_they_were(string write)
    {
        using var db = TestDatabase.Create();
        Seed(db);
        var before = RowCounts();
        var sites = EquipmentManager.GetSites().Count;

        GlobalConfig.currentUser = new User { UserId = 98, Username = "phys.more", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        try
        {
            Assert.Throws<UnauthorizedAccessException>(AdministratorWrites()[write]);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal(before, RowCounts());
        Assert.Equal(sites, EquipmentManager.GetSites().Count);
    }
}
