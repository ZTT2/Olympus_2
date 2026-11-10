using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using SkiaSharp;
using Xunit;

namespace Olympus_2.Tests.Reporting;

public class SessionBlocksTests
{
    private static string Render(ReportBlock block, ReportContext context)
    {
        var layout = new ReportLayout { Body = new List<ReportBlock> { block } };
        var renderers = SessionBlocks.All.ToDictionary(r => r.Type);
        var pdf = ReportRenderer.Render(layout, context, new RenderOptions(), renderers);
        return string.Join(" ", PdfText.PageTexts(pdf)).Replace("\r", " ").Replace("\n", " ");
    }

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(30, 90, 160));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    [Fact]
    public void Notes_FromSession_PrintsTheSessionNotes()
    {
        var context = ReportTestContext.Sample();
        context.Session.Notes = "Collimator checked after the repair.";

        var text = Render(ReportTestContext.Block("notes", "{\"title\":\"Remarks\"}"), context);

        Assert.Contains("REMARKS", text);
        Assert.Contains("Collimator checked after the repair.", text);
    }

    [Fact]
    public void Notes_FromSuite_PrintsTheSuiteGeneralNotes()
    {
        var context = ReportTestContext.Sample() with
        {
            Protocol = new TestProtocol { GeneralNotes = new List<string> { "Use the 5 mm phantom.", "Warm up for ten minutes." } }
        };

        var text = Render(ReportTestContext.Block("notes", "{\"source\":\"suite\"}"), context);

        Assert.Contains("Use the 5 mm phantom.", text);
        Assert.Contains("Warm up for ten minutes.", text);
    }

    [Fact]
    public void Notes_Empty_IsHidden()
    {
        var context = ReportTestContext.Sample();

        var text = Render(ReportTestContext.Block("notes", "{\"title\":\"Remarks\"}"), context);

        Assert.DoesNotContain("REMARKS", text);
    }

    [Fact]
    public void Signature_Unsigned_ShowsTokensAndDate()
    {
        var context = ReportTestContext.Sample();

        var text = Render(ReportTestContext.Block("signature"), context);

        Assert.Contains("Medical physicist: Pat Physicist", text);
        Assert.Contains("Date", text);
        Assert.DoesNotContain("ELECTRONICALLY SIGNED", text);
    }

    [Fact]
    public void Signature_Signed_PrintsTheElectronicSignatureAndAmendment()
    {
        var context = ReportTestContext.Sample();
        context.Session.SignedBy = "Pat Physicist";
        context.Session.SignedCredentials = "MSc";
        context.Session.SignedDate = new DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc);
        context.Session.Version = 2;

        var text = Render(ReportTestContext.Block("signature"), context);

        Assert.Contains("ELECTRONICALLY SIGNED", text);
        Assert.Contains("Amended after signing: version 2.", text);
        Assert.DoesNotContain("Medical physicist:", text);
    }

    [Fact]
    public void Signature_ShowSignedFalse_PrintsTheLinesOnASignedSession()
    {
        var context = ReportTestContext.Sample();
        context.Session.SignedBy = "Pat Physicist";
        context.Session.SignedCredentials = "MSc";
        context.Session.SignedDate = new DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc);

        var text = Render(ReportTestContext.Block("signature", "{\"showSigned\":false}"), context);

        Assert.Contains("Medical physicist: Pat Physicist", text);
        Assert.Contains("Date", text);
        Assert.DoesNotContain("ELECTRONICALLY SIGNED", text);
    }

    [Fact]
    public void KeyImages_PerRowOne_PrintsEveryCaption()
    {
        var context = ReportTestContext.Sample() with
        {
            KeyImages = new List<ReportImage>
            {
                new(Png(120, 80), "Entrance dose"),
                new(Png(120, 80), "Beam profile")
            }
        };

        var text = Render(ReportTestContext.Block("keyImages", "{\"perRow\":1,\"showCaptions\":true}"), context);

        Assert.Contains("IMAGES", text);
        Assert.Contains("Entrance dose", text);
        Assert.Contains("Beam profile", text);
    }

    [Fact]
    public void KeyImages_PerRowThree_PrintsEveryCaption()
    {
        var context = ReportTestContext.Sample() with
        {
            KeyImages = new List<ReportImage>
            {
                new(Png(60, 60), "First"),
                new(Png(60, 60), "Second"),
                new(Png(60, 60), "Third"),
                new(Png(60, 60), "Fourth")
            }
        };

        var text = Render(ReportTestContext.Block("keyImages", "{\"perRow\":3}"), context);

        Assert.Contains("First", text);
        Assert.Contains("Second", text);
        Assert.Contains("Third", text);
        Assert.Contains("Fourth", text);
    }

    [Fact]
    public void KeyImages_ShowCaptionsFalse_HidesCaptionsButMissingPictureCaptionPrints()
    {
        var context = ReportTestContext.Sample() with
        {
            KeyImages = new List<ReportImage>
            {
                new(Png(120, 80), "Hidden caption"),
                new(Array.Empty<byte>(), "Missing picture caption")
            }
        };

        var text = Render(ReportTestContext.Block("keyImages", "{\"showCaptions\":false}"), context);

        Assert.DoesNotContain("Hidden caption", text);
        Assert.Contains("Missing picture caption", text);
    }

    [Fact]
    public void KeyImages_NoImages_IsHidden()
    {
        var context = ReportTestContext.Sample();

        var text = Render(ReportTestContext.Block("keyImages", "{\"title\":\"Pictures\"}"), context);

        Assert.DoesNotContain("PICTURES", text);
    }

    [Fact]
    public void FollowUps_Open_ListsOnlyOpenFollowUps()
    {
        var context = ReportTestContext.Sample() with
        {
            FollowUps = new List<ReportFollowUp>
            {
                new("Replace the collimator lamp", "High", true, new DateTime(2026, 4, 1)),
                new("Closed cable fault", "Low", false, null)
            }
        };

        var text = Render(ReportTestContext.Block("followUps"), context);

        Assert.Contains("Replace the collimator lamp", text);
        Assert.DoesNotContain("Closed cable fault", text);
    }

    [Fact]
    public void FollowUps_All_ListsClosedFollowUpsToo()
    {
        var context = ReportTestContext.Sample() with
        {
            FollowUps = new List<ReportFollowUp>
            {
                new("Replace the collimator lamp", "High", true, new DateTime(2026, 4, 1)),
                new("Closed cable fault", "Low", false, null)
            }
        };

        var text = Render(ReportTestContext.Block("followUps", "{\"filter\":\"all\"}"), context);

        Assert.Contains("Replace the collimator lamp", text);
        Assert.Contains("Closed cable fault", text);
    }

    [Fact]
    public void FollowUps_NothingToList_IsHidden()
    {
        var context = ReportTestContext.Sample() with
        {
            FollowUps = new List<ReportFollowUp> { new("Closed cable fault", "Low", false, null) }
        };

        var text = Render(ReportTestContext.Block("followUps", "{\"title\":\"Actions\"}"), context);

        Assert.DoesNotContain("ACTIONS", text);
        Assert.DoesNotContain("Closed cable fault", text);
    }

    [Fact]
    public void FollowUps_PrintTheDueDateOnlyWhenThereIsOne()
    {
        var context = ReportTestContext.Sample() with
        {
            FollowUps = new List<ReportFollowUp>
            {
                new("Replace the collimator lamp", "High", true, new DateTime(2026, 4, 1)),
                new("Check the cable", null, true, null)
            }
        };

        var text = Render(ReportTestContext.Block("followUps"), context);

        Assert.Contains("High · Due", text);
        Assert.Contains("No severity", text);
        Assert.DoesNotContain("no due date", text);
        Assert.DoesNotContain("No severity · Due", text);
    }
}
