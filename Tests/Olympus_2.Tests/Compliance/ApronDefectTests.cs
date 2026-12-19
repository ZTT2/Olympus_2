using Olympus.PhantomQa.Xray;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Compliance;
using SkiaSharp;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Compliance;

/// <summary>B5.30: the rejection criteria, reading an apron image and the measurement panel that saves a check with its annotated image.</summary>
public class ApronDefectTests
{
    private static readonly DateTime Today = new(2026, 12, 1);

    private static ApronDefect Defect(int index, string region, double area, double length = 1) => new(index, 10, area, length, 5, 5, region);

    /// <summary>A 200 x 160 grey PNG: the apron (rows 30 to 150, columns 20 to 180) at 100, the beam at 200, one 10 x 10 pixel hole at 255.</summary>
    private static byte[] ApronPng()
    {
        using var bitmap = new SKBitmap(200, 160, SKColorType.Rgba8888, SKAlphaType.Opaque);
        for (var y = 0; y < 160; y++)
            for (var x = 0; x < 200; x++)
            {
                var inside = x >= 20 && x < 180 && y >= 30 && y < 150;
                byte v = !inside ? (byte)200 : x is >= 60 and < 70 && y is >= 60 and < 70 ? (byte)255 : (byte)100;
                bitmap.SetPixel(x, y, new SKColor(v, v, v));
            }

        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    [Fact]
    public void The_shipped_criteria_are_the_three_regions_all_marked_verify_with_summed_area_limits()
    {
        Assert.Equal([0.11, 0.15, 6.7], ApronCriteria.Defaults.Select(c => c.MaxTotalAreaCm2!.Value));
        Assert.All(ApronCriteria.Defaults, c => Assert.Null(c.MaxDefectAreaCm2));
        Assert.Equal(["Thyroid", "Critical organs", "Elsewhere"], ApronCriteria.Defaults.Select(c => c.Region));
        Assert.All(ApronCriteria.Defaults, c => Assert.True(c.Verify));
    }

    [Fact]
    public void A_defect_over_its_regions_limit_rejects_and_the_other_regions_limits_are_their_own()
    {
        var c = ApronCriteria.Defaults;
        var ok = ApronCriteria.Assess([Defect(1, "Elsewhere", 5), Defect(2, "Thyroid", 0.1)], c);
        Assert.False(ok.Reject);
        Assert.Equal("Pass", ok.Verdict);
        var bad = ApronCriteria.Assess([Defect(1, "Elsewhere", 5), Defect(2, "Thyroid", 0.2), Defect(3, "Critical organs", 0.2)], c);
        Assert.True(bad.Reject);
        Assert.Equal(2, bad.Reasons.Count);
        Assert.Contains("Thyroid: defects total 0.2", bad.Reasons[0]);
        Assert.Equal(5.4, bad.TotalAreaCm2, 9);
    }

    [Fact]
    public void Small_pieces_that_are_each_under_the_limit_reject_when_their_sum_is_over_it()
    {
        // Three 0.05 cm² holes in the thyroid region: none is large, the sum 0.15 cm² is over the 0.11 cm² limit.
        var a = ApronCriteria.Assess([Defect(1, "Thyroid", 0.05), Defect(2, "Thyroid", 0.05), Defect(3, "Thyroid", 0.05)], ApronCriteria.Defaults);
        Assert.True(a.Reject);
        Assert.Contains("Thyroid: defects total 0.15", Assert.Single(a.Reasons));
        Assert.Equal("Thyroid: total 0.15 cm², limit 0.11 cm² (verify)", ApronCriteria.RegionTotals([Defect(1, "Thyroid", 0.05), Defect(2, "Thyroid", 0.1)], ApronCriteria.Defaults)[0]);
    }

    [Fact]
    public void A_total_area_and_a_length_limit_work_when_set()
    {
        var rows = ApronCriteria.Defaults.Select(r => r with { MaxTotalAreaCm2 = 0.3, MaxLengthCm = 2 }).ToList();
        var a = ApronCriteria.Assess([Defect(1, "Thyroid", 0.1, 1), Defect(2, "Thyroid", 0.1, 1), Defect(3, "Thyroid", 0.1, 3)], rows);
        Assert.Equal(1, a.Reasons.Count(r => r.Contains("long")));
        Assert.DoesNotContain(a.Reasons, r => r.Contains("total"));   // 0.3 is not over 0.3
        Assert.Contains(ApronCriteria.Assess([Defect(1, "Elsewhere", 0.2), Defect(2, "Elsewhere", 0.2)], rows).Reasons, r => r.Contains("total"));
    }

    [Fact]
    public void Edited_criteria_are_kept_and_a_missing_region_falls_back_to_its_default()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        using (var c = Db.Open()) Db.Execute(c, "CREATE TABLE IF NOT EXISTS AppSettings (Key TEXT NOT NULL PRIMARY KEY, Value TEXT, Uid TEXT)");
        Assert.Equal(0.11, ApronCriteria.Load()[0].MaxTotalAreaCm2);
        ApronCriteria.Save([new ApronCriterion("Thyroid", 0.05, null, null, false), new ApronCriterion("Elsewhere", 0, 3, null, false)]);
        var loaded = ApronCriteria.Load();
        Assert.Equal((0.05, false), (loaded[0].MaxDefectAreaCm2!.Value, loaded[0].Verify));
        Assert.Equal(0.15, loaded[1].MaxTotalAreaCm2);           // not saved: the default
        Assert.Null(loaded[2].MaxDefectAreaCm2);                 // a zero limit means not checked
        Assert.Equal(3, loaded[2].MaxTotalAreaCm2);
        ApronCriteria.Reset();
        Assert.Equal(0.11, ApronCriteria.Load()[0].MaxTotalAreaCm2);
    }

