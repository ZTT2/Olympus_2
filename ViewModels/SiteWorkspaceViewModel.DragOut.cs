using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>Q18: a Site Workspace row (a test, a site document, a unit report) dragged out as a file.</summary>
public sealed partial class SiteWorkspaceViewModel : IDragFileSource
{
    private readonly DragPrepared _prepared = new();

    public void Prepare(object? item)
    {
        if (item is WorkspaceRow row) _ = Source(row);   // makes a test's report PDF while the row is held
    }

    public Task<DragFile?> GetDragFileAsync(object? item) => item is WorkspaceRow row ? Source(row) : Task.FromResult<DragFile?>(null);

    private Task<DragFile?> Source(WorkspaceRow row)
    {
        if (_record is not { } r || !row.IsRecord) return Task.FromResult<DragFile?>(null);
        if (r.Sessions.Concat(r.ImportedTests).FirstOrDefault(s => SessionKey(s) == row.Key) is { } session)
            return _prepared.Get(row.Key, () => ReportPdf(r.Site, session));
        if (r.Documents.FirstOrDefault(d => DocumentKey(d) == row.Key) is { } document)
            return FileOf(document.ResolvedFile, document.Title);
        if (r.Reports.FirstOrDefault(x => ReportKey(x) == row.Key) is { } report)
            return FileOf(report.Report.ResolvedFile, report.Report.Title);
        return Task.FromResult<DragFile?>(null);
    }

    /// <summary>The same PDF as View Report (a client copy), made the way Save PDF makes it.</summary>
    private async Task<DragFile?> ReportPdf(Sites site, WorkspaceSession s)
    {
        DragFile? file = null;
        await TryAsync("Drag report", async () =>
        {
            var session = await Task.Run(() => s.Session.Id is { } id ? TestManager.GetSession(id) : null)
                          ?? throw new InvalidOperationException("The test no longer exists.");
            var pdf = await TestReportService.GeneratePdfAsync(site, s.Unit, session, new RenderOptions(ClientCopy: true), CancellationToken.None);
            file = new DragFile(TestReportService.DefaultFileName(site, s.Unit, session), pdf);
        }, failure: "Could not create the report to drag.");
        return file;
    }

    private async Task<DragFile?> FileOf(string? path, string? title)
    {
        var file = await DragOutFiles.ReadAsync(path, title);
        if (file is null) NotifyUser("Drag file", "The file is missing from the data folder.", success: false);
        return file;
    }
}
