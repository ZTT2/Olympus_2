using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Records;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;

namespace Olympus_2.ViewModels.Messages;

/// <summary>
/// Staff notes in a conversation (MSG.02), a task or visit made from a conversation (MSG.03), the site's answers to a visit
/// arrival notice (MSG.05) and its receipt of a sent report (MSG.16).
/// </summary>
public sealed partial class MessagesViewModel
{
    // ------------------------------------------------------------------ the entries (messages and staff notes)

    /// <summary>The record the row's staff notes are comments on (shared block 2): its conversation, request or follow-up.</summary>
    public static (string Entity, int Id)? NoteRecord(ConversationEntry entry) => entry.Kind switch
    {
        ConversationEntryKind.Request when entry.Request is { } r => ("ClientRequest", r.Id),
        ConversationEntryKind.FollowUp when entry.Issue is { } i => ("TestIssue", i.Id),
        _ when entry.Conversation is { } c => ("Conversation", c.Id),
        _ => null
    };

    private IReadOnlyList<MessageBubble> BuildBubbles(ConversationRow row, MessageSources s, int? me, DateTime now)
    {
        var receipts = Conversations.ReportReceipts(row.Entry.Messages.Where(m => m.ReportDeliveryId is not null).Select(m => m.ReportDeliveryId!.Value));
        var messages = row.Entry.Messages;
        var bubbles = new List<MessageBubble>();
        foreach (var m in messages)
        {
            var later = messages.Where(x => !x.FromPractice && (x.SentDate > m.SentDate || (x.SentDate == m.SentDate && x.Id > m.Id))).ToList();
            string? receipt = null;
            var canConfirmReceipt = false;
            if (m.FromPractice && m.ReportDeliveryId is { } delivery && receipts.TryGetValue(delivery, out var r))
            {
                var by = later.FirstOrDefault(x => x.ReportDeliveryId == delivery);
                if (r.Item2 is { } acknowledged)
                    receipt = $"Receipt confirmed {acknowledged.ToIsoDay()}" + (by?.SentByName is { } name ? $" by {name}" : "");
                else canConfirmReceipt = s.IsClient && row.Entry.CanWrite;
            }
            bubbles.Add(new MessageBubble(m, m.SentByUserId == me, m.SentByName ?? (m.FromPractice ? "Practice" : row.SiteName), now,
                m.Card is { } card ? Conversations.CardText(card, CardChoices) : null,
                s.Data.Attachments.Where(a => a.MessageId == m.Id).ToList(),
                s.Data.Reads.Where(x => x.MessageId == m.Id).ToList())
            {
                CanAnswerArrival = s.IsClient && m.IsArrivalNotice && later.Count == 0 && row.Entry.CanWrite,
                CanConfirmReceipt = canConfirmReceipt,
                ReceiptText = receipt,
            });
        }
        _noteCount = 0;
        if (!s.IsClient && NoteRecord(row.Entry) is { } record)
        {
            var notes = ReadNotes(record, me);
            _noteCount = notes.Count;
            bubbles.AddRange(notes.Select(n => new MessageBubble(n, n.AuthorId == me, now)));
        }
        return bubbles.OrderBy(b => b.At).ToList();
    }

    private static IReadOnlyList<RecordComment> ReadNotes((string Entity, int Id) record, int? me)
    {
        try
        {
            return RecordComments.Get(record.Entity, record.Id, me);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return [];
        }
    }

    private int _noteCount;

    /// <summary>How many staff notes the open row has.</summary>
    public int NoteCount => _noteCount;

    // ------------------------------------------------------------------ staff notes (MSG.02)

    /// <summary>The message box writes a staff note (only staff see it) instead of a message to the site.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WritesToSite), nameof(SendText))]
    private bool _writesStaffNote;

    public bool WritesToSite => !WritesStaffNote;

    public string SendText => WritesStaffNote ? "Add Note" : "Send";

    public bool CanWriteStaffNote => IsStaff && Selected is not null;

    [RelayCommand]
    private void WriteToSite() => WritesStaffNote = false;

    [RelayCommand]
    private void WriteStaffNote() => WritesStaffNote = true;

    private void SendStaffNote(ConversationRow row)
    {
        if (GlobalConfig.currentUser is not { } me) return;
        var text = DraftText;
        var entry = row.Entry;
        var done = Try("Staff note", () =>
        {
            var record = NoteRecord(entry) ?? throw new InvalidOperationException("That conversation no longer exists.");
            RecordComments.Add(record.Entity, record.Id, CommentKind.Comment, text, me);
        }, "Only staff see the note.");
        if (!done) return;
        DraftText = string.Empty;
        Reload();
    }

    // ------------------------------------------------------------------ a task or visit from the conversation (MSG.03)

    public bool CanCreateTask => IsStaff && Selected is not null && Selected.Entry.CanWrite;

    /// <summary>The task the conversation was turned into, or the one its request was scheduled as.</summary>
    private int? LinkedTaskId => Selected?.Entry.Conversations.Select(c => c.TaskId).FirstOrDefault(t => t is not null) ?? Selected?.Entry.Request?.TaskId;

    public bool HasLinkedTask => IsStaff && LinkedTaskId is not null;

    public string LinkedTaskText => !HasLinkedTask ? "" : _linkedTask is { } task ? $"{(task.Kind == TaskKind.Visit ? "Visit" : "Task")}: {task.Name}" : "On Boards";

    [RelayCommand]
    private void CreateTask() => MakeTask(TaskKind.Task);

    [RelayCommand]
    private void CreateVisit() => MakeTask(TaskKind.Visit);

