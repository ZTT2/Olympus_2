using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>View Report and Export PDF of the selected test session, with the Internal Copy tick (spec Stage D §5.3); Mark all signed as sent.</summary>
public partial class UnitTestingViewModel
{
    /// <summary>True when the signed-in user is a physicist or administrator, who may tick Internal Copy; a client never can.</summary>
    public bool CanChooseInternalCopy => GlobalConfig.currentUser?.CanUsePhysicistApplications == true;

    /// <summary>
    /// Ticked to include the report's internal blocks in View Report and Export PDF. Off by default, so internal content is
    /// never sent out by accident; it has no effect for a client.
    /// </summary>
    [ObservableProperty] private bool _internalCopy;

    /// <summary>The render options for a report: a client copy unless the user may choose and has ticked Internal Copy.</summary>
    internal RenderOptions CurrentRenderOptions() => RenderOptionsFor(GlobalConfig.currentUser, InternalCopy);

    /// <summary>A client always gets a client copy, even when <paramref name="internalCopy"/> is true; a physicist or administrator gets one unless it is ticked.</summary>
    internal static RenderOptions RenderOptionsFor(User? user, bool internalCopy) =>
        new(ClientCopy: !(user?.CanUsePhysicistApplications == true && internalCopy));

    /// <summary>Shows the selected session's report in the document viewer.</summary>
    [RelayCommand]
    private async Task ViewReport()
    {
        if (await CreateReport() is not { } report) return;
        var file = TempReportFile.PathFor(report.FileName);
        if (!await TryAsync("Testing", () => File.WriteAllBytesAsync(file, report.Pdf), failure: "Could not create the report."))
            return;

        var viewer = new DocumentViewerViewModel(_dialog, report.Title, file, ownsTemporaryFile: true);
        _dialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    [RelayCommand]
    private async Task ExportReport(Control? anchor)
    {
        if (SelectedSession?.Id is not { } id || _unit is null || _site is null) return;
        var site = _site;
        var unit = _unit;
        string? saved = null;
        if (await TryAsync("Testing", async () =>
            {
                var session = TestManager.GetSession(id) ?? throw new InvalidOperationException(TestGone);
                saved = await ExportService.SaveAsync(anchor, "Export test report",
                    TestReportService.DefaultFileName(site, unit, session), ExportService.PdfFile,
                    () => CreateReportPdfAsync(site, unit, session), ExportContext.For(site, unit, session.TestType, session.TestDate, "Report"));
            }, failure: "Could not export the report.") && saved is not null)
            _notify("Testing", $"Report saved to {saved}", true);
    }

    /// <summary>The PDF of a test session for View Report and Export PDF: a client copy unless a physicist has ticked Internal Copy.</summary>
    internal Task<byte[]> CreateReportPdfAsync(Sites site, Units unit, TestSession session) =>
        TestReportService.GeneratePdfAsync(site, unit, session, CurrentRenderOptions(), CancellationToken.None);

    private async Task<(string Title, string FileName, byte[] Pdf)?> CreateReport()
    {
        if (SelectedSession?.Id is not { } id || _unit is null || _site is null) return null;
        var site = _site;
        var unit = _unit;
        (string Title, string FileName, byte[] Pdf)? report = null;
        return await TryAsync("Testing", async () =>
        {
            var session = TestManager.GetSession(id) ?? throw new InvalidOperationException(TestGone);
            var pdf = await CreateReportPdfAsync(site, unit, session);
            report = ($"{session.TestType} · {session.TestDateDisplay}", TestReportService.DefaultFileName(site, unit, session), pdf);
        }, failure: "Could not create the report.") ? report : null;
    }

    private const string TestGone = "The test no longer exists.";

    /// <summary>Some signed test of the unit has a report not marked as sent.</summary>
    public bool CanMarkAllSent => CanManage && Sessions.Any(s => s is { IsSigned: true, Delivery: null });

    /// <summary>Records today as the sent date of every signed test of the unit whose report is not marked sent.</summary>
    [RelayCommand]
    private void MarkAllSent()
    {
        if (!CanMarkAllSent) return;
        var ids = Sessions.Where(s => s is { IsSigned: true, Delivery: null } && s.Id is not null).Select(s => s.Id!.Value).ToList();
        IReadOnlyList<BulkOutcome> outcomes = Array.Empty<BulkOutcome>();
        if (Attempt(() => outcomes = BulkSign.MarkSentAll(ids, DateTime.Today), "Could not mark the reports as sent.") is { } failure)
        {
            _notify("Testing", failure, false);
            return;
        }

        var failed = outcomes.Count(o => !o.Succeeded);
        _notify("Testing", failed == 0
            ? $"{outcomes.Count.Plural("report")} marked as sent"
            : $"{(outcomes.Count - failed).Plural("report")} marked as sent; {failed} could not be (the details are in the log)", failed == 0);
        Refresh();
    }
}
