using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Imaging;
using SkiaSharp;

namespace Olympus_2.Tests.Money;

/// <summary>Visit expenses with receipt photos (Q47) and the capital planning report's values (Q94).</summary>
public sealed class ExpenseAndCapitalPlanTests : IDisposable
{
    private readonly MoneyFixture _f = new();
    private static DateTime Today => MoneyFixture.Today;
    public void Dispose() => _f.Dispose();

    /// <summary>A JPEG with an Exif segment that says where it was taken, as a phone writes it.</summary>
    internal static byte[] PhonePicture(int width = 3000, int height = 2000)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap)) canvas.Clear(SKColors.Beige);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        var jpeg = data.ToArray();
        var place = "Exif\0\0GPS 61.2181 N 149.9003 W"u8.ToArray();
        return [0xFF, 0xD8, 0xFF, 0xE1, 0, (byte)(place.Length + 2), .. place, .. jpeg[2..]];
    }

    [Fact]
    public void A_receipt_photo_is_shrunk_and_loses_its_location()
    {
        var picture = PhonePicture();
        Assert.NotNull(ReceiptRules.Problem(picture));
        var receipt = ReceiptPhoto.From(picture, @"C:\Users\someone\IMG_0012.jpg")!;
        Assert.Null(ReceiptRules.Problem(receipt.Jpeg));
        Assert.Equal("IMG_0012.jpg", receipt.Name);
        Assert.Equal(-1, receipt.Jpeg.AsSpan().IndexOf("GPS"u8));
        using var small = SKBitmap.Decode(receipt.Jpeg);
        Assert.Equal(ReceiptPhoto.MaxSide, Math.Max(small.Width, small.Height));
        Assert.Null(ReceiptPhoto.From("no picture"u8.ToArray(), "a.jpg"));
        Assert.Null(ReceiptPhoto.From([], "a.heic"));
        Assert.Equal("Receipt.jpg", ReceiptPhoto.From(PhonePicture(400, 300), " .jpg")!.Name);
        using var asTaken = SKBitmap.Decode(ReceiptPhoto.From(PhonePicture(400, 300), "r.jpg")!.Jpeg);
        Assert.Equal((400, 300), (asTaken.Width, asTaken.Height));   // a small picture is not made larger
        Assert.Throws<ArgumentException>(() => VisitExpenses.Save(0, _f.NorthId, Today, ExpenseKind.Parking, 5m, "USD", null, new ReceiptFile("a.jpg", picture)));
    }

    [Fact]
    public void An_account_sees_and_changes_its_own_expenses_and_an_administrator_all()
    {
        var receipt = ReceiptPhoto.From(PhonePicture(400, 300), "r.jpg");
        GlobalConfig.currentUser = _f.Physicist;
        var mine = VisitExpenses.Save(0, _f.NorthId, Today, ExpenseKind.Hotel, 120.50m, "USD", "One night", receipt);
        GlobalConfig.currentUser = _f.Admin;
        var theirs = VisitExpenses.Save(0, _f.NorthId, Today, ExpenseKind.Parking, 12m, "USD", null, null);
        Assert.Equal(2, VisitExpenses.OfVisit(_f.NorthId, Today).Count);

        GlobalConfig.currentUser = _f.Physicist;
        Assert.Equal(mine, Assert.Single(VisitExpenses.OfVisit(_f.NorthId, Today)).Id);
        Assert.NotNull(VisitExpenses.Receipt(mine));
        Assert.Throws<UnauthorizedAccessException>(() => VisitExpenses.Save(theirs, _f.NorthId, Today, ExpenseKind.Meal, 1m, "USD", null, null));
        Assert.Throws<UnauthorizedAccessException>(() => VisitExpenses.Delete(theirs));

        GlobalConfig.currentUser = _f.Admin;
        UserManager.DeleteUser(_f.Physicist.UserId, _f.Admin.UserId);
        var kept = VisitExpenses.OfVisit(_f.NorthId, Today).Single(e => e.Id == mine);
        Assert.Equal((null, "pat", 120.50m), ((int?)kept.UserId, kept.PersonName, kept.Amount));
    }

    [Theory]
    [InlineData(0, "USD")]
    [InlineData(1.005, "USD")]
    [InlineData(1.5, "JPY")]
    [InlineData(1, "usd")]
    public void An_amount_that_the_currency_does_not_have_is_refused(double amount, string currency) =>
        Assert.Throws<ArgumentException>(() => VisitExpenses.Save(0, _f.NorthId, Today, ExpenseKind.Parking, (decimal)amount, currency, null, null));

    [Fact]
    public void What_nobody_knows_is_not_known_and_every_value_says_where_it_comes_from()
    {
        CapitalPlanUnit Unit(int id) => CapitalPlan.Build("Lakeside Health", [_f.NorthId, _f.SouthId], Today).Units.Single(u => u.UnitId == id);
        Db.Execute("UPDATE Units SET InstallDate = NULL, ManufactureDate = NULL, ReferenceModelID = NULL");
        var unknown = Unit(_f.NorthUnit);
        Assert.Equal(("Not known", "Not known", "Not known", CapitalPlan.NoRule, "Not enough tests"), (unknown.AgeText, unknown.SupportText, unknown.ReplaceByText, unknown.ReplaceByRule, unknown.Trend.Text));

        var model = ReferenceDataManager.AddReferenceModel(new ReferenceModel { Make = "Example", Model = "Scanner 1", Modality = ModalityGroup.CT, Values = { [CapitalPlan.SupportField] = "2029" } });
        Db.Execute("UPDATE Units SET ReferenceModelID = $m, InstallDate = $d WHERE ID = $u", ("$m", model), ("$d", Today.AddYears(-7).ToIsoDay()), ("$u", _f.NorthUnit));
        var known = Unit(_f.NorthUnit);
        Assert.Equal(("2029", "Reference data: Example Scanner 1", 2029, 7), (known.Support!.Text, known.Support.Source, known.ReplaceByYear, known.AgeYears));
        Assert.Equal("The year the maker's support ends", known.ReplaceByRule);

        Assert.Throws<ArgumentException>(() => ReplacementPlans.Save(new ReplacementPlan(_f.NorthUnit, null, null, 2027, " ")));
        Assert.Throws<ArgumentException>(() => ReplacementPlans.Save(new ReplacementPlan(_f.NorthUnit, Today, null, null, null)));
        ReplacementPlans.Save(new ReplacementPlan(_f.NorthUnit, new DateTime(2028, 6, 30), "Letter of the maker", 2027, "Budget of the hospital"));
        var typed = Unit(_f.NorthUnit);
        Assert.Equal((2028, "Letter of the maker", 2027, "Set by staff: Budget of the hospital", true), (typed.Support!.Year, typed.Support.Source, typed.ReplaceByYear, typed.ReplaceByRule, typed.SetByStaff));
        ReplacementPlans.Save(new ReplacementPlan(_f.NorthUnit, null, null, null, null));
        Assert.Equal(0, Db.CountRows("UnitReplacementPlans"));
    }

    [Fact]
    public void The_failure_trend_compares_the_share_of_failed_tests_of_two_years()
    {
        foreach (var (months, result) in new[] { (-20, TestStatus.Pass), (-18, TestStatus.Fail), (-15, TestStatus.Pass), (-8, TestStatus.Fail), (-2, TestStatus.Pass) }) _f.Test(_f.NorthUnit, Today.AddMonths(months), result);
        _f.Test(_f.NorthUnit, Today.AddDays(-1), TestStatus.Fail, TestSession.Draft);   // a draft says nothing yet
        var trend = CapitalPlan.Build("North", [_f.NorthId], Today).Units.Single().Trend;
        Assert.Equal((new FailureYear(3, 1, 0), new FailureYear(2, 1, 0), "More failures", "1 of 2, before 1 of 3"), (trend.Before, trend.Last, trend.Text, trend.Detail));
    }
}
