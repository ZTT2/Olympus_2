using System.IO.Compression;
using System.Text;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Services;

/// <summary>The regulatory pack: its file list, the ZIP and its index, and the dialog that saves it from a database.</summary>
public class RegulatoryPackTests
{
    /// <summary>Stand-in content: each file's bytes name what it is; a document without a file fails as the real one does.</summary>
    private sealed class FakeContent : IRegulatoryPackContent
    {
        public List<string> Made { get; } = new();

        private Task<byte[]> Bytes(string what)
        {
            Made.Add(what);
            return Task.FromResult(Encoding.UTF8.GetBytes(what));
        }

        public Task<byte[]> SummaryPdf(AnnualSiteSummary summary, CancellationToken ct) => Bytes("summary");
        public Task<byte[]> TestReportPdf(Sites site, Units unit, TestSession session, CancellationToken ct) => Bytes($"report {session.Id}");
        public Task<byte[]> DesignPdf(Sites site, Units unit, ShieldingDesign design, CancellationToken ct) => Bytes($"design {design.DesignID}");

        public Task<byte[]> VerificationPdf(Sites site, Units unit, ShieldingDesign design, ShieldingVerification verification, CancellationToken ct) =>
            Bytes($"verification {verification.Id}");

        public Task<byte[]> DocumentFile(SiteDocument document, CancellationToken ct) =>
            document.FilePath is null ? throw new FileNotFoundException("The document's file is missing.") : Bytes($"document {document.Id}");
    }

    private static RegulatoryPackSources Sources()
    {
        var summary = AnnualSiteSummaryData.Build(AnnualSiteSummaryTests.Fixture());
        var unit = summary.Units.Single(r => r.Unit.id == 1).Unit;
        var design = new ShieldingDesign { DesignID = 7, Name = "Room 3", Revision = 2, Status = "Approved" };
        return new RegulatoryPackSources(summary,
            [(unit, new TestSession { Id = 102, UnitId = 1, TestDate = new DateTime(2025, 3, 10), TestType = "Annual survey", SignedBy = "Dr A", SignedDate = new DateTime(2025, 3, 12) })],
            [(unit, design)],
            [(unit, design, new ShieldingVerification { Id = 9, Date = new DateTime(2025, 4, 1), Result = "Pass", SignedBy = "Dr B", SignedDate = new DateTime(2025, 4, 2) })],
            [
                new SiteDocument { Id = 1, DocumentType = "Registration certificate", Title = "Registration", FilePath = "reg.pdf", ExpiryDate = new DateTime(2026, 1, 31) },
                new SiteDocument { Id = 2, DocumentType = "Registration certificate", Title = "Registration", FilePath = "reg2.pdf", ExpiryDate = new DateTime(2027, 6, 30) },
                new SiteDocument { Id = 3, DocumentType = "Accreditation certificate", Title = "ACR", FilePath = null }
            ],
            [new PackDoseRow(new DateTime(2025, 5, 1), "CT", "Siemens Ysio", "Above 1000 mGy·cm")],
            AnnualSiteSummaryTests.Today);
    }

    [Fact]
    public void The_plan_lists_the_summary_reports_shielding_and_documents_with_unique_paths()
    {
        var content = new FakeContent();
        var entries = RegulatoryPack.Plan(Sources(), content);

        Assert.Equal(new[]
        {
            "Annual summary/Prov Test_Annual Summary_2025.pdf",
            "Test reports/Siemens Ysio_Annual survey_2025-03-10.pdf",
            "Shielding/Design_Siemens Ysio_Room 3_Rev 2.pdf",
            "Shielding/Verification_Siemens Ysio_2025-04-01.pdf",
            "Site documents/Registration certificate_Registration.pdf",
            "Site documents/Registration certificate_Registration (2).pdf",
            "Site documents/Accreditation certificate_ACR"
        }, entries.Select(e => e.Path));
        Assert.Equal("Expired 2026-01-31", entries[4].Note);
        Assert.Equal("Valid to 2027-06-30", entries[5].Note);
        Assert.Empty(content.Made);   // planning makes nothing
    }

    [Fact]
    public async Task The_zip_holds_the_index_and_every_file_made_and_the_index_lists_what_was_left_out()
    {
        var sources = Sources();
        var content = new FakeContent();
        var progress = new List<string>();
        var (zip, files) = await RegulatoryPack.BuildAsync(sources, RegulatoryPack.Plan(sources, content), new SyncProgress(progress.Add), CancellationToken.None);

        using var archive = new ZipArchive(new MemoryStream(zip));
        var names = archive.Entries.Select(e => e.FullName).ToList();
        Assert.Equal(RegulatoryPack.IndexFile, names[0]);
        Assert.Equal(7, names.Count);   // the index and six of the seven files: the ACR certificate has no file
        Assert.DoesNotContain("Site documents/Accreditation certificate_ACR", names);
        Assert.Equal("report 102", new StreamReader(archive.GetEntry("Test reports/Siemens Ysio_Annual survey_2025-03-10.pdf")!.Open()).ReadToEnd());
        Assert.Equal("The document's file is missing.", files.Single(f => f.Bytes is null).Problem);

        var index = new StreamReader(archive.GetEntry(RegulatoryPack.IndexFile)!.Open()).ReadToEnd();
        Assert.Contains("Regulatory pack · Prov Test", index);
        Assert.Contains("<span class=\"warn\">Expired 2026-01-31</span>", index);
        Assert.Contains("Not included: The document&#39;s file is missing.", index);
        Assert.Contains("href=\"Site%20documents/Registration%20certificate_Registration.pdf\"", index);
        Assert.Contains("1 dose report, 1 above a notification level", index);
        Assert.Contains("Making 1 of 7: Annual site summary · 2025", progress);
    }

