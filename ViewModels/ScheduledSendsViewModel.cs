using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One line of the Scheduled list (Q34): what goes out, when (local time) and its state, with the time to edit.</summary>
public sealed partial class ScheduledSendRow : ObservableObject
{
    private readonly ScheduledSendsViewModel _owner;

    public ScheduledSendRow(ScheduledSend item, ScheduledSendsViewModel owner)
    {
        Item = item;
        _owner = owner;
        DayText = item.SendAtLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        TimeText = item.SendAtLocal.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    public ScheduledSend Item { get; }
    public int Id => Item.Id;
    public bool IsQueued => Item.IsQueued;

    /// <summary>"Email: Quarterly list" or the start of the message.</summary>
    public string Title => Item.Kind == ScheduledSends.KindEmail ? $"Email: {Item.Subject}" : Item.Body.ReplaceLineEndings(" ") is { Length: > 90 } text ? text[..90] + "…" : Item.Body.ReplaceLineEndings(" ");

    public string StateText => Item.State switch
    {
        ScheduledSends.Queued => "Queued for " + Item.SendAtLocal.ToString("ddd d MMM HH:mm", CultureInfo.CurrentCulture),
        ScheduledSends.Sent => "Sent",
        ScheduledSends.Failed => "Not sent: " + (Item.Problem ?? "failed"),
        _ => "Cancelled"
    };

    [ObservableProperty] private string? _dayText;
    [ObservableProperty] private string? _timeText;

    [RelayCommand]
    private void Move() => _owner.Move(this);

    [RelayCommand]
    private void SendNow() => _owner.SendNow(this);

    [RelayCommand]
    private void CancelSend() => _owner.CancelSend(this);

    public string DayValue => DayText ?? "";
    public string TimeValue => TimeText ?? "";
}

/// <summary>The "Scheduled" list of the message box (Q34): the account's queued sends, each with Move, Send Now and Cancel, and the last few done.</summary>
public sealed partial class ScheduledSendsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Func<DateTime> _now;

    public ScheduledSendsViewModel(DialogManager dialog, Func<DateTime>? now = null)
    {
        _dialog = dialog;
        _now = now ?? (() => DateTime.Now);
        Reload();
    }

    public string Title => "Scheduled";
    public string Lead => "Messages and emails that go out later. Times are in your local time.";

    public ObservableCollection<ScheduledSendRow> Rows { get; } = [];

    [ObservableProperty] private string? _message;
    [ObservableProperty] private bool _isEmpty;

    public void Reload()
    {
        Rows.Clear();
        if (GlobalConfig.currentUser?.UserId is not { } userId) return;
        foreach (var item in ScheduledSends.Queue(userId).Concat(ScheduledSends.Recent(userId))) Rows.Add(new ScheduledSendRow(item, this));
        IsEmpty = Rows.Count == 0;
    }

    internal void Move(ScheduledSendRow row)
    {
        Message = null;
        if (GlobalConfig.currentUser?.UserId is not { } userId) return;
        if (ScheduledSends.Parse(row.DayValue, row.TimeValue, _now()) is not { } at)
        {
            Message = "Type a day and a time such as 08:30.";
            return;
        }

        Message = ScheduledSends.Reschedule(userId, row.Id, at, _now()) ?? "Moved.";
        Reload();
    }

    internal void SendNow(ScheduledSendRow row)
    {
        if (GlobalConfig.currentUser?.UserId is not { } userId) return;
        ScheduledSends.SendNow(userId, row.Id, _now());
        Message = ScheduledSends.HasService() ? "Due now: the sync service sends it at its next check (within a minute or two)." : "Due now: this computer sends it at its next check.";
        if (!ScheduledSends.HasService()) ScheduledSends.RunDue(userId, _now());
        Reload();
    }

    internal void CancelSend(ScheduledSendRow row)
    {
        if (GlobalConfig.currentUser?.UserId is not { } userId) return;
        ScheduledSends.Cancel(userId, row.Id);
        Message = "Cancelled. It will not go out.";
        Reload();
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);

    public static void Open(DialogManager dialog)
    {
        UnitTabDialogs.Ensure<Views.ScheduledSendsView, ScheduledSendsViewModel>(dialog);
        dialog.CreateDialog(new ScheduledSendsViewModel(dialog)).Dismissible().Show();
    }
}
