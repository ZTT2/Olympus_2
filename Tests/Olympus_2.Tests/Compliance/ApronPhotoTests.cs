using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Compliance;

/// <summary>Q42: a photo of a lead item loses its camera data when attached, and the reject list is a PDF of the items that failed their latest check.</summary>
public class ApronPhotoTests
{
    /// <summary>A 40 by 20 picture as the given format, with an EXIF orientation of 6 (turned a quarter) put in front of a JPEG.</summary>
    private static byte[] Picture(SkiaSharp.SKEncodedImageFormat format, bool exif)
    {
        using var bitmap = new SkiaSharp.SKBitmap(40, 20);
        using (var canvas = new SkiaSharp.SKCanvas(bitmap)) canvas.Clear(SkiaSharp.SKColors.Red);
        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        var bytes = image.Encode(format, 90).ToArray();
        if (!exif) return bytes;
        byte[] app1 = [0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'M', (byte)'M', 0, 0x2A, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
        return [0xFF, 0xD8, .. app1, .. bytes[2..]];
    }

    private static int Attach(TestDatabase db, string fileName, byte[] data)
    {
        GlobalConfig.currentUser = Admin;
        var site = db.AddSiteAndUnit().Item1.SiteID!.Value;
        var item = LeadApron.SaveItem(0, site, "Apron", "A-1", null, "Room 2", null, null);
        var check = LeadApron.AddCheck(item, LeadApron.Visual, "Pass", Today, null, "Admin");
        return RecordAttachments.Add(LeadApron.CheckTable, check, fileName, data, DateTime.Now);
    }

    private static (int Width, int Height, bool HasExif) Inspect(int attachment)
    {
        var bytes = RecordAttachments.Data(attachment)!;
        using var codec = SkiaSharp.SKCodec.Create(new MemoryStream(bytes))!;
        return (codec.Info.Width, codec.Info.Height, System.Text.Encoding.Latin1.GetString(bytes).Contains("Exif", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("photo.jpg", SkiaSharp.SKEncodedImageFormat.Jpeg)]
    [InlineData("photo.png", SkiaSharp.SKEncodedImageFormat.Png)]
    [InlineData("photo.webp", SkiaSharp.SKEncodedImageFormat.Webp)]
    public void Each_photo_is_kept_as_a_new_jpeg_without_camera_data(string name, SkiaSharp.SKEncodedImageFormat format)
    {
        using var db = TestDatabase.Create();
        var id = Attach(db, name, Picture(format, exif: false));
        Assert.Equal("photo.jpg", RecordAttachments.For(LeadApron.CheckTable, 1).Single(a => a.Id == id).FileName);
        var (w, h, exif) = Inspect(id);
        Assert.Equal((40, 20), (w, h));
        Assert.False(exif);
    }

    [Fact]
    public void A_jpeg_turned_by_its_camera_data_is_kept_upright_with_the_data_gone()
    {
        using var db = TestDatabase.Create();
        var turned = Picture(SkiaSharp.SKEncodedImageFormat.Jpeg, exif: true);
        Assert.Contains("Exif", System.Text.Encoding.Latin1.GetString(turned));
        var (w, h, exif) = Inspect(Attach(db, "photo.jpeg", turned));
        Assert.Equal((20, 40), (w, h));                                           // its rotation is applied to the pixels
        Assert.False(exif);
    }

    [Fact]
    public void A_picture_that_cannot_be_decoded_is_refused_with_a_message_and_a_heic_one_says_how_to_get_a_jpeg()
    {
        using var db = TestDatabase.Create();
        var junk = System.Text.Encoding.ASCII.GetBytes("this is no picture at all");
        var png = Assert.Throws<ArgumentException>(() => Attach(db, "photo.png", junk));
        Assert.Contains("can not be read as a picture", png.Message);
        using var second = TestDatabase.Create();
        var heic = Assert.Throws<ArgumentException>(() => Attach(second, "photo.heic", junk));
        Assert.Contains("HEIC", heic.Message);
        Assert.Empty(RecordAttachments.For(LeadApron.CheckTable, 1));
    }

    private static DateTime Today => DateTime.Today;

    [Fact]
    public void The_reject_list_holds_the_items_whose_latest_check_failed_and_makes_a_pdf()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (siteRow, _) = db.AddSiteAndUnit();
        var site = siteRow.SiteID!.Value;
        var bad = LeadApron.SaveItem(0, site, "Apron", "A-BAD", null, "Room 2", null, null);
        var good = LeadApron.SaveItem(0, site, "ThyroidShield", "T-OK", null, null, null, null);
        LeadApron.AddCheck(bad, LeadApron.Visual, "Reject", Today.AddDays(-2), "Crack at the fold", "Admin");
        LeadApron.AddCheck(good, LeadApron.Visual, "Pass", Today.AddDays(-2), null, "Admin");
        var lines = RejectListSheet.Lines(new Dictionary<string, int> { [siteRow.Name!] = site }, Today);
        var line = Assert.Single(lines);
        Assert.Equal("A-BAD", line.ItemCode);
        Assert.Equal("Crack at the fold", line.Findings);
        var pdf = RejectListSheet.GeneratePdf(lines, Today, new ReportLetterhead("Practice", [], null));
        Assert.True(pdf.Length > 500);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal("Reject-list_" + Today.ToString("yyyy-MM-dd") + ".pdf", RejectListSheet.FileName(Today));
    }
}
