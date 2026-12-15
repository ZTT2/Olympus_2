using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Q18: a Resources document in the library tree dragged out as its file (the same file Read opens).</summary>
public sealed partial class ResourceLibraryViewModel : IDragFileSource
{
    public Task<DragFile?> GetDragFileAsync(object? item) =>
        item is LibraryLeaf { Item: ResourceItem document } ? DragOutFiles.ReadAsync(document.ResolvedFile, document.Title) : Task.FromResult<DragFile?>(null);
}
