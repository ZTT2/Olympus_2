using System.Linq;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>The generic contact sheet PDF (DCM.18): one page montage, more pages when many tiles, the title on every page.</summary>
public class ContactSheetPdfTests
{
    private static ContactSheet Sheet(int tiles, int columns = 3, ContactSheetPaper paper = ContactSheetPaper.Letter, ReportLetterhead? letterhead = null) =>
        new("ACR Head contact sheet", ["Study 2026-12-11 · ACR Head", "CT Room 1"],
            Enumerable.Range(1, tiles).Select(i => new ContactSheetTile(AccreditationWorksheetTests.Png(128, 96, (byte)(i * 10 % 255)),
                [$"Tile {i}", "W 400 L 40"])).ToList(), columns, paper, letterhead);

    private static IReadOnlyList<string> Pages(ContactSheet sheet)
    {
        var pdf = ContactSheetPdf.GeneratePdf(sheet);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        return PdfText.PageTexts(pdf);
    }

    [Fact]
    public void One_tile_prints_on_one_page_with_the_title_and_caption()
    {
        var pages = Pages(Sheet(1));
        Assert.Single(pages);
        Assert.Contains("ACR Head contact sheet", pages[0]);
        Assert.Contains("CT Room 1", pages[0]);
        Assert.Contains("Tile 1", pages[0]);
    }

    [Fact]
    public void Six_tiles_in_three_columns_fit_on_one_page()
    {
        var sheet = Sheet(6);
        Assert.Equal(1, ContactSheetPdf.PageCount(sheet));
        var pages = Pages(sheet);
        Assert.Single(pages);
        Assert.All(Enumerable.Range(1, 6), i => Assert.Contains($"Tile {i}", pages[0]));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Twenty_tiles_run_onto_more_pages_in_order(int columns)
    {
        var sheet = Sheet(20, columns, letterhead: new ReportLetterhead("Cascade Medical Physics", ["1 Main St"], null));
        var pages = Pages(sheet);
        Assert.True(pages.Count > 1);
        Assert.Equal(ContactSheetPdf.PageCount(sheet), pages.Count);
        Assert.All(pages, p => Assert.Contains("ACR Head contact sheet", p));
        Assert.Contains("1 Main St", pages[0]);
        Assert.DoesNotContain("1 Main St", pages[1]);   // the letterhead prints on the first page only
        int perPage = ContactSheetPdf.TilesPerPage(sheet);
        Assert.Contains($"Tile {perPage}", pages[0]);
        Assert.Contains($"Tile {perPage + 1}", pages[1]);
        Assert.Contains("Tile 20", pages[^1]);
    }

    [Fact]
    public void Columns_are_kept_between_two_and_four_and_landscape_paper_works()
    {
        Assert.Equal(ContactSheetPdf.MinColumns, ContactSheetPdf.ColumnsOf(Sheet(1, columns: 1)));
        Assert.Equal(ContactSheetPdf.MaxColumns, ContactSheetPdf.ColumnsOf(Sheet(1, columns: 9)));
        var landscape = Sheet(6, 2, ContactSheetPaper.A4Landscape);
        Assert.Equal(ContactSheetPdf.PageCount(landscape), Pages(landscape).Count);
        Assert.Throws<InvalidOperationException>(() => ContactSheetPdf.GeneratePdf(Sheet(0)));
        Assert.EndsWith(".pdf", ContactSheetPdf.FileName("ACR Head contact sheet", new DateTime(2026, 12, 11)));
    }
}
