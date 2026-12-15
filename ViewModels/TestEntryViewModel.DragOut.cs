using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Q18: a test photo chip dragged out of the test card as its picture file (a read-only copy; the same data Open reads).</summary>
public partial class TestEntryViewModel : IDragFileSource
{
    public async Task<DragFile?> GetDragFileAsync(object? item)
    {
        if (item is not TestPhotoItem photo) return null;
        var data = await Task.Run(() => RecordAttachments.Data(photo.File.Id));
        return data is { Length: > 0 } ? new DragFile(photo.Name, data) : null;
    }
}
