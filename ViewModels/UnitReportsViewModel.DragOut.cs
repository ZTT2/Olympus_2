using System.Threading.Tasks;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Q18: the selected unit report dragged out of the Reports grid as its file (the file View opens).</summary>
public sealed partial class UnitReportsViewModel : IDragFileSource
{
    public Task<DragFile?> GetDragFileAsync(object? item) =>
        SelectedReport is { } report ? DragOutFiles.ReadAsync(report.ResolvedFile, report.Title) : Task.FromResult<DragFile?>(null);
}