    [Fact]
    public void A_picture_is_read_as_grey_values()
    {
        var image = ApronImageFile.Read("apron.png", ApronPng());
        Assert.Equal((200, 160), (image.Width, image.Height));
        Assert.Equal(100, image.Values[100 * 200 + 100], 0);
        Assert.Equal(255, image.Values[65 * 200 + 65], 0);
        Assert.Throws<InvalidDataException>(() => ApronImageFile.Read("x.png", [1, 2, 3, 4]));
    }

    [Fact]
    public void The_panel_measures_a_hole_and_saves_a_rejected_check_with_the_annotated_image()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var site = db.AddSiteAndUnit().Item1.SiteID!.Value;
        var item = LeadApron.SaveItem(0, site, "Apron", "A-9", null, null, null, null);
        var saved = 0;
        var panel = new ApronDefectPanelViewModel(() => Today, () => saved++);
        panel.SetItem(item, "A-9, Lead apron");
        panel.Load("apron.png", ApronPng());
        Assert.True(panel.HasImage);

        panel.Pick(0, 0, 10, 10);       // marker end 1 (a click: the end point counts)
        panel.Pick(0, 0, 110, 10);      // marker end 2: 100 pixels
        panel.Mode = ApronPickMode.Apron;
        panel.Pick(20, 30, 180, 150);
        panel.MarkerLengthText = "10";
        panel.MeasureCommand.Execute(null);
        var row = Assert.Single(panel.Rows);
        Assert.Equal(1.0, row.Defect.AreaCm2, 6);                 // 100 pixels at 0.1 cm each
        // No critical organs region is tagged: the whole apron is held to the critical limit (0.15 cm²) unless the user says there is none.
        Assert.Equal("Critical organs", row.Defect.Region);
        Assert.StartsWith("Reject", panel.VerdictText);
        Assert.Contains("whole apron", panel.CriticalDefaultText);
        panel.NoCriticalArea = true;
        panel.MeasureCommand.Execute(null);
        Assert.StartsWith("Pass", panel.VerdictText);               // 1 cm² elsewhere is under the 6.7 cm² limit
        Assert.Contains("Elsewhere: total 1 cm², limit 6.7 cm²", panel.RegionTotalsText);

        panel.Mode = ApronPickMode.Thyroid;
        panel.Pick(40, 40, 90, 90);                                 // the hole lies inside: its limit is now 0.11 cm²
        panel.MeasureCommand.Execute(null);
        Assert.StartsWith("Reject", panel.VerdictText);
        Assert.Equal("Thyroid", Assert.Single(panel.Rows).Defect.Region);

        panel.Rows[0].Include = false;                              // a fold, not a hole
        Assert.StartsWith("Pass", panel.VerdictText);
        panel.Rows[0].Include = true;
        panel.SaveAsCheckCommand.Execute(null);

        var check = Assert.Single(LeadApron.ChecksOf(item));
        Assert.Equal((LeadApron.Fluoroscopic, LeadApron.Reject), (check.Kind, check.Result));
        Assert.Contains("Thyroid", check.Findings);
        Assert.Contains("verify", check.Findings);
        Assert.Contains("Polarity from the image", check.Findings);
        Assert.Equal(1, saved);
        var file = Assert.Single(RecordAttachments.For(LeadApron.CheckTable, check.Id));
        Assert.True(RecordAttachments.Data(file.Id)!.Length > 100);
    }

    [Fact]
    public void Measuring_without_a_marker_or_an_apron_area_says_what_is_missing()
    {
        var panel = new ApronDefectPanelViewModel(() => Today, () => { });
        panel.Load("apron.png", ApronPng());
        panel.MeasureCommand.Execute(null);
        Assert.Contains("marker", panel.Message);
        panel.Pick(0, 0, 10, 10);
        panel.Pick(0, 0, 110, 10);
        panel.MeasureCommand.Execute(null);
        Assert.Contains("apron area", panel.Message);
        panel.Load("bad.png", [1, 2, 3]);
        Assert.False(panel.HasImage);
        Assert.NotNull(panel.Message);
    }
}
