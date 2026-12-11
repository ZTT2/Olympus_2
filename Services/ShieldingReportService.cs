using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using QuestPDF;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>Everything the shielding report needs; build it on the UI thread, generate anywhere.</summary>
public sealed record ShieldingReportData(
    Sites Site,
    Units Unit,
    ShieldingDesign Design,
    FloorplanModel? Floorplan,
    byte[]? FloorplanImage)
{
    /// <summary>The practice brand printed at the top of the first page (glossary: report letterhead); none by default.</summary>
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;

    /// <summary>Print the plain-language summary as the first page (SHD.14); on by default.</summary>
    public bool IncludePlainSummary { get; init; } = true;
}

/// <summary>
/// Builds the shielding design summary report (PDF) with QuestPDF. Barrier results are recalculated
/// from the design's inputs with the same <see cref="ArcherCalculator"/> the editor uses, so the
/// report always shows the working behind each number. An approved design prints the values stored at approval and
/// says when today's calculation differs (<see cref="ReportLines"/>, A14-29).
/// </summary>
public static partial class ShieldingReportService
{
    /// <summary>
    /// Gathers a saved design's report inputs, including the rendered floorplan. Call on the UI thread;
    /// then <see cref="GeneratePdf"/> can run anywhere. Refuses a design that is not Approved for a client account
    /// (<see cref="InvalidOperationException"/> with a message for the user; WP-15, M04-2).
    /// </summary>
    public static ShieldingReportData CreateData(Sites site, Units unit, ShieldingDesign design)
    {
        if (!ShieldingManager.IsVisibleTo(GlobalConfig.currentUser, design.Status))
            throw new InvalidOperationException(ShieldingManager.NotAvailableToClientMessage);
        var floorplan = FloorplanModel.FromJson(design.FloorplanData);
        var underlay = ImageService.TryLoad(floorplan.UnderlayPath);
        var image = ExportService.RenderFloorplanPng(floorplan, underlay, showGrid: false)
                    ?? ExportService.ToPng(ImageService.TryLoad(design.FloorplanImagePath));
        return new ShieldingReportData(site, unit, design, CalculationFloorplan(floorplan), image)
        {
            Letterhead = PracticeBrandManager.LoadLetterhead()
        };
    }

    // Grayscale palette to match the app.
    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";
    private const string Fill = "#F4F4F5";
    private const string HeaderFill = "#E4E4E7";
    private const string Warn = "#B42318";

    private static readonly CultureInfo C = CultureInfo.CurrentCulture;
    private static bool _configured;

    private static void Configure()
    {
        if (_configured) return;
        // Community licence: free for individuals, non-profits and organisations under USD 1M annual
        // revenue. Larger organisations need a QuestPDF Professional/Enterprise licence.
        Settings.License = LicenseType.Community;
        // Never fail a report over a single unusual character typed into a name or note.
        Settings.ThrowOnMissingTextGlyphs = false;
        _configured = true;
    }

    /// <summary>One barrier as the report prints it; <see cref="ApprovalNote"/> is printed with it (A14-29).</summary>
    internal sealed record BarrierLine(ShieldingBarrier Barrier, BarrierResult Result, ThicknessParser.Additional? Additional)
    {
        public string? ApprovalNote { get; init; }
    }

    public static byte[] GeneratePdf(ShieldingReportData data)
    {
        using var ms = new MemoryStream();
        Generate(data, ms);
        return ms.ToArray();
    }

    public static void Generate(ShieldingReportData data, Stream output)
    {
        Configure();
        if (data.Design.IsNm && RadionuclideDataService.BlockedMessage is { } blocked)
            throw new InvalidOperationException(blocked);
        var lines = ReportLines(data.Design, data.Floorplan);
        var corrections = CorrectionNotes(data.Design, DateTime.Today);

        Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.Letter.Landscape());
                page.Margin(0.55f, Unit.Inch);
                page.PageColor(Colors.White);
                // Lato ships with QuestPDF (covers Latin, Greek and the superscripts used here), so the
                // report looks the same on Windows, macOS and Linux without relying on system fonts.
                page.DefaultTextStyle(s => s.FontSize(8.5f).FontColor(Ink).FontFamily("Lato"));

