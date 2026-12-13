using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// RPT.19 Interactive report: the selected test's report on screen (collapsible parts, test rows that open, charts that show their
/// points, Failed tests only), made from the same template version and report context as View report's PDF. A client account opens
/// it only for a signed report; staff open it for any completed test.
/// </summary>
public partial class UnitTestingViewModel
{
    /// <summary>The interactive report may open for this test: signed for a client account, complete for staff.</summary>
    internal static bool CanOpenInteractiveReport(TestSession? session, bool isClient) =>
        session is not null && (isClient ? session.IsSigned : session.IsComplete);

    public bool CanViewInteractiveReport => CanOpenInteractiveReport(SelectedSession, ClientAccess.IsClient(GlobalConfig.currentUser));

    /// <summary>Opens the interactive report of the selected test.</summary>
    [RelayCommand]
    private async Task ViewInteractiveReport()
    {
        if (SelectedSession?.Id is not { } id || _unit is null || _site is null) return;
        var site = _site;
        var unit = _unit;
        var isClient = ClientAccess.IsClient(GlobalConfig.currentUser);
        InteractiveReport? report = null;
        if (!await TryAsync("Testing", async () =>
            {
                var session = TestManager.GetSession(id) ?? throw new InvalidOperationException(TestGone);
                // Clients pull every complete test; the report itself is theirs only once it is signed.
                if (!CanOpenInteractiveReport(session, isClient)) throw new InvalidOperationException("The report opens here once it is signed.");
                report = await InteractiveReport.CreateAsync(site, unit, session, CurrentRenderOptions(), CancellationToken.None);
            }, failure: "Could not open the interactive report.") || report is null)
            return;

        var viewer = new InteractiveReportViewModel(_dialog, report,
            openPdf: () => ViewReportCommand.ExecuteAsync(null),
            exportPdf: anchor => ExportReportCommand.ExecuteAsync(anchor));
        _dialog.CreateDialog(viewer).Dismissible().Show();
    }

    /// <summary>A client report row's menu: Interactive report of that row's test.</summary>
    [RelayCommand]
    private void ViewInteractiveReportOf(TestSession? session)
    {
        if (session is null) return;
        SelectedSession = session;
        ViewInteractiveReportCommand.Execute(null);
    }
}
