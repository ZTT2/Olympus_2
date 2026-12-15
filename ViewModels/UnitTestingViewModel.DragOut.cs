using System;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Q18: the selected row of the Test history grid dragged out as the report PDF, made the way Export PDF makes it.</summary>
public partial class UnitTestingViewModel : IDragFileSource
{
    private readonly DragPrepared _prepared = new();

    public void Prepare(object? item) => _ = SelectedReportFile();

    public Task<DragFile?> GetDragFileAsync(object? item) => SelectedReportFile();

    private Task<DragFile?> SelectedReportFile()
    {
        if (SelectedSession?.Id is not { } id || _unit is null || _site is null) return Task.FromResult<DragFile?>(null);
        var site = _site;
        var unit = _unit;
        var key = $"{id}|{InternalCopy}";
        return _prepared.Get(key, async () =>
        {
            DragFile? file = null;
            await TryAsync("Testing", async () =>
            {
                var session = TestManager.GetSession(id) ?? throw new InvalidOperationException(TestGone);
                file = new DragFile(TestReportService.DefaultFileName(site, unit, session), await CreateReportPdfAsync(site, unit, session));
            }, failure: "Could not create the report to drag.");
            return file;
        });
    }
}