    private void MakeTask(TaskKind kind)
    {
        if (Selected is not { } row || GlobalConfig.currentUser is not { } me) return;
        var taskId = 0;
        if (!Try(kind == TaskKind.Visit ? "Create visit" : "Create task",
                () => taskId = ConversationLinks.CreateTask(row.Entry, kind, row.SiteName, me, _now()),
                (kind == TaskKind.Visit ? "A visit" : "A task") + " was added to To do on Boards, linked to this conversation."))
            return;
        Reload();
    }

    /// <summary>Opens the linked task in the Boards side sheet.</summary>
    [RelayCommand]
    private void OpenLinkedTask()
    {
        if (LinkedTaskId is { } id && BoardsNavigator.IsAvailable) BoardsNavigator.OpenTask(id);
    }

    // ------------------------------------------------------------------ the arrival notice of a linked visit (MSG.05)

    private CalendarTask? _linkedTask;
    private ArrivalNoticeState? _arrival;
    private VisitAnswer? _visitAnswer;

    /// <summary>Reads the linked task, its arrival notice and the site's visit answer for the open row (staff).</summary>
    private void LoadLinkedTask()
    {
        _linkedTask = null;
        _arrival = null;
        _visitAnswer = null;
        if (IsStaff && LinkedTaskId is { } id)
            Attempt(() =>
            {
                _linkedTask = CalendarTaskRepository.GetTask(id);
                _arrival = ConversationLinks.ArrivalState(id);
                _visitAnswer = VisitAnswers.Latest([id]).GetValueOrDefault(id);
            });
        OnPropertyChanged(nameof(CanSendArrivalNotice));
        OnPropertyChanged(nameof(ArrivalText));
        OnPropertyChanged(nameof(HasArrivalText));
        OnPropertyChanged(nameof(VisitAnswerText));
        OnPropertyChanged(nameof(VisitAnswerTone));
        OnPropertyChanged(nameof(VisitAnswerPill));
        OnPropertyChanged(nameof(HasVisitAnswer));
        OnPropertyChanged(nameof(LinkedTaskText));
    }

    /// <summary>The site's Confirm or Ask to Move on the linked visit from its Client Dashboard (BRD.17), or null.</summary>
    public string? VisitAnswerText => _visitAnswer?.Text;

    public string VisitAnswerTone => _visitAnswer?.Tone ?? "Neutral";

    /// <summary>"Site confirmed" or "Site asks to move", the pill before the answer's text.</summary>
    public string? VisitAnswerPill => _visitAnswer?.ShortText;

    public bool HasVisitAnswer => _visitAnswer is not null && _linkedTask is { IsCompleted: false };

    /// <summary>The linked task is a planned visit that is not done: the practice may tell the site when it arrives.</summary>
    public bool CanSendArrivalNotice => IsStaff && _linkedTask is { Kind: TaskKind.Visit, IsScheduled: true, IsCompleted: false } && Selected?.Entry.CanWrite == true;

    /// <summary>"Arrival notice sent … · the site answered …" (MSG.05), or null.</summary>
    public string? ArrivalText => _arrival?.Text;

    public bool HasArrivalText => ArrivalText is not null;

    [RelayCommand]
    private void SendArrivalNotice()
    {
        if (!CanSendArrivalNotice || Selected is not { } row || _linkedTask is not { } task) return;
        var units = UnitNames(row.Entry.SiteId);
        var names = (task.VisitUnitIds ?? (task.UnitId is { } u ? [u] : [])).Select(id => units.TryGetValue(id, out var n) ? n : null).OfType<string>();
        var text = ConversationLinks.ArrivalText(row.SiteName, task.StartAt, names, hasTime: task.StartAt.TimeOfDay != TimeSpan.Zero);
        var subject = $"Visit on {task.StartAt.ToIsoDay()}";
        if (Try("Send arrival notice", () => ConversationLinks.SendArrivalNotice(task.Id, row.Entry.SiteId, subject, text, _now()),
                "The site can confirm the visit or ask to move it."))
            Reload();
    }

    // ------------------------------------------------------------------ the site's answers (MSG.05, MSG.16)

    /// <summary>The site confirms the visit of an arrival notice (an ordinary message).</summary>
    [RelayCommand]
    private void ConfirmArrival(MessageBubble? bubble)
    {
        if (bubble is not { CanAnswerArrival: true } || Selected?.Entry.Conversation is not { } conversation) return;
        if (Try("Confirm", () => Conversations.Send(conversation.Id, ConversationLinks.ConfirmText, null, null, _now()), "Your physicist sees that you confirmed."))
            Reload();
    }

    /// <summary>The site asks to move the visit: the message box gets the start of the question to finish and send.</summary>
    [RelayCommand]
    private void AskToMoveArrival(MessageBubble? bubble)
    {
        if (bubble is not { CanAnswerArrival: true }) return;
        WritesStaffNote = false;
        DraftText = ConversationLinks.AskToMoveText;
    }

    /// <summary>
    /// The site confirms it received the sent report a message carries (MSG.16): the report is acknowledged (as on the Client
    /// Dashboard) and a message with the report's card tells the physicist.
    /// </summary>
    [RelayCommand]
    private void ConfirmReceipt(MessageBubble? bubble)
    {
        if (bubble is not { CanConfirmReceipt: true, Message.ReportDeliveryId: { } delivery } || Selected?.Entry.Conversation is not { } conversation) return;
        var receipts = Conversations.ReportReceipts([delivery]);
        if (!receipts.TryGetValue(delivery, out var report)) return;
        if (Try("Confirm receipt", () =>
            {
                ReportDeliveries.AcknowledgeAsClient(report.SessionId, _now());
                Conversations.Send(conversation.Id, ConversationLinks.ReceiptText, new MessageCard(MessageCardKind.Report, delivery), null, _now());
            }, "Your physicist sees that you received the report."))
            Reload();
    }
}
