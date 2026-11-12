using System;
using System.IO;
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

/// <summary>View Report and Export PDF of the selected test session, with the Internal Copy tick (spec Stage D §5.3).</summary>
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
        var file = Path.Combine(Path.GetTempPath(), "Olympus", "Reports", report.FileName);
        if (await AttemptAsync(async () =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllBytesAsync(file, report.Pdf);
            }, "Could not create the report.") is { } problem)
        {
            _notify("Testing", problem, false);
            return;
        }

        var viewer = new DocumentViewerViewModel(_dialog, report.Title, file);
        _dialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    [RelayCommand]
    private async Task ExportReport(Control? anchor)
    {
        if (SelectedSession?.Id is not { } id || _unit is null || _site is null) return;
        var session = TestManager.GetSession(id);
        if (session is null) return;
        var site = _site;
        var unit = _unit;
        string? saved = null;
        if (await AttemptAsync(async () => saved = await ExportService.SaveAsync(anchor, "Export test report",
                TestReportService.DefaultFileName(site, unit, session), ExportService.PdfFile,
                () => CreateReportPdfAsync(site, unit, session)), "Could not export the report.") is { } problem)
            _notify("Testing", problem, false);
        else if (saved is not null)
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
        if (await AttemptAsync(async () =>
            {
                var session = TestManager.GetSession(id) ?? throw new InvalidOperationException("The test no longer exists.");
                var pdf = await CreateReportPdfAsync(site, unit, session);
                report = ($"{session.TestType} · {session.TestDateDisplay}", TestReportService.DefaultFileName(site, unit, session), pdf);
            }, "Could not create the report.") is { } problem)
        {
            _notify("Testing", problem, false);
            return null;
        }

        return report;
    }
}
