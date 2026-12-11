using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

public sealed record VerificationReportPhoto(string Caption, byte[]? Image);

/// <summary>Detached saved inputs and image bytes; prepare on the UI thread, generate on the pool.</summary>
public sealed record ShieldingVerificationReportData(Sites Site, Units Unit, ShieldingDesign Design,
    ShieldingVerification Verification, byte[]? FloorplanImage, IReadOnlyList<VerificationReportPhoto> Photos)
{
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;

    /// <summary>The plan and image path the drawing was made from: the verification's snapshot, or today's design (D127).</summary>
    public VerificationFloorplanSnapshot Floorplan { get; init; } = new(null, null);

    /// <summary>True when <see cref="Floorplan"/> is the stored snapshot; false prints <see cref="ShieldingVerificationReportService.TodaysDesignNote"/>.</summary>
    public bool FloorplanIsSnapshot { get; init; }

    /// <summary>Print the plain-language summary as the first page (SHD.14); on by default.</summary>
    public bool IncludePlainSummary { get; init; } = true;
}

/// <summary>Reports recorded verification values without recalculating or changing the saved record.</summary>
public static class ShieldingVerificationReportService
{
    /// <summary>Printed under the drawing of a Draft verification, or one saved before the surveyed plan was stored with it (D127).</summary>
    public const string TodaysDesignNote = "Plan as of today's design: the plan is stored with the verification once it is completed.";
    public static ShieldingVerificationReportData CreateData(Sites site, Units unit, ShieldingDesign design,
        ShieldingVerification verification)
    {
        var stored = VerificationFloorplanSnapshot.DrawnFor(verification);
        var floorplan = stored ?? VerificationFloorplanSnapshot.Of(design);
        var plan = FloorplanModel.FromJson(floorplan.FloorplanData);
        using var underlay = ImageService.TryLoad(plan.UnderlayPath);
        var markers = verification.Points.Where(p => p.X.HasValue && p.Y.HasValue)
            .Select(p => new FloorplanMarker(p.X!.Value, p.Y!.Value, p.Label ?? "Point", p.Result switch
            {
                VerificationResults.Pass => FloorplanMarkerState.Pass,
                VerificationResults.Fail => FloorplanMarkerState.Fail,
                VerificationResults.Incomplete or VerificationResults.Inconclusive => FloorplanMarkerState.Warning,
                _ => FloorplanMarkerState.Pending
            })).Concat(verification.Voids.Where(v => v.X.HasValue && v.Y.HasValue)
                .Select(v => new FloorplanMarker(v.X!.Value, v.Y!.Value, v.Label ?? "Void", FloorplanMarkerState.Void))).ToList();
        var drawing = ExportService.RenderFloorplanPng(plan, underlay, false, markers: markers);
        if (drawing is null)
        {
            using var imported = ImageService.TryLoad(floorplan.FloorplanImagePath);
            drawing = ExportService.ToPng(imported);
        }
        var photos = verification.Photos.OrderBy(p => p.SortOrder).Select(p =>
        {
            using var image = ImageService.TryLoad(VerificationPhotoStore.Resolve(p));
            var barrier = verification.Barriers.FirstOrDefault(b => b.BarrierKey == p.BarrierKey)?.BarrierName ?? p.BarrierKey;
            var owner = p.OwnerKind switch
            {
                PhotoOwnerKinds.Point => verification.Points.FirstOrDefault(x => x.PointKey == p.OwnerKey)?.Label ?? p.OwnerKey,
                PhotoOwnerKinds.Void => verification.Voids.FirstOrDefault(x => x.VoidKey == p.OwnerKey)?.Label ?? p.OwnerKey,
                PhotoOwnerKinds.Inspection => InspectionItems.Find(p.OwnerKey)?.Name ?? p.OwnerKey,
                _ => null
            };
            return new VerificationReportPhoto(string.Join(" · ", new[] { p.OwnerKind, barrier, owner, p.Caption }
                .Where(s => !string.IsNullOrWhiteSpace(s))), ExportService.ToPng(image));
        }).ToList();
        return new(site, unit, design, verification, drawing, photos)
        {
            Letterhead = PracticeBrandManager.LoadLetterhead(), Floorplan = floorplan, FloorplanIsSnapshot = stored is not null
        };
    }

    internal static string Text(object? value) => value switch
    {
        null => "—",
        bool flag => flag ? "Yes" : "No",
        double d => d.ToString("0.#####", CultureInfo.CurrentCulture),
        DateTime date => date.ToString("g", CultureInfo.CurrentCulture),
        _ => string.IsNullOrWhiteSpace(value.ToString()) ? "—" : value.ToString()!
    };

