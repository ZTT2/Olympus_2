using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using SkiaSharp;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// The practice summary page (round 4): grid info panels and instruments, the practice summary table and comments box, rules
/// of a set width, italic text, header blocks left off the first page, and the signer's handwritten signature. DB-free.
/// </summary>
public sealed class PracticeSummaryTests : IDisposable
{
    private const string Accent = "#104378";
    private const string SignatureInk = "#E01010";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-signatures-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static ReportLayout Layout(params ReportBlock[] body)
    {
        var layout = new ReportLayout { Body = body.ToList() };
        layout.Styles.Accent = Accent;
        return layout;
    }

    private static byte[] Pdf(ReportLayout layout, ReportContext? context = null) =>
        ReportRenderer.Render(layout, context ?? ReportTestContext.Sample(), new RenderOptions());

    private static string Flat(byte[] pdf) => Regex.Replace(string.Join(" ", PdfText.PageTexts(pdf)), @"\s+", "");

    private static ReportBlock B(string type, string props, string id = "b1") => ReportTestContext.Block(type, props, id);

    /// <summary>A white picture with a thick stroke in <paramref name="ink"/> across it.</summary>
    private static byte[] Picture(int width, int height, string ink)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { Color = SKColor.Parse(ink), StrokeWidth = height / 4f, IsAntialias = false };
            canvas.DrawLine(width * 0.1f, height / 2f, width * 0.9f, height / 2f, paint);
        }
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // ------------------------------------------------------------------ the signature store

    [Fact]
    public void A_saved_signature_comes_back_as_a_transparent_png_no_larger_than_1000_pixels_and_can_be_removed()
    {
        var store = new UserSignatures(_folder);
        Assert.Null(store.Get(7));
        store.Save(7, Picture(2400, 600, "#000000"));

        var stored = store.Get(7)!;
        Assert.True(File.Exists(Path.Combine(_folder, "7", "signature.png")));
        using var bitmap = SKBitmap.Decode(stored);
        Assert.Equal(1000, bitmap.Width);
        Assert.Equal(250, bitmap.Height);
        Assert.Equal(0, bitmap.GetPixel(5, 5).Alpha);              // the paper is gone
        Assert.Equal(255, bitmap.GetPixel(500, 125).Alpha);        // the stroke stays

        store.Remove(7);
        Assert.Null(store.Get(7));
        store.Remove(7);                                            // removing nothing is fine
        Assert.Null(store.Get(null));
    }

    [Fact]
    public void A_signer_is_found_by_display_name_or_username_ignoring_case()
    {
        var users = new List<User>
        {
            new() { UserId = 1, Username = "pat", FirstName = "Pat", LastName = "Physicist", EMail = "pat@example.com" },
            new() { UserId = 2, Username = "sam", EMail = "sam@example.com" }
        };
        Assert.Equal(1, ReportContextBuilder.UserNamed(users, "pat physicist")!.UserId);
        Assert.Equal(2, ReportContextBuilder.UserNamed(users, " SAM ")!.UserId);
        Assert.Null(ReportContextBuilder.UserNamed(users, "nobody"));
        Assert.Null(ReportContextBuilder.UserNamed(users, null));
    }

    // ------------------------------------------------------------------ the practice signature

    private static ReportBlock PracticeSignature() =>
        B("signature", "{\"style\":\"practice\",\"lines\":[\"{session.physicist}\",\"Medical Physicist\",\"{session.signedEmail}\"]}");

    [Fact]
    public void The_signature_picture_prints_only_when_the_session_is_signed()
    {
        var signature = Picture(600, 160, SignatureInk);
        var unsigned = ReportTestContext.Sample() with { SignatureImage = signature, SignedEmail = "pat@example.com" };
        var draft = Pdf(Layout(PracticeSignature()), unsigned);
        Assert.False(PracticeStyleTests.HasColour(draft, SignatureInk, 12, 20));
        Assert.Contains("PatPhysicist", Flat(draft));

        var signedSession = unsigned.Session;
        signedSession.SignedBy = "Pat Physicist";
        signedSession.SignedDate = new DateTime(2026, 3, 4, 10, 0, 0, DateTimeKind.Utc);
        var signedPdf = Pdf(Layout(PracticeSignature()), unsigned with { Session = signedSession });
        Assert.True(PracticeStyleTests.HasColour(signedPdf, SignatureInk, 12, 20));
        Assert.True(PracticeStyleTests.HasColour(signedPdf, Accent));
        Assert.Contains("pat@example.com", Flat(signedPdf));
    }

    [Fact]
    public void The_email_tokens_read_the_signer_and_the_physicist()
    {
        var context = ReportTestContext.Sample() with { SignedEmail = "signer@example.com", PhysicistEmail = "physicist@example.com" };
        Assert.Equal("signer@example.com / physicist@example.com",
            ReportTokens.Expand("{session.signedEmail} / {session.physicistEmail}", context));
        Assert.Empty(ReportTokenNames.UnknownTokens("{session.signedEmail} {session.physicistEmail}"));
        Assert.Equal("", ReportTokens.Expand("[[Email: {session.signedEmail}]]", ReportTestContext.Sample()));
    }

    // ------------------------------------------------------------------ grids, table, comments

    [Fact]
    public void Grid_info_panels_and_instruments_print_grey_label_cells_beside_their_values()
    {
        var context = ReportTestContext.Sample();
        context.Session.Instruments.Add(new SessionInstrument(1, "Dosimeter", "Unfors X2", "348914", null));
        var panel = B("infoPanel", "{\"style\":\"grid\",\"title\":\"\",\"rows\":[{\"label\":\"Facility\",\"value\":\"{site.name}\"},{\"label\":\"Room\",\"value\":\"{unit.room}\"}]}");
        var instruments = B("instruments", "{\"style\":\"grid\"}", "b2");
        var pdf = Pdf(Layout(panel, instruments), context);
        var flat = Flat(pdf);
        Assert.Contains("FacilityRiversideImaging", flat);
        Assert.Contains("UnforsX2348914", flat);
        Assert.DoesNotContain("TESTEQUIPMENT", flat);
        Assert.True(PracticeStyleTests.HasColour(pdf, ReportStyle.GridLabelFill, 2, 30));
        Assert.False(PracticeStyleTests.HasColour(Pdf(Layout(B("infoPanel", "{\"rows\":[{\"label\":\"Facility\",\"value\":\"x\"}]}"))),
            ReportStyle.GridLabelFill, 2, 30));
    }

    [Fact]
    public void The_practice_summary_table_has_an_accent_header_its_own_headers_and_uncoloured_status_when_asked()
    {
        var practice = B("summaryTable",
            "{\"style\":\"practice\",\"columns\":[\"test\",\"status\"],\"headers\":[\"Medical Physicist Tests\",\"Pass / Fail\"],\"statusColor\":false}");
        var pdf = Pdf(Layout(practice));
        var flat = Flat(pdf);
        Assert.Contains("MedicalPhysicistTests", flat);
        Assert.Contains("Pass/Fail", flat);
        Assert.Contains("kVpaccuracy", flat);
        Assert.True(PracticeStyleTests.HasColour(pdf, Accent, 2, 30));
        Assert.False(PracticeStyleTests.HasColour(pdf, ReportStyle.PassColor, 10));

        var coloured = Pdf(Layout(B("summaryTable", "{\"style\":\"practice\",\"columns\":[\"test\",\"status\"]}")));
        Assert.True(PracticeStyleTests.HasColour(coloured, ReportStyle.PassColor, 10));
        Assert.Contains("Test", Flat(coloured));
        Assert.Contains("Renamed", Flat(Pdf(Layout(B("summaryTable", "{\"headers\":[\"\",\"Renamed\"]}")))));
    }

    [Fact]
    public void The_practice_summary_table_prints_a_Not_performed_test_as_NA_and_the_standard_table_keeps_the_words()
    {
        var context = ReportTestContext.Sample();
        context.Session.Results[2].Status = TestStatus.NotPerformed;
        var practice = Flat(Pdf(Layout(B("summaryTable", "{\"style\":\"practice\",\"columns\":[\"test\",\"status\"]}")), context));
        Assert.Contains("Half-valuelayerN/A", practice);
        Assert.DoesNotContain("Notperformed", practice);
        var standard = Flat(Pdf(Layout(B("summaryTable", "{\"columns\":[\"test\",\"status\"]}")), context));
        Assert.Contains("Half-valuelayerNotperformed", standard);
    }

    [Fact]
    public void A_strict_limit_prints_a_strict_sign()
    {
        var context = ReportTestContext.Sample();
        context.Session.Results[1].LimitMaxExclusive = true;
        context.Session.Results[0].LimitMinExclusive = true;
        var flat = Flat(Pdf(Layout(B("summaryTable", "{\"columns\":[\"test\",\"limits\"]}")), context));
        Assert.Contains("<5.0%", flat);
        Assert.Contains(">76.0and≤84.0kV", flat);
    }

    [Fact]
    public void The_practice_comments_box_has_a_grey_bar_and_accent_text_and_still_hides_when_empty()
    {
        var context = ReportTestContext.Sample();
        context.Session.Notes = "Collimator light was dim";
        var pdf = Pdf(Layout(B("notes", "{\"style\":\"practice\",\"title\":\"Comments\"}")), context);
        Assert.Contains("Comments", Flat(pdf));
        Assert.Contains("Collimatorlightwasdim", Flat(pdf));
        Assert.True(PracticeStyleTests.HasColour(pdf, ReportStyle.GridLabelFill, 2, 30));
        Assert.True(PracticeStyleTests.HasColour(pdf, Accent, 30));

        var empty = Flat(Pdf(Layout(B("notes", "{\"style\":\"practice\",\"title\":\"Comments\"}"), B("text", "{\"text\":\"after\"}", "b2"))));
        Assert.DoesNotContain("Comments", empty);
    }

    [Fact]
    public void A_rule_can_be_short_and_aligned_and_text_can_be_italic()
    {
        var pdf = Pdf(Layout(B("rule", "{\"width\":0.5,\"align\":\"right\",\"color\":\"ink\",\"thickness\":2}"),
            B("rule", "{\"width\":0.3,\"align\":\"center\",\"color\":\"accent\",\"thickness\":2}", "b2"),
            B("text", "{\"text\":\"Slanted statement\",\"italic\":true}", "b3")));
        Assert.Contains("Slantedstatement", Flat(pdf));
        Assert.True(PracticeStyleTests.HasColour(pdf, Accent, 6, 30));
    }

    [Fact]
    public void A_header_block_can_skip_the_first_body_page()
    {
        var layout = Layout(B("text", "{\"text\":\"PAGEONE\"}", "b3"), B("pageBreak", "{}", "b4"), B("text", "{\"text\":\"PAGETWO\"}", "b5"));
        layout.Header.Add(B("text", "{\"text\":\"RUNNINGHEAD\",\"skipFirstPage\":true}", "b1"));
        layout.Header.Add(B("text", "{\"text\":\"ALWAYSHEAD\"}", "b2"));
        var pages = PdfText.PageTexts(Pdf(layout));
        Assert.Equal(2, pages.Count);
        Assert.DoesNotContain("RUNNINGHEAD", pages[0]);
        Assert.Contains("ALWAYSHEAD", pages[0]);
        Assert.Contains("RUNNINGHEAD", pages[1]);
    }

    [Fact]
    public void The_round_four_properties_are_in_the_catalogue_with_todays_look_as_default()
    {
        PropertyDescription P(string type, string name) => BlockCatalogue.Find(type)!.Properties.Single(p => p.Name == name);
        Assert.Equal(new[] { "panel", "grid" }, P("infoPanel", "style").Choices);
        Assert.Equal(new[] { "list", "grid" }, P("instruments", "style").Choices);
        Assert.Equal("standard", P("summaryTable", "style").Default!.GetValue<string>());
        Assert.Equal(PropertyKind.TextList, P("summaryTable", "headers").Kind);
        Assert.True(P("summaryTable", "statusColor").Default!.GetValue<bool>());
        Assert.Equal(new[] { "standard", "practice" }, P("notes", "style").Choices);
        Assert.Equal(new[] { "standard", "practice" }, P("signature", "style").Choices);
        Assert.Equal(1, P("rule", "width").Default!.GetValue<double>());
        Assert.Contains("ink", P("rule", "color").Choices!);
        Assert.False(P("text", "italic").Default!.GetValue<bool>());
        foreach (var type in BlockCatalogue.All.Where(d => d.Placement.HasFlag(BlockPlacement.Header)).Select(d => d.Type))
            Assert.False(P(type, "skipFirstPage").Default!.GetValue<bool>());
    }
}
