using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Messages;

namespace Olympus_2.ViewModels;

/// <summary>What quick capture saves (SHL.01).</summary>
public enum QuickCaptureKind
{
    /// <summary>A task on the account's own board, not scheduled, linked to the site or unit.</summary>
    Task,

    /// <summary>A pinned note on the unit (<see cref="UnitNotes"/>): a unit must be on screen.</summary>
    Note,

    /// <summary>A message to the site on screen (Messages, a new conversation; the unit's record card when a unit is on screen).</summary>
    Message
}

/// <summary>
/// Quick capture (SHL.01, Ctrl+Shift+Space on every page): a small box in the header that saves one line as a task, a pinned unit
/// note or a message to the site on screen, without leaving the page. Capture first, tidy later on Boards, the unit's record or
/// Messages. Staff only (a client account can't capture); the same rules as Boards, pinned notes and Messages apply. A follow-up is
/// not captured here: follow-ups come from a failed test or QC record.
/// </summary>
public sealed partial class QuickCaptureViewModel : ObservableObject
{
    private readonly Func<(int SiteId, int? UnitId)?> _shown;
    private readonly Func<User?> _user;

    /// <param name="shown">The site and unit on screen (the Site Workspace's record), or null.</param>
    /// <param name="user">The signed-in account.</param>
    public QuickCaptureViewModel(Func<(int SiteId, int? UnitId)?> shown, Func<User?> user)
    {
        _shown = shown;
        _user = user;
    }

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _text = string.Empty;
    [ObservableProperty] private QuickCaptureKind _kind = QuickCaptureKind.Task;
    [ObservableProperty] private string _linkedText = string.Empty;
    [ObservableProperty] private string? _error;

    private (int SiteId, int? UnitId)? _record;

    /// <summary>True when a unit is on screen, so a pinned note can be saved.</summary>
    public bool CanNote => _record is { UnitId: not null };

    /// <summary>True when a site is on screen, so a message can be sent to it.</summary>
    public bool CanMessage => _record is not null;

    public bool IsTask
    {
        get => Kind == QuickCaptureKind.Task;
        set { if (value) Kind = QuickCaptureKind.Task; }
    }

    public bool IsNote
    {
        get => Kind == QuickCaptureKind.Note;
        set { if (value) Kind = QuickCaptureKind.Note; }
    }

    public bool IsMessage
    {
        get => Kind == QuickCaptureKind.Message;
        set { if (value) Kind = QuickCaptureKind.Message; }
    }

    partial void OnKindChanged(QuickCaptureKind value)
    {
        OnPropertyChanged(nameof(IsTask));
        OnPropertyChanged(nameof(IsNote));
        OnPropertyChanged(nameof(IsMessage));
    }

    /// <summary>True for a staff account (a client account can't capture).</summary>
    public bool CanCapture => _user() is { } user && ClientAccess.CanEdit(user);

    /// <summary>Opens the box, linked to the site or unit on screen now.</summary>
    [RelayCommand]
    private void Open()
    {
        if (!CanCapture) return;
        _record = _shown();
        LinkedText = Describe(_record);
        if ((Kind == QuickCaptureKind.Note && !CanNote) || (Kind == QuickCaptureKind.Message && !CanMessage)) Kind = QuickCaptureKind.Task;
        OnPropertyChanged(nameof(CanNote));
        OnPropertyChanged(nameof(CanMessage));
        Error = null;
        IsOpen = true;
    }

    /// <summary>The key or the taskbar asked for the box (Q85): it starts as a task, so nothing goes to a site by an old choice. A box that is open stays as it is.</summary>
    internal void OpenForKey()
    {
        if (IsOpen) return;
        Kind = QuickCaptureKind.Task;
        Open();
    }

    /// <summary>Before a sign-out: the next account finds an empty, closed box.</summary>
    internal void Clear()
    {
        IsOpen = false;
        Text = string.Empty;
        Kind = QuickCaptureKind.Task;
        _record = null;
        LinkedText = string.Empty;
        Error = null;
        OnPropertyChanged(nameof(CanNote));
        OnPropertyChanged(nameof(CanMessage));
    }

