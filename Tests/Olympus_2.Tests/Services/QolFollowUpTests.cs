using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Services;

/// <summary>A3 follow-up: marked test photos in the report, the drag-out file cache, and the locked copy's name.</summary>
public class QolFollowUpTests
{
    private static RecordAttachment Pic(string name) => new(1, name, 10, DateTime.Today, null);

    [Fact]
    public void A_picked_marked_copy_prints_in_place_of_its_original()
    {
        var files = new[] { Pic("Plate.png"), Pic("Plate-marked.png") };
        Assert.Equal(["Plate-marked.png"], TestPhotos.PrintedPhotos(files).Select(f => f.FileName));
    }

    [Fact]
    public void A_marked_copy_that_is_not_picked_stays_out_and_the_original_prints()
    {
        var files = new[] { Pic("Plate.png"), Pic(TestPhotos.MarkedCopyName("Plate-marked.png", inReport: false)) };
        Assert.Equal(["Plate.png"], TestPhotos.PrintedPhotos(files).Select(f => f.FileName));
    }

    [Fact]
    public void Pictures_without_a_marked_copy_all_print()
    {
        var files = new[] { Pic("A.png"), Pic("B.jpg") };
        Assert.Equal(2, TestPhotos.PrintedPhotos(files).Count);
    }

    [Fact]
    public async Task A_drag_file_made_ahead_is_reused_for_the_same_key_and_not_for_another()
    {
        var prepared = new DragPrepared();
        var made = 0;
        Task<DragFile?> Make() { made++; return Task.FromResult<DragFile?>(null); }
        await prepared.Get("a", Make);
        await prepared.Get("a", Make);
        Assert.Equal(1, made);
        await prepared.Get("b", Make);
        Assert.Equal(2, made);
    }

    [Fact]
    public void The_locked_copy_never_replaces_the_saved_pdf_or_an_earlier_locked_copy()
    {
        var path = Path.Combine("C:", "Reports", "Report.pdf");
        Assert.Equal(Path.Combine("C:", "Reports", "Report (locked).pdf"), PdfPasswordViewModel.LockedNameFor(path, _ => false));
        var taken = new[] { Path.Combine("C:", "Reports", "Report (locked).pdf") };
        Assert.Equal(Path.Combine("C:", "Reports", "Report (locked 2).pdf"), PdfPasswordViewModel.LockedNameFor(path, p => taken.Contains(p)));
    }
}
