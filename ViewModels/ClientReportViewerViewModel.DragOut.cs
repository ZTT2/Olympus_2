using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>Q18: a dose report or a document shared with the open site dragged out as a file (what Save PDF and Read give).</summary>
public sealed partial class ClientReportViewerViewModel : IDragFileSource
{
    private readonly DragPrepared _prepared = new();

    public void Prepare(object? item)
    {
        if (item is DoseReportDisplay d) _ = DoseFile(d);
    }

    public Task<DragFile?> GetDragFileAsync(object? item) => item switch
    {
        DoseReportDisplay d => DoseFile(d),
        ResourceItem { HasFile: true } document => DragOutFiles.ReadAsync(document.ResolvedFile, document.Title),
        _ => Task.FromResult<DragFile?>(null)
    };

    private Task<DragFile?> DoseFile(DoseReportDisplay d) => _prepared.Get($"dose|{d.GetHashCode()}", () => Task.Run<DragFile?>(() =>
    {
        d.Letterhead = PracticeBrandManager.LoadLetterhead();
        return new DragFile(DoseReportService.DefaultFileName(d), ReportDocuments.DoseReportPdf(d));
    }));
}