                page.Header().Column(h =>
                {
                    h.Item().ShowOnce().Element(l => ReportLetterhead.Compose(l, data.Letterhead));
                    h.Item().Element(c => Header(c, data));
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(14);
                    if (data.IncludePlainSummary)
                    {
                        var plain = ShieldingPlainSummary.ForDesign(lines.Select(l => ShieldingPlainSummary.From(l.Barrier, l.Result, l.Additional)).ToList());
                        col.Item().Element(c => PlainSummaryPdf.Compose(c, plain, data.Design.Name ?? "Shielding design",
                            $"{data.Site.Name} · {ExportService.UnitLabel(data.Unit)}"));
                        col.Item().PageBreak();
                    }

                    col.Item().Element(c => TitleBlock(c, data));
                    col.Item().Element(c => InfoPanels(c, data));
                    col.Item().Element(c => ResultsTable(c, lines, data.Design, corrections));
                    if (data.Design.IsNm && data.Floorplan is { Sources.Count: > 0 } nmPlan)
                        col.Item().Element(c => NmSourcesTable(c, nmPlan));
                    if (RadionuclideDataNote(data) is { } dataNote)
                        col.Item().Text(dataNote).FontSize(7.5f).FontColor(Warn);
                    col.Item().Element(c => FloorplanSection(c, data));
                    if (data.Floorplan is { Zones.Count: > 0 } fp)
                        col.Item().Element(c => ZonesTable(c, fp));
                    col.Item().Element(c => CalculationDetails(c, lines));
                    if (!string.IsNullOrWhiteSpace(data.Design.Notes))
                        col.Item().Element(c => Section(c, "Notes", inner => inner.Text(data.Design.Notes!)));
                    col.Item().Element(c => MethodSection(c, data.Design));
                });
                page.Footer().Element(f => Footer(f, data));
            });
        })
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Shielding Design – {data.Design.Name}",
            Author = data.Design.Designer ?? "Olympus",
            Subject = $"{data.Site.Name} – {ExportService.UnitLabel(data.Unit)}",
            Creator = data.Letterhead.CreatorName,
            Producer = "Olympus (QuestPDF)"
        })
        .GeneratePdf(output);
    }

    // ------------------------------------------------------------------ calculation

    /// <summary>The floorplan the report calculates a saved design's barriers with: none when the plan is empty.</summary>
    internal static FloorplanModel? CalculationFloorplan(ShieldingDesign design) =>
        CalculationFloorplan(FloorplanModel.FromJson(design.FloorplanData));

    private static FloorplanModel? CalculationFloorplan(FloorplanModel floorplan) => floorplan.IsEmpty ? null : floorplan;

    /// <summary>A barrier's result exactly as the report calculates it (for tests).</summary>
    internal static BarrierResult CalculateBarrier(ShieldingDesign d, ShieldingBarrier b, FloorplanModel? plan) =>
        Calculate(d, b, plan).Result;

    private static BarrierLine Calculate(ShieldingDesign d, ShieldingBarrier b, FloorplanModel? plan)
    {
        var primary = b.BarrierType == "Primary";
        var wall = b.WallId is null ? null : plan?.Walls.FirstOrDefault(w => w.Id == b.WallId);
        if (d.IsOutside)
        {
            var outside = OutsideDesign.RequirementFrom(b.RequiredByDesigner, b.Material);
            var outsideAdditional = outside.Ok && outside.RequiredThickness is not null
                ? ThicknessParser.AdditionalNeeded(b.Thickness, outside.RequiredThickness, outside.RequiredLeadEquivalent, b.Material)
                : null;
            return new BarrierLine(b, outside, outsideAdditional);
        }

        if (d.IsNm)
        {
            var nmSources = plan?.NmSourcesFor(wall)
                            ?? (b.Distance is > 0 && plan is not null ? plan.NmSourcesAt(b.Distance.Value) : new List<NmSourceInput>());
            var nm = NmShieldingCalculator.Calculate(new NmBarrierInputs(nmSources, b.Material, b.OccupancyFactor, b.DesignGoal,
                d.NmHourlyCheck ?? true));
            var nmAdditional = nm.Ok
                ? ThicknessParser.AdditionalNeeded(b.Thickness, nm.RequiredThickness, nm.RequiredLeadEquivalent, b.Material)
                : null;
            return new BarrierLine(b, nm, nmAdditional);
        }

        if (d.IsCt)
        {
            var ct = CtShieldingCalculator.Calculate(new CtBarrierInputs(
                d.HeadProceduresPerWeek, d.BodyProceduresPerWeek, d.HeadDlp, d.BodyDlp, d.CtContrastRepeatPercent, d.CtKvp,
                b.Material, b.Distance, b.OccupancyFactor, b.DesignGoal, primary, plan?.CtSharesFor(wall)));
            var ctAdditional = ct.Ok
                ? ThicknessParser.AdditionalNeeded(b.Thickness, ct.RequiredThickness, ct.RequiredLeadEquivalent, b.Material)
                : null;
            return new BarrierLine(b, ct, ctAdditional);
        }

        var sources = plan?.CombinedSourcesFor(wall, d.PatientsPerWeek, d.WorkloadPerPatient);
        var result = ArcherCalculator.Calculate(new BarrierInputs(
            d.WorkloadDistribution,
            d.PatientsPerWeek,
            d.WorkloadPerPatient,
            primary,
            b.Material,
            b.Distance,
            b.OccupancyFactor,
            primary ? b.UseFactor ?? 1 : 1,
            b.DesignGoal,
            b.Preshielding,
            b.PreshieldingCustom,
            d.BeamKvp,
            d.TubeOutput,
            b.SecondaryKerma,
            sources));

        var additional = result.Ok
            ? ThicknessParser.AdditionalNeeded(b.Thickness, result.RequiredThickness, result.RequiredLeadEquivalent, b.Material)
            : null;
        return new BarrierLine(b, result, additional);
    }

    // ------------------------------------------------------------------ page chrome

    private static void Header(IContainer c, ShieldingReportData data)
    {
        c.BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text("SHIELDING DESIGN REPORT").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                col.Item().Text(data.Design.Name ?? "Shielding design").FontSize(11).SemiBold();
            });
            row.RelativeItem().AlignRight().Column(col =>
            {
                col.Item().AlignRight().Text($"{data.Site.Name} · {ExportService.UnitLabel(data.Unit)}").FontSize(8.5f);
                col.Item().AlignRight().Text($"{data.Design.RevisionDisplay} · {data.Design.Status ?? "—"}")
                    .FontSize(8).FontColor(Muted);
            });
        });
    }

    private static void Footer(IContainer c, ShieldingReportData data)
    {
        c.BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
        {
            row.RelativeItem().Text(
                    $"Generated {DateTime.Now.ToString("g", C)} by Olympus · Method: {(data.Design.IsOutside ? "outside design (not calculated)" : data.Design.IsNm ? "AAPM TG-108 (2006)" : "NCRP Report No. 147 (2004)")}")
                .FontSize(7.5f).FontColor(Muted);
            row.AutoItem().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Muted));
                t.Span("Page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        });
    }

    // ------------------------------------------------------------------ sections

    private static void TitleBlock(IContainer c, ShieldingReportData data)
    {
        var site = data.Site;
        var address = string.Join(", ", new[]
        {
            site.AddressLine1, site.AddressLine2, site.City,
            string.Join(" ", new[] { site.State, site.ZIP }.Where(s => !string.IsNullOrWhiteSpace(s)))
        }.Where(s => !string.IsNullOrWhiteSpace(s)));

        c.Column(col =>
        {
            col.Item().Text(data.Design.Name ?? "Shielding design").FontSize(20).SemiBold();
            col.Item().Text($"{site.Name} · {data.Unit.Modality} · {ExportService.UnitLabel(data.Unit)}" +
                            (string.IsNullOrWhiteSpace(data.Unit.Room) ? "" : $" · Room {data.Unit.Room}"))
                .FontSize(10.5f).FontColor(Muted);
            if (address.Length > 0)
                col.Item().Text(address).FontSize(8.5f).FontColor(Muted);
        });
    }

    private static void InfoPanels(IContainer c, ShieldingReportData data)
    {
        var d = data.Design;
        var u = data.Unit;
        var s = data.Site;

        c.Row(row =>
        {
            row.Spacing(12);
            row.RelativeItem().Element(x => KeyValuePanel(x, "Facility & equipment", new (string, string?)[]
            {
                ("Site", s.Name),
                ("Facility", s.FacilityName),
                ("Modality", u.Modality),
                ("Make / model", ExportService.UnitLabel(u)),
                ("Serial number", u.SerialNumber),
                ("Room", u.Room),
                ("Department", u.Department)
            }));

            row.RelativeItem().Element(x => KeyValuePanel(x, "Design", new (string, string?)[]
            {
                ("Design type", d.DesignType),
                ("Status", d.Status),
                ("Revision", d.Revision?.ToString(C)),
                ("Designer", d.Designer),
                ("Created", d.CreatedDate?.ToLocalTime().ToString("d", C)),
                ("Last modified", d.ModifiedDate?.ToLocalTime().ToString("d", C)),
                ("Barriers", d.Barriers.Count.ToString(C))
            }));

            if (d.IsOutside)
            {
                row.RelativeItem().Element(x => KeyValuePanel(x, "Outside design", new (string, string?)[]
                {
                    ("Outside designer", d.OutsideDesigner),
                    ("Company", d.OutsideCompany),
                    ("Design report", d.OutsideReportReference),
                    ("Calculation", "None in Olympus: requirements as specified by the outside designer")
                }));
                return;
            }

            if (d.IsNm)
            {
                var nuclides = data.Floorplan?.Sources.Select(s => s.Nuclide).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
                row.RelativeItem().Element(x => KeyValuePanel(x, "Nuclear medicine (AAPM TG-108 method)", new (string, string?)[]
                {
                    ("Source locations", (data.Floorplan?.Sources.Count ?? 0).ToString(C)),
                    ("Nuclides", nuclides is { Count: > 0 } ? string.Join(", ", nuclides) : null),
                    ("Patients per week (all locations)", Num(data.Floorplan?.Sources.Sum(s => s.PatientsPerWeek), "0.#")),
                    ("Design goals", "mSv/week (dose)"),
                    ("0.02 mSv in any hour", d.NmHourlyCheck ?? true ? "Checked for uncontrolled areas" : "Not checked"),
                    ("Transmission data", "Per nuclide: TG-108, Oumano 2025, Smith & Stabin lead layers")
                }));
                return;
            }

            if (d.IsCt)
            {
                row.RelativeItem().Element(x => KeyValuePanel(x, "CT workload (NCRP 147 DLP method)", new (string, string?)[]
                {
                    ("Head procedures per week", Num(d.HeadProceduresPerWeek, "0.#")),
                    ("Head DLP per procedure", Num(d.HeadDlp, "0.#", " mGy·cm")),
                    ("Body procedures per week", Num(d.BodyProceduresPerWeek, "0.#")),
                    ("Body DLP per procedure", Num(d.BodyDlp, "0.#", " mGy·cm")),
                    ("With and without contrast", Num(d.CtContrastRepeatPercent ?? 0, "0.#", " %")
                                                  + $" (× {NcrpCtData.ContrastFactor(d.CtContrastRepeatPercent).ToString("0.##", C)})"),
                    ("Secondary kerma at 1 m", Num(CtShieldingCalculator.WeeklyKermaAt1m(d.HeadProceduresPerWeek,
                        d.BodyProceduresPerWeek, d.HeadDlp, d.BodyDlp, d.CtContrastRepeatPercent), "0.###", " mGy/wk")),
                    ("Transmission data (α, β, γ)", d.CtKvp is { } ck ? $"NCRP 147 CT scatter, {ck} kVp" : null)
                }));
                return;
            }

            var dataSource = d.BeamKvp is { } kvp
                ? $"NCRP 147 Table A.1 at {kvp} kVp"
                : "Workload-distribution fits (constants file)";
            row.RelativeItem().Element(x => KeyValuePanel(x, "Workload", new (string, string?)[]
            {
                ("Workload distribution", d.WorkloadDistribution),
                ("Patients per week (N)", Num(d.PatientsPerWeek, "0.#")),
                ("Workload per patient (W)", Num(d.WorkloadPerPatient, "0.###", " mA·min")),
                ("Total weekly workload", Num(d.TotalWorkload, "0.#", " mA·min/wk")),
                ("Transmission data (α, β, γ)", dataSource),
                ("Primary kerma K_P¹", d.TubeOutput is > 0
                    ? $"Tube output {d.TubeOutput.Value.ToString("0.####", C)} mGy/mA·min × W"
                    : "NCRP 147 Table 4.5"),
                ("Secondary kerma K_sec¹", "NCRP 147 Table 4.7")
            }));
        });
    }

    private static void ResultsTable(IContainer c, IReadOnlyList<BarrierLine> lines, ShieldingDesign design,
        IReadOnlyList<LeadEquivalentCorrection> corrections)
    {
        Section(c, "Barrier requirements", body =>
        {
            if (lines.Count == 0)
            {
                body.Text("No barriers have been defined.").FontColor(Muted);
                return;
            }

            body.Column(outer =>
            {
                outer.Item().Table(t =>
                {
                    t.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(18);   // #
                        cols.RelativeColumn(1.6f); // barrier
                        cols.RelativeColumn(0.9f); // type
                        cols.RelativeColumn(1.4f); // adjacent
                        cols.RelativeColumn(1.1f); // material
                        cols.RelativeColumn(0.55f); // d
                        cols.RelativeColumn(0.5f); // T
                        cols.RelativeColumn(0.5f); // U
                        cols.RelativeColumn(0.6f); // P
                        cols.RelativeColumn(1.6f); // preshield / Ksec
                        cols.RelativeColumn(0.9f); // existing
                        cols.RelativeColumn(1.0f); // required
                        cols.RelativeColumn(0.8f); // Pb eq
                        cols.RelativeColumn(1.0f); // additional
                    });

                    t.Header(h =>
                    {
                        foreach (var title in new[]
                                 {
                                     "#", "Barrier", "Type", "Adjacent area", "Material", "d (m)", "T", "U", design.IsNm ? "P (mSv/wk)" : "P (mGy/wk)",
                                     design.IsOutside ? "Specified" : "Preshielding / K¹sec", "Existing",
                                     design.IsOutside ? "Required (designer)" : "Required", "Pb equiv.", "Additional"
                                 })
                            h.Cell().Element(HeaderCell).Text(title).SemiBold().FontSize(7.5f);
                    });

                    var i = 0;
                    foreach (var line in lines)
                    {
                        i++;
                        var b = line.Barrier;
                        var r = line.Result;
                        var primary = b.BarrierType == "Primary";
                        var shade = i % 2 == 0;

                        Cell(t, shade).Text(i.ToString(C)).FontColor(Muted);
                        Cell(t, shade).Text(b.Name ?? "—").SemiBold();
                        Cell(t, shade).Text(b.BarrierType ?? "—");
                        Cell(t, shade).Text(b.AdjacentArea ?? "—");
                        Cell(t, shade).Text(b.Material ?? "—");
                        Cell(t, shade).Text(Num(b.Distance, "0.##"));
                        Cell(t, shade).Text(Num(b.OccupancyFactor, "0.###"));
                        Cell(t, shade).Text(primary && !design.IsCt && !design.IsNm ? Num(b.UseFactor ?? 1, "0.###") : "—");
                        Cell(t, shade).Text(Num(b.DesignGoal, "0.###"));
                        Cell(t, shade).Text(design.IsOutside
                            ? string.IsNullOrWhiteSpace(b.SpecifiedThickness) ? "—" : b.SpecifiedThickness!
                            : design.IsNm
                            ? "TG-108 sources"
                            : design.IsCt
                            ? "CT scatter (DLP)"
                            : primary
                                ? PreshieldLabel(b)
                                : NcrpTable47.Normalize(b.SecondaryKerma));
                        Cell(t, shade).Text(string.IsNullOrWhiteSpace(b.Thickness) ? "—" : b.Thickness!);

                        if (!r.Ok)
                        {
                            Cell(t, shade).Text("Not calculated").FontColor(Warn);
                            Cell(t, shade).Text("—");
                            Cell(t, shade).Text("—");
                            continue;
                        }

                        var req = design.IsOutside
                            ? string.IsNullOrWhiteSpace(b.RequiredByDesigner) ? "—" : b.RequiredByDesigner!
                            : r.RequiredThickness is > 0 ? Num(r.RequiredThickness, "0.##", " mm") : "None";
                        Cell(t, shade).Text(req).SemiBold();
                        Cell(t, shade).Text(ShieldingMaterials.IsLead(b.Material) ? "—" : Num(r.RequiredLeadEquivalent, "0.##", " mm"));
                        var add = line.Additional;
                        var addText = add is null
                            ? "—"
                            : add.Value.Millimetres <= 0
                                ? "0 mm"
                                : add.Value.Millimetres.ToString("0.##", C) + (add.Value.InLead ? " mm Pb" : " mm");
                        var addCell = Cell(t, shade).Text(addText);
                        if (add is { Millimetres: > 0 }) addCell.SemiBold();
                    }
                });

                var problems = lines.Where(l => !l.Result.Ok).ToList();
                foreach (var p in problems)
                    outer.Item().PaddingTop(3).Text($"{p.Barrier.Name}: {p.Result.Problem}").FontSize(7.5f).FontColor(Warn);
                foreach (var l in lines.Where(l => l.ApprovalNote is not null))
                    outer.Item().PaddingTop(3).Text($"{l.Barrier.Name ?? "Barrier"}: {l.ApprovalNote}").FontSize(7.5f).FontColor(Warn);
                CorrectionLines(outer, corrections);
            });
        });
    }

    private static void FloorplanSection(IContainer c, ShieldingReportData data)
    {
        c.ShowEntire().Element(x => Section(x, "Floorplan", body =>
        {
            if (data.FloorplanImage is null)
            {
                body.Text("No floorplan has been drawn or imported for this design.").FontColor(Muted);
                return;
            }

            body.Column(col =>
            {
                col.Item().Border(0.75f).BorderColor(Rule).Padding(4).MaxHeight(320)
                    .AlignCenter().Image(data.FloorplanImage).FitArea();
                col.Item().PaddingTop(4).Text(
                        "Dashed lines show the source-to-barrier distances; d is measured to the occupied point 0.3 m beyond each barrier.")
                    .FontSize(7.5f).FontColor(Muted);
            });
        }));
    }

    private static void NmSourcesTable(IContainer c, FloorplanModel fp)
    {
        Section(c, "Source locations", body =>
        {
            body.Table(t =>
            {
                t.ColumnsDefinition(cols =>
                {
                    cols.RelativeColumn(1.6f);
                    cols.RelativeColumn(0.8f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(0.8f);
                    cols.RelativeColumn(0.8f);
                    cols.RelativeColumn(0.8f);
                    cols.RelativeColumn(1.4f);
                });
                t.Header(h =>
                {
                    foreach (var title in new[] { "Location", "Nuclide", "Activity", "Patients/wk", "Delay (h)", "Time (h)", "Source" })
                        h.Cell().Element(HeaderCell).Text(title).SemiBold().FontSize(7.5f);
                });
                var i = 0;
                foreach (var s in fp.Sources)
                {
                    var shade = ++i % 2 == 0;
                    var n = RadionuclideDataService.Get(s.Nuclide);
                    var body = s.IsVial
                        ? "Vial / syringe"
                        : $"Patient, body × {(s.BodyTransmission ?? n?.DefaultBodyTransmission ?? 1).ToString("0.##", C)}" +
                          (s.VoidsBeforeArriving ? ", voided × 0.85" : "");
                    Cell(t, shade).Text(fp.SourceLabel(s)).SemiBold();
                    Cell(t, shade).Text(s.Nuclide ?? "—");
                    Cell(t, shade).Text(s.ActivityMBq > 0
                        ? $"{s.ActivityMBq.ToString("0.#", C)} MBq ({(s.ActivityMBq / 37).ToString("0.##", C)} mCi)"
                        : "—");
                    Cell(t, shade).Text(Num(s.PatientsPerWeek, "0.#"));
                    Cell(t, shade).Text(Num(s.DelayHours, "0.##"));
                    Cell(t, shade).Text(Num(s.HoursAtLocation, "0.##"));
                    Cell(t, shade).Text(body);
                }
            });
        });
    }

    private static void ZonesTable(IContainer c, FloorplanModel fp)
    {
        Section(c, "Occupied areas", body =>
        {
            body.Table(t =>
            {
                t.ColumnsDefinition(cols =>
                {
                    cols.RelativeColumn(1.4f);
                    cols.RelativeColumn(3f);
                    cols.RelativeColumn(0.7f);
                    cols.RelativeColumn(1f);
                    cols.RelativeColumn(0.9f);
                });
                t.Header(h =>
                {
                    foreach (var title in new[] { "Area", "Description", "Occupancy T", "Area type", "P (mGy/wk)" })
                        h.Cell().Element(HeaderCell).Text(title).SemiBold().FontSize(7.5f);
                });
                var i = 0;
                foreach (var z in fp.Zones)
                {
                    var shade = ++i % 2 == 0;
                    Cell(t, shade).Text(z.Name ?? "Area").SemiBold();
                    Cell(t, shade).Text(string.IsNullOrWhiteSpace(z.Description) ? "—" : z.Description!);
                    Cell(t, shade).Text(z.Occupancy.ToString("0.###", C));
                    Cell(t, shade).Text(z.AreaType);
                    Cell(t, shade).Text(z.DesignGoal.ToString("0.##", C));
                }
            });
        });
    }

    private static void CalculationDetails(IContainer c, IReadOnlyList<BarrierLine> lines)
    {
        if (lines.Count == 0) return;
        Section(c, "Calculation details", body =>
        {
            body.Column(col =>
            {
                col.Spacing(8);
                foreach (var line in lines)
                {
                    var b = line.Barrier;
                    col.Item().ShowEntire().Border(0.75f).BorderColor(Rule).Padding(7).Column(inner =>
                    {
                        inner.Spacing(2);
                        inner.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"{b.Name ?? "Barrier"}  ·  {b.BarrierType}  ·  {b.Material}").SemiBold();
                            r.AutoItem().Text(line.Result.Ok
                                    ? line.Result.RequiredThickness is > 0
                                        ? $"Required {line.Result.RequiredThickness.Value.ToString("0.##", C)} mm"
                                        : "No shielding required"
                                    : "Not calculated")
                                .SemiBold().FontColor(line.Result.Ok ? Ink : Warn);
                        });
                        if (line.ApprovalNote is { } approvalNote)
                            inner.Item().Text(approvalNote).FontSize(8).FontColor(Warn);
                        foreach (var step in line.Result.Detail.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                            inner.Item().Text(step).FontSize(8).FontColor(step.StartsWith("Note", StringComparison.Ordinal) ? Muted : Ink);
                        if (line.Additional is { } add)
                            inner.Item().Text(add.Millimetres <= 0
                                    ? $"Existing ({b.Thickness}) is sufficient – additional = 0 mm"
                                    : $"Additional = max(0, required − existing{(string.IsNullOrWhiteSpace(b.Thickness) ? " (none)" : $" {b.Thickness}")}) = {add.Millimetres.ToString("0.##", C)} {(add.InLead ? "mm Pb" : "mm " + b.Material)}")
                                .FontSize(8).SemiBold();
                        if (!string.IsNullOrWhiteSpace(b.Notes))
                            inner.Item().Text("Notes: " + b.Notes).FontSize(8).FontColor(Muted);
                    });
                }
            });
        });
    }

    private static readonly string[] CtMethodLines =
    {
        "Barrier requirements follow NCRP Report No. 147, Structural Shielding Design for Medical X-Ray Imaging Facilities (2004), Section 5.6 (CT, DLP method).",
        "Secondary air kerma per procedure at 1 m from the isocentre: K¹sec(head) = κ_head · DLP (κ_head = 9 × 10⁻⁵ cm⁻¹); K¹sec(body) = 1.2 · κ_body · DLP (κ_body = 3 × 10⁻⁴ cm⁻¹). Multiplied by 1 + f for the share f of procedures scanned with and without contrast.",
        "Unshielded air kerma: K(0) = Σ sᵢ · (N_head · K¹head + N_body · K¹body) / dᵢ², with each isocentre's share sᵢ of the workload and its distance dᵢ to the occupied point.",
        "Required transmission: B = P / (T · K(0)). Thickness from the inverse Archer equation with the NCRP 147 CT-scatter fits (lead, concrete) at the selected kVp; other materials use Table A.1 primary-beam fits and are flagged.",
        "CT barriers are secondary barriers: no use factor and no preshielding.",
        "Design goals P: 0.1 mGy/wk air kerma for controlled areas, 0.02 mGy/wk for uncontrolled areas. Distances are to an occupied point 0.3 m beyond the barrier.",
        "Additional shielding = max(0, required − existing). Existing values entered as lead equivalents (\"mm Pb\") are compared with the required lead equivalent.",
        "This report is a design aid. Results must be reviewed and approved by a qualified expert and checked against applicable state regulations before construction."
    };

    private static readonly string[] NmMethodLines =
    {
        "Barrier requirements follow AAPM Task Group 108, PET and PET/CT Shielding Requirements (Madsen et al. 2006), applied to every nuclide in the radionuclide data.",
        "Weekly dose from each source location: D = N · A₀ · F · f_body · Γ · t · R_t / d², with F = e^(−λ·t_delay) for decay before arriving, R_t = 1.443 · (T½/t) · (1 − e^(−0.693·t/T½)) for decay during the time t, f_body the body transmission (TG-108: 0.64 for F-18 patients; 1 for vials) and × 0.85 when the patient voids first.",
        "Γ: TG-108's 0.143 µSv·m²/(MBq·h) for F-18; other nuclides use the air-kerma rate constant from Smith & Stabin (2012) taken as dose, unless radionuclide-data.json gives a dose rate constant. Barriers note when the air-kerma value is used.",
        "Each source location is attenuated by its own nuclide's broad-beam transmission curve; the thickness x solves T · Σ Dᵢ · Bᵢ(x) = P. Where a nuclide has no data for the barrier material, the barrier is not calculated.",
        "Design goals P in mSv/week: 0.1 for controlled areas, 0.02 for uncontrolled areas. Distances are to an occupied point 0.3 m beyond the barrier.",
        "When the hourly check is on, uncontrolled areas must also receive no more than 0.02 mSv in any one hour (each location's first hour, one patient at a time, summed; no occupancy factor). The larger thickness is required.",
        "PET/CT rooms: the CT scanner's own shielding is a separate CT design (NCRP 147 DLP method).",
        "Additional shielding = max(0, required − existing). Existing values entered as lead equivalents (\"mm Pb\") are compared with the required lead equivalent.",
        "This report is a design aid. Results must be reviewed and approved by a qualified expert and checked against applicable state regulations before construction."
    };

    private static readonly string[] OutsideMethodLines =
    {
        "This design was produced outside Olympus and is recorded here as specified by the outside designer named above. Olympus has not calculated the barrier requirements.",
        "Specified: the shielding the design calls for. Required (designer): the requirement stated in the outside report. Lead equivalents are given where the requirement is stated in lead.",
        "Additional shielding = max(0, required − existing), where both can be read.",
        "Results must be reviewed and approved by a qualified expert and checked against applicable state regulations before construction."
    };

    private static void MethodSection(IContainer c, ShieldingDesign design)
    {
        var ct = design.IsCt;
        Section(c, "Method and assumptions", body =>
        {
            body.Column(col =>
            {
                col.Spacing(3);
                foreach (var line in design.IsOutside ? OutsideMethodLines : design.IsNm ? NmMethodLines : ct ? CtMethodLines : new[]
                         {
                             "Barrier requirements follow NCRP Report No. 147, Structural Shielding Design for Medical X-Ray Imaging Facilities (2004).",
                             "Unshielded air kerma: K(0) = K¹ · U · N / d², with K¹ scaled by W / W_norm. Primary K_P¹ from Table 4.5 (or measured tube output × W); secondary K_sec¹ from Table 4.7 for the selected component.",
                             "Required transmission: B = P / (T · K(0)). Thickness from the inverse Archer equation x = 1/(αγ) · ln[(B^−γ + β/α)/(1 + β/α)].",
                             "Primary barriers: preshielding x_pre (Table 4.6 or custom) is subtracted, x_barrier = max(0, x − x_pre). Use factor U applies to primary barriers only.",
                             "Design goals P: 0.1 mGy/wk air kerma for controlled areas, 0.02 mGy/wk for uncontrolled areas. Distances are to an occupied point 0.3 m beyond the barrier.",
                             "Additional shielding = max(0, required − existing). Existing values entered as lead equivalents (\"mm Pb\") are compared with the required lead equivalent.",
                             "This report is a design aid. Results must be reviewed and approved by a qualified expert and checked against applicable state regulations before construction."
                         })
                    col.Item().Row(r =>
                    {
                        r.ConstantItem(10).Text("•").FontColor(Muted);
                        r.RelativeItem().Text(line).FontSize(8);
                    });
            });
        });
    }

    // ------------------------------------------------------------------ helpers

    private static void Section(IContainer c, string title, Action<IContainer> body)
    {
        // Start the section on a new page rather than leave its heading alone at the bottom.
        c.EnsureSpace(110).Column(col =>
        {
            col.Item().PaddingBottom(5).BorderBottom(0.75f).BorderColor(Rule)
                .Text(title.ToUpperInvariant()).FontSize(8).SemiBold().FontColor(Muted).LetterSpacing(0.06f);
            col.Item().PaddingTop(6).Element(body);
        });
    }

    private static void KeyValuePanel(IContainer c, string title, IEnumerable<(string Key, string? Value)> rows)
    {
        c.Border(0.75f).BorderColor(Rule).Background(Fill).Padding(8).Column(col =>
        {
            col.Spacing(3);
            col.Item().PaddingBottom(2).Text(title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted)
                .LetterSpacing(0.06f);
            foreach (var (key, value) in rows)
            {
                col.Item().Row(r =>
                {
                    r.RelativeItem(1.1f).Text(key).FontColor(Muted);
                    r.RelativeItem(1.6f).Text(string.IsNullOrWhiteSpace(value) ? "—" : value!);
                });
            }
        });
    }

    private static IContainer HeaderCell(IContainer c) =>
        c.Background(HeaderFill).PaddingVertical(4).PaddingHorizontal(4);

    private static IContainer Cell(TableDescriptor t, bool shade)
    {
        // ShowEntire keeps each row on one page instead of splitting it across a page break.
        var cell = t.Cell().ShowEntire().BorderBottom(0.5f).BorderColor(Rule);
        if (shade) cell = cell.Background(Fill);
        return cell.PaddingVertical(3.5f).PaddingHorizontal(4);
    }

    private static string PreshieldLabel(ShieldingBarrier b) =>
        b.Preshielding == ShieldingConstantsService.PreshieldCustom
            ? $"Custom {Num(b.PreshieldingCustom, "0.##", " mm")}"
            : string.IsNullOrWhiteSpace(b.Preshielding) ? ShieldingConstantsService.PreshieldNone : b.Preshielding!;

    private static string Num(double? v, string format, string suffix = "") =>
        v is { } x ? x.ToString(format, C) + suffix : "—";
}