    /// <summary>A date-only field (calibration due, reference date): no time of day.</summary>
    internal static string DateText(DateTime? value) => value is { } d ? d.ToString("d", CultureInfo.CurrentCulture) : "—";

    /// <summary>A time of day recorded with a date; "not recorded" when absent.</summary>
    internal static string TimeText(TimeSpan? value) =>
        value is { } t ? DateTime.Today.Add(t).ToString("t", CultureInfo.CurrentCulture) : "not recorded";

    public static byte[] GeneratePdf(ShieldingVerificationReportData data)
    {
        using var output = new MemoryStream();
        Generate(data, output);
        return output.ToArray();
    }

    public static void Generate(ShieldingVerificationReportData data, Stream output)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
        var v = data.Verification;
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.Letter.Landscape());
            page.Margin(32);
            page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(9).FontColor("#111113"));
            page.Header().Column(header =>
            {
                header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, data.Letterhead));
                header.Item().Text("Shielding verification report").FontSize(17).Bold();
                header.Item().Text($"{data.Site.Name} · {ExportService.UnitLabel(data.Unit)} · {v.Date:d}");
            });
            page.Footer().Row(row =>
            {
                row.RelativeItem().Text($"Olympus · Verification {v.Id} · Version {v.Version} · {Status(v)}").FontSize(8);
                row.AutoItem().Text(t => { t.CurrentPageNumber(); t.Span(" / "); t.TotalPages(); });
            });
            page.Content().PaddingVertical(12).Column(col =>
            {
                col.Spacing(8);
                if (data.IncludePlainSummary)
                {
                    col.Item().Element(c => PlainSummaryPdf.Compose(c, ShieldingPlainSummary.ForVerification(v),
                        $"Shielding survey of {ExportService.UnitLabel(data.Unit)}", $"{data.Site.Name} · surveyed {v.Date:d}"));
                    col.Item().PageBreak();
                }

                Line(col, "Record", $"{Status(v)} · Result: {Text(v.Result)} · {Text(v.ResultReason)}");
                Line(col, "Design reference (current)", $"{data.Design.Name} · {data.Design.RevisionDisplay}");
                Line(col, "Unit", $"{data.Unit.Modality} · S/N {data.Unit.SerialNumber}");
                Line(col, "Surveyor / method", $"{Text(v.Surveyor)} · {v.Method}");
                Line(col, "Meter snapshot", $"{Text(v.MeterName)} · S/N {Text(v.MeterSerialNumber)} · Calibration due {DateText(v.MeterCalibrationDue)} · Maximum {Text(v.MeterMaxReading)} {v.ReadingUnit}");
                if (v.IsCheckSource)
                    Line(col, "Check-source snapshot", $"{Text(v.SourceName)} · {Text(v.SourceNuclide)} · {Text(v.SourceActivity)} {Text(v.SourceActivityUnit)} at {DateText(v.SourceReferenceDate)} {TimeText(v.SourceReferenceTime)} · Calibration due {DateText(v.SourceCalibrationDue)} · Surveyed {DateText(v.Date)} {TimeText(v.SurveyTime)}");
                else
                    Line(col, "X-ray beam", $"{Text(v.XrayKvp)} kVp · {Text(v.XrayMas)} mAs · Filtration {Text(v.XrayFiltration)}");
                Line(col, "Measurement settings", $"{v.DetectionMode} · {v.ReadingUnit} · Background {Text(v.Background)} · Reference tolerance {v.ReferenceTolerancePercent}% · Pass fraction {Text(v.PassFraction)}");
                if (ReadingUnitNote(v) is { } unitNote) col.Item().Text(unitNote).Italic();
                Line(col, "Signature", v.IsSigned ? $"{Text(v.SignedBy)}, {Text(v.SignedCredentials)} · {Text(v.SignedDate)} · Version {v.Version}" : "Unsigned");
                Line(col, "Notes", Text(v.Notes));
                col.Item().Text("Results below are the saved verification results; export does not recalculate them.").Italic();
                if (v.Barriers.Count == 0) col.Item().Text("No barriers recorded.");
                foreach (var b in v.Barriers)
                {
                    col.Item().PaddingTop(8).Text($"{b.BarrierName ?? b.BarrierKey} — {Text(b.Result)}").FontSize(12).Bold();
                    Line(col, "Specification snapshot", $"{Text(b.Material)} · Specified {Text(b.SpecifiedThickness)} · Required {Text(b.RequiredLeadEquivalent)} mm Pb equivalent");
                    Line(col, "Result reason / notes", $"{Text(b.ResultReason)} · {Text(b.Notes)}");
                    Line(col, "Thickness result", Text(b.ThicknessResult));
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c => { c.RelativeColumn(1); c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(2); });
                        table.Header(h => { foreach (var title in new[] { "Point", "Geometry (m)", $"Readings ({v.ReadingUnit})", "Stored calculation", "Result / notes" }) h.Cell().Element(Cell).Text(title).Bold(); });
                        foreach (var p in v.PointsFor(b))
                        {
                            table.Cell().Element(Cell).Text($"{Text(p.Label)}\nPosition: {Text(p.X)}, {Text(p.Y)}");
                            table.Cell().Element(Cell).Text($"Source–barrier: {Text(p.SourceDistance)}\nBarrier–detector: {Text(p.DetectorDistance)}\nOpen distance: {Text(p.OpenDistance)}");
                            table.Cell().Element(Cell).Text($"Open: {Text(p.OpenReading)}\nShielded: {Text(p.ShieldedReading)}\nBackground: {Text(p.PointBackground ?? v.Background)}\nCount time: {Text(p.CountTimeSeconds)} s");
                            table.Cell().Element(Cell).Text($"Transmission: {Text(p.Transmission)}\nInferred: {p.InferredDisplay}\nSpecified: {Text(p.SpecifiedLeadEquivalent)} mm Pb\nBelow detection: {Text(p.BelowDetection)}\nMeets required: {Text(p.MeetsRequired)}");
                            table.Cell().Element(Cell).Text($"{Text(p.Result)}\n{Text(p.ResultReason)}\n{Text(p.Notes)}");
                        }
                    });
                    Line(col, "Inspection", $"{Text(b.InspectionResult)} · {Text(b.InspectionStage)} · Height: {b.InspectionHeightText}");
                    foreach (var item in v.InspectionFor(b)) Line(col, item.Label, $"{Text(item.Result)} · {Text(item.Notes)}");
                    Line(col, "Void test", $"{Text(b.VoidTestResult)} · {Text(b.VoidTestMethod)} · Coverage: {Text(b.VoidTestCoverage)} · Baseline: {Text(b.VoidBaseline)} · Threshold factor: {Text(b.VoidThresholdFactor)} · Threshold: {Text(b.VoidThreshold)}");
                    foreach (var item in v.VoidsFor(b))
                        Line(col, item.Label ?? "Void", $"Position ({Text(item.X)}, {Text(item.Y)}) m · Height {Text(item.HeightAboveFloor)} m · Size {Text(item.ApproximateSize)} · Reading {Text(item.Reading)} {v.ReadingUnit} · {Text(item.Description)} · {Text(item.Notes)}");
                }
                col.Item().PaddingTop(8).Text(data.FloorplanIsSnapshot ? "Floorplan as surveyed" : "Current design floorplan").Bold();
                if (data.FloorplanImage is { Length: > 0 }) col.Item().MaxHeight(340).Image(data.FloorplanImage).FitArea();
                else col.Item().Text("Floorplan unavailable or not recorded.");
                if (!data.FloorplanIsSnapshot) col.Item().Text(TodaysDesignNote).Italic();
                col.Item().Text("Point circles show saved results; crosses mark recorded voids. Only records with floorplan coordinates are shown.").FontSize(8);
                foreach (var photo in data.Photos)
                {
                    col.Item().PaddingTop(8).Text(photo.Caption).Bold();
                    if (photo.Image is { Length: > 0 }) col.Item().MaxHeight(300).Image(photo.Image).FitArea();
                    else col.Item().Text("Photograph unavailable or unreadable.");
                }
            });
        })).WithMetadata(new DocumentMetadata { Title = "Shielding verification report", Author = v.Surveyor ?? "Olympus", Creator = data.Letterhead.CreatorName }).GeneratePdf(output);
    }

    /// <summary>The µSv note printed under the measurement settings, signed or not (A04-22); null for other units.</summary>
    internal static string? ReadingUnitNote(ShieldingVerification v) => ReadingUnits.ComparisonNote(v.ReadingUnit);

    internal static string Status(ShieldingVerification v) => v.IsSigned ? "Signed" : v.IsComplete ? "Complete — unsigned" : "Draft";
    private static IContainer Cell(IContainer c) => c.BorderBottom(0.5f).BorderColor("#D4D4D8").Padding(4);
    private static void Line(ColumnDescriptor col, string label, string value) => col.Item().Text(t => { t.Span(label + ": ").SemiBold(); t.Span(value); });
}
