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
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, report.Pdf);
        }
        catch (Exception e)
        {
            _notify("Testing", $"Could not create the report: {e.Message}", false);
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
        try
        {
            var options = CurrentRenderOptions();
            var site = _site;
            var unit = _unit;
            var saved = await ExportService.SaveAsync(anchor, "Export test report",
                TestReportService.DefaultFileName(site, unit, session), ExportService.PdfFile,
                () => TestReportService.GeneratePdfAsync(site, unit, session, options, CancellationToken.None));
            if (saved is not null) _notify("Testing", $"Report saved to {saved}", true);
        }
        catch (Exception e)
        {
            _notify("Testing", $"Could not export the report: {e.Message}", false);
        }
    }

    private async Task<(string Title, string FileName, byte[] Pdf)?> CreateReport()
    {
        if (SelectedSession?.Id is not { } id || _unit is null || _site is null) return null;
        try
        {
            var session = TestManager.GetSession(id) ?? throw new InvalidOperationException("The test no longer exists.");
            var pdf = await TestReportService.GeneratePdfAsync(_site, _unit, session, CurrentRenderOptions(), CancellationToken.None);
            return ($"{session.TestType} · {session.TestDateDisplay}", TestReportService.DefaultFileName(_site, _unit, session), pdf);
        }
        catch (Exception e)
        {
            _notify("Testing", $"Could not create the report: {e.Message}", false);
            return null;
        }
    }
}
