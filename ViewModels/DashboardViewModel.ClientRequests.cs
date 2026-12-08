using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Client requests on the Dashboard (#41, D305): the open visit and retest requests are the worklist's "Client requests" group.
/// Schedule adds the calendar task and marks the request Scheduled; Decline asks for a note the site sees.
/// </summary>
public partial class DashboardViewModel
{
    /// <summary>The worklist rows of the open client requests, oldest first.</summary>
    private IReadOnlyList<WorkItem> _requestItems = Array.Empty<WorkItem>();

    private bool _decisionDialogRegistered;

    private void LoadClientRequests() =>
        _ = Loading.Run("the client requests", () =>
        {
            var units = EquipmentManager.GetUnits().Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
            var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);
            return ClientRequests.Open().Select(r =>
            {
                var site = sites.GetValueOrDefault(r.SiteId, string.Empty);
                var subject = r.UnitId is { } u && units.TryGetValue(u, out var unit) ? $"{Units.MakeModelLabel(unit)} · {site}" : site;
                return WorkItem.For(r, subject);
            }).ToList();
        }, items =>
        {
            _requestItems = items;
            RebuildWorklist();
        });

    /// <summary>Schedule: an all-day calendar task on the first preferred day (today when that has passed), assigned to you.</summary>
    private void ScheduleClientRequest(ClientRequest? request)
    {
        if (request is null || GlobalConfig.currentUser is not { } actor) return;
        if (Try("Client requests", () => ClientRequests.Schedule(request.Id, actor, DateTime.Today),
                $"{request.Title}: added to the calendar", "Could not schedule the request."))
        {
            LoadClientRequests();
            RefreshSchedule();
        }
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
