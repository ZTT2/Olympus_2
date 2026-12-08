using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One of the sites' visit and retest requests on the Client Dashboard (#41, D305), with Withdraw for its maker.</summary>
public sealed record ClientRequestRow(ClientRequest Request, string Subject, bool CanWithdraw)
{
    public string Title => Request.Title;
    public string Detail => $"{Subject} · {Request.PreferredText}";
    public string StatusText => Request.StatusText;
    public bool IsOpen => Request.IsOpen;
}

/// <summary>
/// What a client account writes from the Client Dashboard (D305): Respond to a follow-up (#40), Acknowledge a sent report (#18),
/// and its sites' requests with Withdraw (#41). Only a client account sees these actions; the model checks again.
/// </summary>
public sealed partial class ClientDashboardViewModel
{
    private DialogManager? _dialog;
    private ToastManager? _toast;

    /// <summary>The page's dialogs (Respond to Follow-up).</summary>
    public DialogManager Dialog => _dialog ??= NewDialog();

    public ToastManager Toast => _toast ??= new ToastManager();

    protected override ToastManager? Toasts => Toast;

    private static DialogManager NewDialog()
    {
        var dialog = new DialogManager();
        dialog.Register<FollowUpResponseView, FollowUpResponseViewModel>();
        return dialog;
    }

    /// <summary>A client account may answer follow-ups, acknowledge reports and withdraw its requests; staff only look.</summary>
    public bool CanRespond => ClientAccess.IsClient(GlobalConfig.currentUser);

    public IReadOnlyList<ClientRequestRow> Requests { get; private set; } = Array.Empty<ClientRequestRow>();
    public bool HasRequests => Requests.Count > 0;

    private void ShowRequests(ClientDashboardData data)
    {
        var me = GlobalConfig.currentUser?.UserId;
        var units = data.Units.Where(u => u.Unit.id is not null).ToDictionary(u => u.Unit.id!.Value, u => Units.MakeModelLabel(u.Unit));
        var sites = data.Sites.Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);
        Requests = (data.Requests ?? []).Select(r => new ClientRequestRow(r,
                r.UnitId is { } u && units.TryGetValue(u, out var unit) ? unit : sites.GetValueOrDefault(r.SiteId, string.Empty),
                CanRespond && r.IsOpen && r.CreatedByUserId == me))
            .ToList();
        OnPropertyChanged(nameof(Requests));
        OnPropertyChanged(nameof(HasRequests));
        OnPropertyChanged(nameof(CanRespond));
    }

    /// <summary>Respond to a follow-up: Service booked or Fixed, with the date and a note (#40).</summary>
    [RelayCommand]
    private void RespondToFollowUp(ClientFollowUp? followUp)
    {
        if (followUp is null || !CanRespond) return;
        Dialog.CreateDialog(new FollowUpResponseViewModel(Dialog, followUp))
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Follow-ups", "Your response was sent to your medical physicist.");
                Refresh();
            })
            .Dismissible()
            .Show();
    }

    /// <summary>Acknowledge a sent report of your site (#18): today's date, once.</summary>
    [RelayCommand]
    private void AcknowledgeReport(ClientReport? report)
    {
        if (report is not { CanAcknowledge: true } || !CanRespond) return;
        if (Try("Reports", () => ReportDeliveries.AcknowledgeAsClient(report.SessionId, DateTime.Today), "Report acknowledged",
                "Could not acknowledge the report."))
            Refresh();
    }

    /// <summary>Withdraw your own open request (#41).</summary>
    [RelayCommand]
    private void WithdrawRequest(ClientRequestRow? row)
    {
        if (row is not { CanWithdraw: true }) return;
        if (Try("Requests", () => ClientRequests.Withdraw(row.Request.Id), "Request withdrawn", "Could not withdraw the request."))
            Refresh();
    }
}
