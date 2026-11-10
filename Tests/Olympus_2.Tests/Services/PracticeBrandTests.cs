using Avalonia.Headless.XUnit;
using Docnet.Core;
using Docnet.Core.Models;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using SkiaSharp;

namespace Olympus_2.Tests.Services;

/// <summary>The practice brand: its table, the logo checks, access, the report letterhead and the backup of the logo.</summary>
public class PracticeBrandTests
{
    private static void ResetLogos()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(PracticeBrandManager.LogoFolder)) Directory.Delete(PracticeBrandManager.LogoFolder, recursive: true);
    }

    private static string TempImage(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(30, 90, 160));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 90);
        var path = Path.Combine(Path.GetTempPath(), $"olympus-brand-{Guid.NewGuid():N}" + (format == SKEncodedImageFormat.Png ? ".png" : ".jpg"));
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private static byte[] PngBytes(int width, int height)
    {
        var path = TempImage(width, height);
        try { return File.ReadAllBytes(path); }
        finally { File.Delete(path); }
    }

    private static int AuditCount(TestDatabase db)
    {
        using var c = db.Open();
        return (int)Db.ScalarLong(c, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'PracticeBrand'");
    }

    [Fact]
    public void The_table_is_created_once_and_starts_empty()
    {
        using var db = TestDatabase.Create();
        PracticeBrandManager.CreateTables();                       // a second start is a no-op
        using (var c = db.Open())
            Assert.Equal(1, Db.ScalarLong(c, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'PracticeBrand'"));
        Assert.True(PracticeBrandManager.Get().IsEmpty);
        Assert.Same(ReportLetterhead.None, PracticeBrandManager.LoadLetterhead());
    }

    [Fact]
    public void Save_round_trips_trims_the_contact_lines_and_is_audited()
    {
        using var db = TestDatabase.Create();
        PracticeBrandManager.Save("  Example Medical Physics LLC ", new[] { " 1 Main St ", "", "555-0100" });
        var brand = PracticeBrandManager.Get();
        Assert.Equal("Example Medical Physics LLC", brand.Name);
        Assert.Equal(new[] { "1 Main St", "555-0100" }, brand.ContactLines);
        Assert.False(brand.IsEmpty);
        Assert.True(AuditCount(db) >= 2);

        PracticeBrandManager.Save("", Array.Empty<string>());
        Assert.True(PracticeBrandManager.Get().IsEmpty);
    }

    [Fact]
    public void Save_refuses_too_many_or_too_long_text()
    {
        using var db = TestDatabase.Create();
        Assert.Throws<ArgumentException>(() => PracticeBrandManager.Save("A", new[] { "1", "2", "3", "4" }));
        Assert.Throws<ArgumentException>(() => PracticeBrandManager.Save(new string('x', 121), Array.Empty<string>()));
        Assert.Throws<ArgumentException>(() => PracticeBrandManager.Save("A", new[] { new string('x', 101) }));
        Assert.True(PracticeBrandManager.Get().IsEmpty);
    }

    [Fact]
    public void Only_administrators_change_the_practice_brand_and_everyone_reads_it()
    {
        using var db = TestDatabase.Create();
        var physicist = UserManager.AddUser(new User { Username = "phys", FirstName = "Test", LastName = "phys", AccessLevel = AccessLevels.Physicist, Role = "Physicist" }, "first-pass");
        var client = UserManager.AddUser(new User { Username = "cli", FirstName = "Test", LastName = "cli", AccessLevel = AccessLevels.Client, Role = "Physicist" }, "first-pass");
        foreach (var id in new[] { physicist, client })
        {
            GlobalConfig.currentUser = UserManager.GetUser(id);
            try
            {
                Assert.Throws<UnauthorizedAccessException>(() => PracticeBrandManager.Save("X", Array.Empty<string>()));
                Assert.Throws<UnauthorizedAccessException>(() => PracticeBrandManager.SetLogo("missing.png"));
                Assert.Throws<UnauthorizedAccessException>(PracticeBrandManager.RemoveLogo);
                Assert.True(PracticeBrandManager.Get().IsEmpty);   // reading is open to everyone
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [Fact]
    public void A_logo_that_is_not_an_image_or_is_too_large_is_refused()
    {
        using var db = TestDatabase.Create();
        var text = Path.Combine(Path.GetTempPath(), $"olympus-brand-{Guid.NewGuid():N}.png");
        var big = Path.Combine(Path.GetTempPath(), $"olympus-brand-{Guid.NewGuid():N}.png");
        var wide = TempImage(8001, 1);
        try
        {
            File.WriteAllText(text, "not an image");
            File.WriteAllBytes(big, new byte[PracticeBrandManager.MaxLogoFileBytes + 1]);
            Assert.Contains("PNG or JPEG", Assert.Throws<InvalidOperationException>(() => PracticeBrandManager.SetLogo(text)).Message);
            Assert.Contains("2 MB", Assert.Throws<InvalidOperationException>(() => PracticeBrandManager.SetLogo(big)).Message);
            Assert.Contains("8000", Assert.Throws<InvalidOperationException>(() => PracticeBrandManager.SetLogo(wide)).Message);
            Assert.Throws<InvalidOperationException>(() => PracticeBrandManager.SetLogo(text + ".gone"));
            Assert.Null(PracticeBrandManager.Get().LogoPath);
        }
        finally
        {
            foreach (var f in new[] { text, big, wide }) File.Delete(f);
        }
    }

    [Fact]
    public void A_wide_jpeg_is_stored_as_a_png_no_wider_than_1200_pixels_and_a_replaced_logo_file_is_deleted()
    {
        using var db = TestDatabase.Create();
        ResetLogos();
        var jpeg = TempImage(2400, 600, SKEncodedImageFormat.Jpeg);
        var small = TempImage(300, 100);
        try
        {
            PracticeBrandManager.SetLogo(jpeg);
            var first = PracticeBrandManager.Get().LogoPath!;
            Assert.StartsWith("Practice/logo-", first);
            Assert.EndsWith(".png", first);
            var firstFile = GlobalConfig.ResolveAssetPath(first)!;
            using (var codec = SKCodec.Create(firstFile))
            {
                Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
                Assert.Equal((1200, 300), (codec.Info.Width, codec.Info.Height));
            }

            PracticeBrandManager.SetLogo(small);                  // 300 px wide: kept as it is
            var second = PracticeBrandManager.Get().LogoPath!;
            Assert.NotEqual(first, second);
            Assert.False(File.Exists(firstFile));
            Assert.True(File.Exists(GlobalConfig.ResolveAssetPath(second)));

            PracticeBrandManager.RemoveLogo();
            Assert.Null(PracticeBrandManager.Get().LogoPath);
            Assert.Empty(Directory.GetFiles(PracticeBrandManager.LogoFolder));
            Assert.True(AuditCount(db) >= 3);
        }
        finally
        {
            File.Delete(jpeg);
            File.Delete(small);
            ResetLogos();
        }
    }

    // ------------------------------------------------------------------ reports

    private static IEnumerable<ReportLetterhead> Letterheads()
    {
        var png = PngBytes(600, 200);
        yield return ReportLetterhead.None;
        yield return new ReportLetterhead("Example Medical Physics LLC", Array.Empty<string>(), null);
        yield return new ReportLetterhead(null, Array.Empty<string>(), png);
        yield return new ReportLetterhead("Example Medical Physics LLC", new[] { "1 Main St", "555-0100", "physics@example.org" }, png);
        yield return new ReportLetterhead("Example", new[] { new string('a', 60), new string('b', 60) }, new byte[] { 1, 2, 3 });   // unreadable logo
    }

    private static void AssertPdf(byte[] pdf)
    {
        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    private static string ReadText(byte[] pdf)
    {
        lock (PdfRenderer.Gate)
        {
            using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(1.0));
            return string.Join("\n", Enumerable.Range(0, reader.GetPageCount()).Select(i =>
            {
                using var page = reader.GetPageReader(i);
                return page.GetText();
            }));
        }
    }

    /// <summary>The test report of one test session through the template entry point, with the given letterhead in place of the practice brand.</summary>
    private static async Task<byte[]> TestReportPdf(Sites site, Units unit, TestSession session, ReportLetterhead letterhead)
    {
        var layout = new Olympus_2.Models.Reporting.ReportTemplateManager().LayoutFor(session.TemplateVersionID);
        var context = await Olympus_2.Services.Reporting.ReportContextBuilder.CreateAsync(site, unit, session, layout, CancellationToken.None);
        return Olympus_2.Services.Reporting.ReportRenderer.Render(layout, context with { Letterhead = letterhead }, new Olympus_2.Services.Reporting.RenderOptions());
    }

    /// <summary>One PDF of several test sessions (a site visit) through the template entry point, each with the given letterhead.</summary>
    private static async Task<byte[]> CombinedTestReportPdf(IReadOnlyList<(Sites Site, Units Unit, TestSession Session)> reports, string title, ReportLetterhead letterhead)
    {
        var manager = new Olympus_2.Models.Reporting.ReportTemplateManager();
        var list = new List<(Olympus_2.Models.Reporting.ReportLayout Layout, Olympus_2.Services.Reporting.ReportContext Context)>();
        foreach (var (site, unit, session) in reports)
        {
            var layout = manager.LayoutFor(session.TemplateVersionID);
            var context = await Olympus_2.Services.Reporting.ReportContextBuilder.CreateAsync(site, unit, session, layout, CancellationToken.None);
            list.Add((layout, context with { Letterhead = letterhead }));
        }
        return Olympus_2.Services.Reporting.ReportRenderer.RenderCombined(list, title, new Olympus_2.Services.Reporting.RenderOptions());
    }

    private static void AssertLetterhead(byte[] pdf, ReportLetterhead letterhead)
    {
        AssertPdf(pdf);
        var text = ReadText(pdf);
        if (letterhead.Name is { Length: > 0 } name) Assert.Contains(name, text);
        else Assert.DoesNotContain("Example Medical Physics LLC", text);
        foreach (var line in letterhead.ContactLines.Where(l => l.Length < 30)) Assert.Contains(line, text);
        if (letterhead.Logo is { Length: > 100 })
            Assert.Contains("/Subtype /Image", System.Text.Encoding.Latin1.GetString(pdf));
    }

    [AvaloniaFact]
    public async Task Every_report_makes_a_pdf_with_no_letterhead_a_name_only_a_logo_only_and_a_full_letterhead()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, DateTime.Today);
        var dose = new DoseReport
        {
            SiteId = site.SiteID!.Value, PatientMrn = "MRN-1", ExamType = DoseReport.Ct, Method = DoseWorksheet.CtDlp,
            Inputs = new Dictionary<string, string?> { ["ctdi"] = "10", ["length"] = "30" }
        };
        var design = new ShieldingDesign { Name = "Design", UnitID = unit.id };
        foreach (var letterhead in Letterheads())
        {
            AssertLetterhead(await TestReportPdf(site, unit, session, letterhead), letterhead);
            AssertLetterhead(ShieldingReportService.GeneratePdf(new ShieldingReportData(site, unit, design, null, null) { Letterhead = letterhead }), letterhead);
            AssertLetterhead(DoseReportService.GeneratePdf(new DoseReportDisplay(dose, site.Name, new[] { unit }) { Letterhead = letterhead }), letterhead);
        }
    }

    [AvaloniaFact]
    public async Task A_two_page_test_report_and_a_two_test_visit_report_make_a_pdf_with_a_letterhead()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, DateTime.Today);
        session.Notes = string.Join("\n", Enumerable.Range(1, 150).Select(i => $"Note line {i}"));
        var letterhead = new ReportLetterhead("Example Medical Physics LLC", new[] { "1 Main St" }, PngBytes(600, 200));
        var two = await TestReportPdf(site, unit, session, letterhead);
        AssertLetterhead(two, letterhead);
        Assert.True(PdfDrawingImporter.PageCount(two) > 1);

        var other = TestingTestData.CompleteSession(unit, DateTime.Today);
        var visit = await CombinedTestReportPdf(new[] { (site, unit, session), (site, unit, other) }, "Visit", letterhead);
        AssertLetterhead(visit, letterhead);
        Assert.True(PdfDrawingImporter.PageCount(visit) > PdfDrawingImporter.PageCount(two));
    }

    [Fact]
    public void A_missing_logo_file_prints_without_the_logo_and_does_not_throw()
    {
        using var db = TestDatabase.Create();
        ResetLogos();
        var png = TempImage(300, 100);
        try
        {
            PracticeBrandManager.Save("Example", new[] { "1 Main St" });
            PracticeBrandManager.SetLogo(png);
            Assert.NotNull(PracticeBrandManager.LoadLetterhead().Logo);

            File.Delete(GlobalConfig.ResolveAssetPath(PracticeBrandManager.Get().LogoPath)!);
            var letterhead = PracticeBrandManager.LoadLetterhead();
            Assert.Null(letterhead.Logo);
            Assert.Equal("Example", letterhead.Name);
            Assert.Equal("Example", letterhead.CreatorName);
            Assert.Equal("Olympus", ReportLetterhead.None.CreatorName);
        }
        finally
        {
            File.Delete(png);
            ResetLogos();
        }
    }

    // ------------------------------------------------------------------ backup

    [AvaloniaFact]
    public void Backups_include_the_practice_folder_and_a_restore_brings_the_logo_back()
    {
        Assert.Contains(PracticeBrandManager.AssetSubfolder, BackupService.IncludedAssetFolders);

        using var db = TestDatabase.Create();
        ResetLogos();
        if (Directory.Exists(BackupService.Folder))
            foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
        var png = TempImage(300, 100);
        try
        {
            PracticeBrandManager.Save("Example", Array.Empty<string>());
            PracticeBrandManager.SetLogo(png);
            var stored = PracticeBrandManager.Get().LogoPath!;
            var backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now.AddMinutes(-1));
            Assert.True(backup.HasAssets);
            using (var zip = System.IO.Compression.ZipFile.OpenRead(backup.AssetsPath))
                Assert.Contains(stored, zip.Entries.Select(e => e.FullName));

            ResetLogos();
            Assert.Null(PracticeBrandManager.LoadLetterhead().Logo);    // the database points to a file that is gone
            Assert.Equal("Example", PracticeBrandManager.LoadLetterhead().Name);

            BackupService.Restore(backup.Path, DateTime.Now);
            Assert.True(File.Exists(GlobalConfig.ResolveAssetPath(stored)));
        }
        finally
        {
            File.Delete(png);
            ResetLogos();
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(BackupService.Folder))
                foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
        }
    }
}