    /// <summary>An <see cref="IProgress{T}"/> that reports at once (Progress&lt;T&gt; posts later).</summary>
    private sealed class SyncProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    private static string SourceFile(string name)
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-regulatory-pack-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "certificate");
        return path;
    }

    /// <summary>A site with a signed and a later unsigned test and an expired certificate; Admin signed in.</summary>
    private static (Sites Site, Units Unit, int Signed) SeedSite(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (site, unit) = db.AddSiteAndUnit("Pack Hospital", "SN-P");
        var today = DateTime.Today;
        var signed = TestingTestData.CompleteSession(unit, today.AddMonths(-3)).Id!.Value;
        TestManager.Sign(signed, "Tester", "PhD", today.AddMonths(-3));
        TestingTestData.CompleteSession(unit, today.AddMonths(-1));   // later, not signed: not the pack's report
        SiteDocumentManager.Add(new SiteDocument
        {
            SiteId = site.SiteID!.Value, Title = "Registration", DocumentType = "Registration certificate", ExpiryDate = today.AddDays(-10)
        }, SourceFile("Registration.pdf"));
        return (site, unit, signed);
    }

    [Fact]
    public void The_sources_hold_each_units_latest_signed_test_and_the_site_documents()
    {
        using var db = TestDatabase.Create();
        var (site, _, signed) = SeedSite(db);

        var sources = RegulatoryPackData.Read(site.SiteID!.Value, AnnualPeriod.LastTwelveMonths(DateTime.Today), DateTime.Now)!;

        var report = Assert.Single(sources.TestReports);
        Assert.Equal(signed, report.Session.Id);
        Assert.NotEmpty(report.Session.Results);   // loaded with its results, ready to render
        Assert.Equal("Registration", Assert.Single(sources.Documents).Title);
        Assert.Equal(2, sources.Summary.Sessions.Count);
        Assert.Null(RegulatoryPackData.Read(9999, AnnualPeriod.LastTwelveMonths(DateTime.Today), DateTime.Now));
    }

    [AvaloniaFact]
    public async Task The_dialog_saves_the_pack_it_builds_with_its_progress()
    {
        using var db = TestDatabase.Create();
        var (site, _, signed) = SeedSite(db);
        byte[]? saved = null;
        string? suggested = null;
        var export = new SiteAnnualExportViewModel(new DialogManager(), site, SiteAnnualExportKind.Pack, DateTime.Today)
        {
            PackContent = new FakeContent(),
            SaveFile = async (_, name, _, produce) =>
            {
                suggested = name;
                saved = await produce();
                return "C:/Packs/" + name;
            }
        };

        await export.SaveCommand.ExecuteAsync(null);

        Assert.Null(export.Message);
        Assert.Equal($"Pack Hospital_Regulatory Pack_{AnnualPeriod.LastTwelveMonths(DateTime.Today).FileLabel}.zip", suggested);
        Assert.Equal(new SiteAnnualExportResult("C:/Packs/" + suggested, 0), export.Result);
        using var archive = new ZipArchive(new MemoryStream(saved!));
        var names = archive.Entries.Select(e => e.FullName).ToList();
        Assert.Equal(4, names.Count);   // index, summary, one test report, one document
        Assert.Contains(names, n => n.StartsWith(RegulatoryPack.SummaryFolder + "/", StringComparison.Ordinal));
        Assert.Equal($"report {signed}", new StreamReader(archive.Entries.Single(e => e.FullName.StartsWith(RegulatoryPack.TestReportsFolder, StringComparison.Ordinal)).Open()).ReadToEnd());
        Assert.Contains(names, n => n.StartsWith(RegulatoryPack.DocumentsFolder + "/Registration certificate_Registration", StringComparison.Ordinal));
        Assert.False(export.IsBusy);
    }

    [AvaloniaFact]
    public async Task The_dialog_saves_a_rendered_annual_summary_and_refuses_the_pack_to_a_client()
    {
        using var db = TestDatabase.Create();
        var (site, _, _) = SeedSite(db);
        byte[]? saved = null;
        var summary = new SiteAnnualExportViewModel(new DialogManager(), site, SiteAnnualExportKind.Summary, DateTime.Today)
        {
            SaveFile = async (_, name, _, produce) =>
            {
                saved = await produce();
                return name;
            }
        };

        await summary.SaveCommand.ExecuteAsync(null);

        Assert.Null(summary.Message);
        Assert.Contains("Pack Hospital", string.Join("\n", PdfText.PageTexts(saved!)));

        GlobalConfig.currentUser = new User { Username = "client", AccessLevel = AccessLevels.Client };
        var pack = new SiteAnnualExportViewModel(new DialogManager(), site, SiteAnnualExportKind.Pack, DateTime.Today)
        {
            SaveFile = (_, _, _, _) => throw new InvalidOperationException("must not ask where to save")
        };
        await pack.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Only physicists and administrators can save a regulatory pack.", pack.Message);
        Assert.Null(pack.Result);
    }
}
