using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One of the sites' visit and retest requests on the Client Dashboard (#41, D305), with Withdraw for its maker.</summary>
public sealed record ClientRequestRow(ClientRequest Request, string Subject, bool CanWithdraw, bool IsPreview = false, bool IsMine = false)
{
    /// <summary>An answered fetal dose request of this account: its letter can be saved (B3.08). Other accounts of the site never get it.</summary>
    public bool CanDownloadLetter => IsMine && Request.IsFetalDose && Request.Status == FetalDoseWrites.Answered;

    public string Title => Request.Title;
    public string Detail => $"{Subject} · {Request.PreferredText}";
    public bool IsOpen => Request.IsOpen;

    /// <summary>The pill (CDB-07): what happens next, in the client's words.</summary>
    public string StatusText => Request.Status switch
    {
        ClientWrites.Open => "Waiting for your physicist",
        ClientWrites.Acknowledged => "Acknowledged: being planned",
        ClientWrites.Declined => "Declined: see note",
        SiteReportWrites.Accepted => "Accepted: your units are updated",
        FetalDoseWrites.Answered => IsMine ? "Answered: letter ready" : "Answered",
        _ => Request.Status
    };

    /// <summary>An open request is news, not a problem (Info); a scheduled one is good (Ok); a declined one needs reading (Warn).</summary>
    public string StatusTone => Request.Status switch
    {
        ClientWrites.Open or ClientWrites.Acknowledged => "Info",
        ClientWrites.Scheduled or SiteReportWrites.Accepted or FetalDoseWrites.Answered => "Ok",
        ClientWrites.Declined => "Warn",
        _ => "Neutral"
    };

    /// <summary>The decline note, for the pill's tooltip; else the status.</summary>
    public string StatusTip => Request.StatusText;

    /// <summary>Withdraw shows for the maker's open request, and disabled on an open request in a staff preview (CDB-10).</summary>
    public bool ShowsWithdraw => CanWithdraw || (IsPreview && IsOpen);
}

/// <summary>What a row of "Waiting on you" asks the client to do (CDB-02).</summary>
public enum ClientTodoKind { Answer, Acknowledge, DailyQc }

/// <summary>One row of "Waiting on you": a follow-up to answer or a sent report to acknowledge, with its one action.</summary>
public sealed record ClientTodo(ClientTodoKind Kind, string Title, string Detail, object Item)
{
    public string ActionText => Kind switch
    {
        ClientTodoKind.Answer => "Respond",
        ClientTodoKind.DailyQc => "Open Daily QC",
        _ => "Acknowledge"
    };

    public string PillText => Kind switch
    {
        ClientTodoKind.Answer => "Follow-up",
        ClientTodoKind.DailyQc => "Daily QC",
        _ => "Report"
    };

    public string PillTone => Item switch
    {
        ClientFollowUp { IsCritical: true } when Kind == ClientTodoKind.Answer => "Bad",
        ClientQcToday qc => qc.Tone,
        _ => "Info"
    };
}

/// <summary>
/// What a client account writes from the Client Dashboard (D305): Respond to a follow-up (#40), Acknowledge a sent report (#18),
/// Request a visit or a retest and Withdraw its own open request (#41). Only a client account may act; a staff preview shows the
/// same buttons disabled ("Preview only"). The model checks again.
/// </summary>
public sealed partial class ClientDashboardViewModel
{
    public const string PreviewOnly = "Preview only: the client's buttons work only when the client is signed in.";

    private DialogManager? _dialog;
    private ToastManager? _toast;

    /// <summary>The page's dialogs (Request a Visit / Retest).</summary>
    public DialogManager Dialog => _dialog ??= NewDialog();

    public ToastManager Toast => _toast ??= new ToastManager();

    protected override ToastManager? Toasts => Toast;

    private static DialogManager NewDialog()
    {
        var dialog = new DialogManager();
        dialog.Register<ClientRequestDialogView, ClientRequestDialogViewModel>();
        dialog.Register<VisitMoveDialogView, VisitMoveDialogViewModel>();
        return dialog;
    }

    /// <summary>A client account may answer follow-ups, acknowledge reports and send or withdraw its requests; staff only look.</summary>
    public bool CanRespond => ClientAccess.IsClient(GlobalConfig.currentUser);

    public string RespondTip => CanRespond ? "Tell your medical physicist the service is booked or the fault is fixed" : PreviewOnly;
    public string AcknowledgeTip => CanRespond ? "Record today as the date your site received this report" : PreviewOnly;
    public string WithdrawTip => CanRespond ? "Withdraw this request" : PreviewOnly;
    public string RequestVisitTip => !CanRespond ? PreviewOnly
        : VisitSiteId() is null ? "Pick a site first" : "Ask your medical physicist for a visit to this site";
    public string RequestRetestTip => !CanRespond ? PreviewOnly
        : SelectedUnitRow is null ? "Select a unit on the Units tab first" : "Ask your medical physicist to retest the selected unit";

    // ------------------------------------------------------------------ requests

    public IReadOnlyList<ClientRequestRow> Requests { get; private set; } = Array.Empty<ClientRequestRow>();
    public bool HasRequests => Requests.Count > 0;

