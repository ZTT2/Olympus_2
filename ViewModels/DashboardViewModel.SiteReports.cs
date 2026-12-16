using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dashboard;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Units that their sites marked down or back (Q76), on the Client requests card and in Do next, each with Answer….</summary>
public partial class DashboardViewModel
{
    private IReadOnlyList<DownMarkRow> _downMarks = Array.Empty<DownMarkRow>();

    /// <summary>The marks that wait for an answer, of the chosen site group; read with the client requests.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasClientRequests))]
    private IReadOnlyList<DownMarkRow> _downMarkRows = Array.Empty<DownMarkRow>();

    private SiteReportHost ReportHost => new(Dialog, Try, NotifyUser, () => Refresh());

    /// <summary>Accept and Answer… are for the accounts that edit records.</summary>
    public bool CanAnswerSites => SiteReportAnswers.CanAnswer;

    [RelayCommand]
    private void AnswerDownMark(DownMarkRow? row)
    {
        if (row is not null) SiteReportAnswers.Answer(ReportHost, row.Unit, row.Status);
    }

    /// <summary>A row's body: the unit in the Site Workspace.</summary>
    [RelayCommand]
    private void OpenDownMark(DownMarkRow? row)
    {
        if (row?.Unit is { id: { } unit, SiteID: { } site } && SiteWorkspaceNavigator.IsAvailable)
            SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Unit(site, unit) with { ReturnLabel = "Dashboard" });
    }

    private IEnumerable<NextAction> DownMarkActions(DateTime now) => DownMarkRows.Select(r =>
        Models.Dashboard.NextActions.UnitDown(r.Status.Mark.Id, r.Title, r.SiteName, Math.Max(0, (now.Date - r.Status.Mark.MarkedDate.Date).Days), r.Unit.SiteID, r.Unit.id));

    /// <summary>Visit Ratings (Q48), in the header's menu: every physicist's sum for an administrator, their own for a physicist.</summary>
    [RelayCommand]
    private void ShowVisitRatings() => VisitRatingsViewModel.Open(Dialog, groupSites: GroupChoice.Sites, group: GroupChoice.Chosen);

    public bool CanShowVisitRatings => CurrentUser.CanUsePhysicistApplications;
}
