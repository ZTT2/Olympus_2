using System.Text.Json;
using Avalonia.Headless.XUnit;
using Docnet.Core;
using Docnet.Core.Models;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using SkiaSharp;

namespace Olympus_2.Tests.Services;

public class ShieldingVerificationReportTests
{
    private static ShieldingVerificationReportData Data(string method, string result)
    {
        var verification = new ShieldingVerification
        {
            Id = 42, Date = new DateTime(2026, 11, 8), Surveyor = "Report Physicist", Method = method,
            Status = VerificationStatuses.Signed, SignedBy = "Signing Physicist", SignedCredentials = "DABR",
            SignedDate = new DateTime(2026, 11, 8), Version = 7, Result = result, Notes = "Verification notes",
            SourceName = "Recorded source", SourceNuclide = "Tc-99m", SourceActivity = 10,
            MeterName = "Recorded meter", ReadingUnit = ReadingUnits.MicroSievertPerHour,
            XrayKvp = 100, XrayMas = 20,
            Barriers = [new() { BarrierKey = "wall", BarrierName = "North wall", Material = "Lead", SpecifiedThickness = "1 mm", Result = result, ThicknessResult = result, InspectionResult = "Pass", VoidTestResult = "Fail" }],
            Points = [new() { BarrierKey = "wall", Label = "P1", Result = result, ResultReason = "Stored reason", OpenReading = 100, ShieldedReading = 100, Transmission = 0.01234, InferredLeadEquivalent = 2 }],
            InspectionItems = [new() { BarrierKey = "wall", ItemCode = InspectionItems.Seams, Result = "Pass", Notes = "Inspection notes" }],
            Voids = [new() { BarrierKey = "wall", Label = "V1", Description = "Recorded gap", Reading = 5 }]
        };
        return new(new Sites { Name = "Report Hospital" }, new Units { Make = "Test", Model = "Unit", SerialNumber = "SN-42" },
            new ShieldingDesign { Name = "Report design", Revision = 3 }, verification, null,
            [new VerificationReportPhoto("Missing photograph caption", null)]);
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

    [Theory]
    [InlineData(VerificationMethods.CheckSource, VerificationResults.Pass)]
    [InlineData(VerificationMethods.XRayBeam, VerificationResults.Fail)]
    [InlineData(VerificationMethods.CheckSource, VerificationResults.Inconclusive)]
    [InlineData(VerificationMethods.XRayBeam, VerificationResults.Incomplete)]
    [InlineData(VerificationMethods.CheckSource, VerificationResults.NotTested)]
    public void Reports_saved_results_sections_and_signature_without_mutating_the_record(string method, string result)
    {
        var data = Data(method, result);
        var before = JsonSerializer.Serialize(data.Verification);
        var text = ReadText(ShieldingVerificationReportService.GeneratePdf(data));
        foreach (var expected in new[] { "Shielding verification report", "Report Hospital", result, "Signing Physicist", "Version 7", "Stored reason", "Inspection notes", "Recorded gap", "Missing photograph caption", "Photograph unavailable", "Floorplan unavailable" })
            Assert.Contains(expected, text);
        Assert.Contains(method == VerificationMethods.CheckSource ? "Recorded source" : "100 kVp", text);
        Assert.Equal(before, JsonSerializer.Serialize(data.Verification));
    }

    [Theory]
    [InlineData(VerificationStatuses.Draft, "Draft")]
    [InlineData(VerificationStatuses.Complete, "Complete — unsigned")]
    public void Unsigned_records_are_identified(string status, string expected)
    {
        var data = Data(VerificationMethods.CheckSource, VerificationResults.Incomplete);
        data.Verification.SignedDate = null;
        data.Verification.Status = status;
        Assert.Contains(expected, ReadText(ShieldingVerificationReportService.GeneratePdf(data)));
    }

    [Fact]
    public void Date_only_fields_print_without_a_time_and_the_decay_times_and_yes_no_are_shown()
    {
        var data = Data(VerificationMethods.CheckSource, VerificationResults.Pass);
        var due = new DateTime(2026, 12, 1);
        data.Verification.MeterCalibrationDue = due;
        data.Verification.SourceCalibrationDue = due;
        data.Verification.SourceReferenceDate = new DateTime(2026, 6, 1);
        data.Verification.SourceReferenceTime = new TimeSpan(9, 30, 0);
        data.Verification.SurveyTime = new TimeSpan(14, 15, 0);
        data.Verification.Points[0].MeetsRequired = true;
        var text = ReadText(ShieldingVerificationReportService.GeneratePdf(data));
        Assert.DoesNotContain(due.ToString("g", System.Globalization.CultureInfo.CurrentCulture), text);
        Assert.Contains("Calibration due " + due.ToString("d", System.Globalization.CultureInfo.CurrentCulture), text);
        Assert.Contains(DateTime.Today.Add(new TimeSpan(9, 30, 0)).ToString("t", System.Globalization.CultureInfo.CurrentCulture), text);
        Assert.Contains(DateTime.Today.Add(new TimeSpan(14, 15, 0)).ToString("t", System.Globalization.CultureInfo.CurrentCulture), text);
        Assert.DoesNotContain("True", text);
        Assert.DoesNotContain("False", text);
    }

    [Fact]
    public void Photographs_are_embedded_with_their_captions()
    {
        using var bitmap = new SKBitmap(64, 64);
        bitmap.Erase(SKColors.Blue);
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        var data = Data(VerificationMethods.CheckSource, VerificationResults.Pass) with
        {
            Photos = [new VerificationReportPhoto("Point P1 photograph", png.ToArray())]
        };
        var pdf = ShieldingVerificationReportService.GeneratePdf(data);
        Assert.Contains("Point P1 photograph", ReadText(pdf));
        Assert.Contains("/Subtype /Image", System.Text.Encoding.Latin1.GetString(pdf));
    }

    [Fact]
    public void Long_measurement_tables_continue_across_pages()
    {
        var data = Data(VerificationMethods.CheckSource, VerificationResults.Pass);
        for (var i = 0; i < 100; i++) data.Verification.Points.Add(new() { BarrierKey = "wall", Label = "Measurement " + i, Notes = new string('x', 100) });
        using var stream = new MemoryStream();
        ShieldingVerificationReportService.Generate(data, stream);
        var pdf = stream.ToArray();
        Assert.True(PdfDrawingImporter.PageCount(pdf) > 1);
        Assert.Contains("Measurement 99", ReadText(pdf));
    }

    [AvaloniaFact]
    public void Data_preparation_handles_missing_assets_and_prints_the_current_floorplan()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var data = Data(VerificationMethods.CheckSource, VerificationResults.Fail);
        var plan = new FloorplanModel();
        plan.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North" });
        data.Design.FloorplanData = plan.ToJson();
        data.Verification.Points[0].X = 2;
        data.Verification.Points[0].Y = 0;
        data.Verification.Photos.Add(new() { FilePath = "missing-verification-photo.png", Caption = "Missing asset" });
        var prepared = ShieldingVerificationReportService.CreateData(site, unit, data.Design, data.Verification);
        Assert.NotNull(prepared.FloorplanImage);
        Assert.Null(Assert.Single(prepared.Photos).Image);
        var pdf = ShieldingVerificationReportService.GeneratePdf(prepared);
        Assert.Contains("Current design floorplan", ReadText(pdf));
        Assert.True(pdf.Length > ShieldingVerificationReportService.GeneratePdf(prepared with { FloorplanImage = null }).Length);
    }

    [AvaloniaFact]
    public void Export_command_requires_a_selected_verification()
    {
        using var db = TestDatabase.Create();
        var page = new ShieldingViewModel();
        Assert.False(page.GenerateVerificationReportCommand.CanExecute(null));
        page.SelectedVerification = new VerificationListRow(new ShieldingVerification { Id = 1 });
        Assert.True(page.GenerateVerificationReportCommand.CanExecute(null));
        page.SelectedVerification = null;
        Assert.False(page.GenerateVerificationReportCommand.CanExecute(null));
    }
}