    private void ShowRequests(ClientDashboardData data)
    {
        var me = GlobalConfig.currentUser?.UserId;
        var units = data.Units.Where(u => u.Unit.id is not null).ToDictionary(u => u.Unit.id!.Value, u => Units.MakeModelLabel(u.Unit));
        var sites = _all.Sites.Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);
        Requests = (data.Requests ?? []).Select(r => new ClientRequestRow(r,
                r.UnitId is { } u && units.TryGetValue(u, out var unit) ? unit : sites.GetValueOrDefault(r.SiteId, string.Empty),
                CanRespond && r.IsOpen && r.CreatedByUserId == me, IsPreview: !CanRespond, IsMine: CanRespond && r.CreatedByUserId == me))
            .ToList();
        foreach (var name in new[]
                 {
                     nameof(Requests), nameof(HasRequests), nameof(CanRespond), nameof(RespondTip), nameof(AcknowledgeTip), nameof(WithdrawTip),
                     nameof(RequestVisitTip), nameof(ConfirmVisitTip), nameof(AskToMoveVisitTip), nameof(UnitChangeTip), nameof(MarkUnitTip), nameof(RateTip), nameof(FetalDoseTip)
                 })
            OnPropertyChanged(name);
    }

    /// <summary>The site a visit request is for: the picked site, or the account's only site.</summary>
    private int? VisitSiteId() => SelectedSite?.Id ?? (_all.Sites.Count == 1 ? _all.Sites[0].SiteID : null);

    private bool CanRequestVisit() => CanRespond && VisitSiteId() is not null;

    private bool CanRequestRetest() => CanRespond && SelectedUnitRow is not null;

    partial void OnSelectedUnitRowChanged(ClientUnitRow? value)
    {
        OnPropertyChanged(nameof(RequestRetestTip));
        OnPropertyChanged(nameof(MarkUnitText));
        OnPropertyChanged(nameof(CanMarkUnit));
    }

    /// <summary>Request a visit (the header's primary, Ctrl+N) to the picked site, or the only one.</summary>
    [RelayCommand(CanExecute = nameof(CanRequestVisit))]
    private void RequestVisit() => OpenRequest(VisitSiteId(), null);

    /// <summary>Request a retest of the unit selected on the Units tab.</summary>
    [RelayCommand(CanExecute = nameof(CanRequestRetest))]
    private void RequestRetest()
    {
        if (SelectedUnitRow is { } row) OpenRequest(row.Unit.SiteID, row.Unit);
    }

    private void OpenRequest(int? siteId, Units? unit)
    {
        if (!CanRespond || siteId is not { } id) return;
        var name = _all.Sites.FirstOrDefault(s => s.SiteID == id)?.Name ?? string.Empty;
        Dialog.CreateDialog(new ClientRequestDialogViewModel(Dialog, id, name, unit))
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Requests", "Request sent. Your medical physicist will schedule it or tell you why not.");
                Refresh();
            })
            .Dismissible()
            .Show();
    }

    // ------------------------------------------------------------------ waiting on you (CDB-02)

    public IReadOnlyList<ClientTodo> Waiting { get; private set; } = Array.Empty<ClientTodo>();
    public bool HasWaiting => Waiting.Count > 0;
    public int WaitingCount => Waiting.Count;

    private void ShowWaiting()
    {
        Waiting = FollowUps.Where(f => f.NeedsAnswer)
            .Select(f => new ClientTodo(ClientTodoKind.Answer, $"Answer the follow-up: {f.TestName}", f.Detail, f))
            .Concat(Reports.Where(r => r.CanAcknowledge)
                .Select(r => new ClientTodo(ClientTodoKind.Acknowledge, $"Acknowledge the report: {r.Title}", $"{r.Detail} · {r.DeliveryText}", r)))
            .Concat(QcTodos())
            .ToList();
        OnPropertyChanged(nameof(Waiting));
        OnPropertyChanged(nameof(HasWaiting));
        OnPropertyChanged(nameof(WaitingCount));
    }

    /// <summary>The one action of a Waiting on you row.</summary>
    [RelayCommand]
    private void DoTodo(ClientTodo? todo)
    {
        switch (todo?.Item)
        {
            case ClientFollowUp followUp: RespondToFollowUp(followUp); break;
            case ClientReport report: AcknowledgeReport(report); break;
            case ClientQcToday: OpenDailyQc?.Invoke(); break;
        }
    }

    // ------------------------------------------------------------------ the writes

    private void ShowReports()
    {
        Reports = _data.Reports;
        OnPropertyChanged(nameof(Reports));
        OnPropertyChanged(nameof(HasReports));
    }

    /// <summary>
    /// Acknowledge a sent report of your site (#18): today's date, once. The write waits 10 s with Undo (CDB-09,
    /// <see cref="ClientHeldWrites"/>); the row shows as acknowledged meanwhile.
    /// </summary>
    [RelayCommand]
    private void AcknowledgeReport(ClientReport? report)
    {
        if (report is not { CanAcknowledge: true } || !CanRespond) return;
        var today = DateTime.Today;
        ClientHeldWrites.Hold(ClientHeldWrites.Acknowledgements, report.SessionId, "The acknowledgement",
            "Acknowledged the report",
            commit: () =>
            {
                Try("Reports", () => ReportDeliveries.AcknowledgeAsClient(report.SessionId, today), failure: "Could not acknowledge the report.");
                Refresh();
            },
            show: ShowSite);
    }

    /// <summary>Withdraw your own open request (#41). The write waits 10 s with Undo (CDB-09), the row shows as withdrawn meanwhile.</summary>
    [RelayCommand]
    private void WithdrawRequest(ClientRequestRow? row)
    {
        if (row is not { CanWithdraw: true }) return;
        var id = row.Request.Id;
        ClientHeldWrites.Hold(ClientHeldWrites.Withdrawals, id, "The withdrawal", "Withdrew the request",
            commit: () =>
            {
                Try("Requests", () => ClientRequests.Withdraw(id), failure: "Could not withdraw the request.");
                Refresh();
            },
            show: ShowSite);
    }
}
