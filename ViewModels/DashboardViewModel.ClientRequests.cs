using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Client requests on the Dashboard (#41, D305): the open visit and retest requests are the worklist's "Client requests" group.
/// Schedule adds the calendar task and marks the request Scheduled; Decline asks for a note the site sees.
/// </summary>
public partial class DashboardViewModel
{
    /// <summary>The worklist rows of the open client requests of every site, oldest first.</summary>
    private IReadOnlyList<WorkItem> _requestItems = Array.Empty<WorkItem>();

    private bool _decisionDialogRegistered;

    /// <summary>The open client requests; <paramref name="data"/> is the refresh's one read of sites and units (DSH-21), else read here.</summary>
    private void LoadClientRequests(SitesAndUnits? data = null) =>
        _ = Loading.RunHeavy("the client requests", () =>
        {
            data ??= SitesAndUnits.Read();
            var units = data.Units.Where(u => u.id is not null).GroupBy(u => u.id!.Value).ToDictionary(g => g.Key, g => g.First());
            var sites = data.Sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First().Name ?? string.Empty);
            var open = ClientRequests.Open();
            var fetal = FetalDoseRequests.ForRequests(open.Where(r => r.IsFetalDose).Select(r => r.Id));
            return (Requests: open.Select(r =>
            {
                var site = sites.GetValueOrDefault(r.SiteId, string.Empty);
                var gone = r.IsUnitChange && r.NewUnit is not null ? "replaces " : "";
                var subject = r.UnitId is { } u && units.TryGetValue(u, out var unit) ? $"{gone}{Units.MakeModelLabel(unit)} · {site}" : site;
                var details = fetal.GetValueOrDefault(r.Id);
                return WorkItem.For(r, subject, DateTime.Today, details, FetalDoseAnswers.LetterReady(details));
            }).ToList(), Down: DownMarkRow.Read(units, sites));
        }, read =>
        {
            _requestItems = read.Requests;
            _downMarks = read.Down;
            ShowClientRequests();
        });

    /// <summary>The open client requests card (oldest first); a row opens its site's Visits in the Site Workspace.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasClientRequests))]
    private IReadOnlyList<WorkItem> _clientRequestRows = [];

    /// <summary>The card shows: a request, a unit change or a unit that its site marked waits for an answer.</summary>
    public bool HasClientRequests => ClientRequestRows.Count > 0 || DownMarkRows.Count > 0;

    /// <summary>The card's rows, those of the chosen site group only (Q31).</summary>
    private void ShowClientRequests()
    {
        DownMarkRows = _downMarks.Where(m => GroupChoice.Keep(m.Unit.SiteID)).ToList();
        ClientRequestRows = _requestItems.Where(i => GroupChoice.Keep(i.Request?.SiteId)).ToList();
        ShowSiteRows();
        ShowNextActions();
    }

    /// <summary>A client request row (DSH-07): its site in the Site Workspace on the Visits tab.</summary>
    [RelayCommand]
    private void OpenClientRequest(WorkItem? item)
    {
        if (item?.Request is not { } request || !SiteWorkspaceNavigator.IsAvailable) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(request.SiteId, request.IsUnitChange ? WorkspaceTabKind.Units : WorkspaceTabKind.Visits) with { ReturnLabel = "Dashboard" });
    }

    /// <summary>Schedule: an all-day calendar task on the first preferred day (today when that has passed), assigned to you.</summary>
    [RelayCommand]
    private void ScheduleClientRequest(WorkItem? item)
    {
        if (item?.Request is not { } request || GlobalConfig.currentUser is not { } actor) return;
        if (request.IsUnitChange)
        {
            SiteReportAnswers.Accept(ReportHost, request);
            return;
        }
        if (request.IsFetalDose)
        {
            if (item.FetalLetterReady) FetalDoseAnswers.SendLetter(ReportHost, request);
            else FetalDoseAnswers.OpenAsDoseReport(ReportHost, request);
            return;
        }

        Planning.BookingGuard.Run(Dialog, ClientRequests.BookingOf(request, actor, DateTime.Today), () =>
        {
            if (!Try("Client requests", () => ClientRequests.Schedule(request.Id, actor, DateTime.Today),
                    $"{request.Title}: added to the calendar", "Could not schedule the request.")) return false;
            LoadClientRequests();
            LoadCalendar();
            return true;
        });
    }

    /// <summary>Decline: asks for the note the site sees, then marks the request Declined.</summary>
    [RelayCommand]
    private void DeclineClientRequest(WorkItem? item)
    {
        if (item?.Request is not { } request || GlobalConfig.currentUser is not { } actor) return;
        if (!_decisionDialogRegistered)
        {
            Dialog.Register<DecisionNoteView, DecisionNoteViewModel>();
            _decisionDialogRegistered = true;
        }
        Dialog.CreateDialog(new DecisionNoteViewModel(Dialog, "Decline Request", "The site sees this note with the request.",
                $"{item.Title} · {item.Detail}", "Decline", "Could not decline the request.",
                note => ClientRequests.Decline(request.Id, note, actor, DateTime.Today)))
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Client requests", "Request declined");
                LoadClientRequests();
            })
            .Dismissible()
            .Show();
    }
}