    [RelayCommand]
    private void Close()
    {
        IsOpen = false;
        Error = null;
    }

    /// <summary>Saves the line; the box closes and empties when it is saved.</summary>
    [RelayCommand]
    private void Save()
    {
        if (Problem() is { } problem)
        {
            Error = problem;
            return;
        }
        try
        {
            SaveNow(_user()!);
            Services.UserNotices.Info("Quick capture", Kind switch
            {
                QuickCaptureKind.Task => "Task added to your board, without a date.",
                QuickCaptureKind.Note => "Note pinned on the unit.",
                _ => "Message sent to the site. Open Messages to follow it."
            });
            Text = string.Empty;
            IsOpen = false;
            Error = null;
        }
        catch (UnauthorizedAccessException e) { Failed(e, e.Message); }
        catch (InvalidOperationException e) { Failed(e, e.Message); }
        catch (ArgumentException e) { Failed(e, e.Message); }
        catch (Microsoft.Data.Sqlite.SqliteException e) { Failed(e, "The database could not save it. Try again."); }
    }

    private void Failed(Exception e, string message)
    {
        Services.LogService.Error("Quick capture could not be saved", e);
        Error = message;
    }

    /// <summary>Why the line can't be saved yet, or null.</summary>
    public string? Problem()
    {
        if (_user() is null) return "Sign in first.";
        if (string.IsNullOrWhiteSpace(Text)) return "Write something first.";
        if (Kind == QuickCaptureKind.Note)
        {
            if (!CanNote) return "Open a unit to pin a note on it.";
            return UnitNotes.Problem(Text);
        }
        if (Kind == QuickCaptureKind.Message)
        {
            if (!CanMessage) return "Open a site or unit to send a message to its site.";
            return Text.Trim().Length > ClientWrites.MaxBodyLength ? $"A message is {ClientWrites.MaxBodyLength} characters at most." : null;
        }
        return Text.Trim().Length > MaxTaskName ? $"A task name is {MaxTaskName} characters at most." : null;
    }

    /// <summary>The longest task name quick capture saves (the rest belongs in the task's description, on Boards).</summary>
    public const int MaxTaskName = 200;

    private void SaveNow(User user)
    {
        var text = Text.Trim();
        if (Kind == QuickCaptureKind.Note)
        {
            UnitNotes.Pin(_record!.Value.UnitId!.Value, text, user);
            return;
        }
        if (Kind == QuickCaptureKind.Message)
        {
            var (siteId, unitId) = _record!.Value;
            Conversations.StartAndSend(siteId, MessageSubject(text), ClientWrites.MessageConversation, null, null, text,
                unitId is { } u ? new MessageCard(MessageCardKind.Unit, u) : null, null, DateTime.Now);
            return;
        }
        var task = new CalendarTask
        {
            Name = text,
            AssignedUserId = user.UserId ?? 0,
            IsScheduled = false,
            SiteId = _record?.SiteId,
            UnitId = _record?.UnitId
        };
        CalendarTaskRepository.SaveTask(task, [], [], user);
    }

    /// <summary>A captured message's subject: its first line, cut to 60 characters.</summary>
    public static string MessageSubject(string text)
    {
        var line = text.Trim().Split('\n')[0].Trim();
        return line.Length <= 60 ? line : line[..57].TrimEnd() + "…";
    }

    private static string Describe((int SiteId, int? UnitId)? record)
    {
        if (record is not { } r) return "Not linked to a site: open a site or unit first to link it.";
        var site = EquipmentManager.GetSite(r.SiteId)?.Name ?? "Site";
        if (r.UnitId is not { } unitId || EquipmentManager.GetUnit(unitId) is not { } unit) return "Linked to " + site;
        return $"Linked to {site} · {Units.MakeModelLabel(unit)}";
    }
}
