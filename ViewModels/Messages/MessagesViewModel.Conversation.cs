using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Messages;

/// <summary>The open conversation: its request card or follow-up steps, its messages, and the actions on it.</summary>
public sealed partial class MessagesViewModel
{
    [ObservableProperty] private ConversationRow? _selected;

    partial void OnSelectedChanged(ConversationRow? value)
    {
        foreach (var row in Rows) row.IsSelected = row.Key == value?.Key;
        IsComposingNew = false;
        IsDeclining = false;
        IsResolving = false;
        IsRequestingDocuments = false;
        WritesStaffNote = false;
        SaveDraft();
        RestoreDraft(value?.Key);
        PendingFiles.Clear();
        SelectedCard = null;
        ClosePreview();
        ShowConversation();
        var unmarked = value is { IsMarkedUnread: true };
        if (unmarked) ClearUnreadMark(value!);
        MarkRead(reload: unmarked);
        NotifyMarks();
        LoadContext();
    }

    public bool HasSelection => Selected is not null && !IsComposingNew;

    public IReadOnlyList<MessageBubble> Bubbles { get; private set; } = [];
    public bool HasBubbles => Bubbles.Count > 0;

    public string SelectedTitle => Selected?.Title ?? "";
    public string SelectedSubline => Selected is null ? "" : $"{Selected.SiteName} · {Selected.KindText}{UnitText}";

    private string UnitText
    {
        get
        {
            int? unitId = Selected?.Entry.Request?.UnitId ?? Selected?.Entry.Issue?.UnitId;
            return unitId is { } id && _sources?.Units.TryGetValue(id, out var unit) == true ? " · " + ExportService.UnitLabel(unit) : "";
        }
    }

    private void ShowConversation()
    {
        NotifyArea();
        var now = _now();
        if (Selected is { } row && _sources is { } s)
        {
            var me = s.Me.UserId;
            CardChoices = Conversations.CardChoices(row.Entry.SiteId, UnitNames(row.Entry.SiteId), s.IsClient);
            Bubbles = BuildBubbles(row, s, me, now);
        }
        else
        {
            CardChoices = [];
            Bubbles = [];
        }
        CaseSteps = Selected?.Entry.Issue is { } issue ? CaseStep.Of(issue, RetestRequestOf(issue.Id)) : [];
        foreach (var name in new[]
                 {
                     nameof(HasSelection), nameof(CanEmailDraft), nameof(EmailsContacts), nameof(Bubbles), nameof(HasBubbles), nameof(SelectedTitle), nameof(SelectedSubline), nameof(RequestText),
                     nameof(HasRequest), nameof(RequestNote), nameof(HasRequestNote), nameof(RequestDecision), nameof(HasRequestDecision),
                     nameof(CanAcknowledge), nameof(CanSchedule), nameof(CanAccept), nameof(CanDecline), nameof(CanWithdraw), nameof(CanWrite), nameof(ComposerHint),
                     nameof(QuickReplies), nameof(HasQuickReplies), nameof(HasCaseSteps), nameof(CanAnswerFollowUp), nameof(CanRequestRetest),
                     nameof(CanResolve), nameof(AssigneeText), nameof(CanAssignToMe), nameof(CanUnassign), nameof(WaitingText), nameof(HasWaiting),
                     nameof(StatusText), nameof(StatusTone), nameof(HasStatus), nameof(CanWriteStaffNote), nameof(LinkedTaskText), nameof(HasLinkedTask),
                     nameof(CanCreateTask), nameof(NoteCount)
                 })
            OnPropertyChanged(name);
        LoadLinkedTask();
        LoadRequestedDocuments();
    }

    private Dictionary<int, string> UnitNames(int siteId) =>
        _sources?.Units.Values.Where(u => u.SiteID == siteId && u.id is not null)
            .ToDictionary(u => u.id!.Value, ExportService.UnitLabel) ?? [];

    private ClientRequest? RetestRequestOf(int issueId) =>
        _sources?.Requests.Where(r => r.TestIssueId == issueId && r.Status != ClientWrites.Withdrawn).OrderByDescending(r => r.Id).FirstOrDefault();

    /// <summary>Marks the open row's unread messages read (read receipts, synced); the list and bell update on the next read.</summary>
    private void MarkRead(bool reload = false)
    {
        if (Selected is not { IsUnread: true } row || _sources is not { } s) return;
        var ids = ConversationList.UnreadIds(row.Entry, s.Data, s.Me.UserId, s.IsClient);
        if ((Attempt(() => Conversations.MarkRead(ids, _now())) is null && ids.Count > 0) || reload) Reload();
    }

    // ------------------------------------------------------------------ status, waiting, assignee (option 11)

    public string? StatusText => Selected?.StatusText;
    public string StatusTone => Selected?.StatusTone ?? "Neutral";
    public bool HasStatus => Selected?.HasStatus == true;
    public string? WaitingText => Selected?.WaitingText;
    public bool HasWaiting => Selected?.HasWaiting == true;
    public string? AssigneeText => Selected?.AssigneeText;

    public bool CanAssignToMe => IsStaff && Selected?.Entry.Conversation is not null && Selected.Entry.AssignedUserId != GlobalConfig.currentUser?.UserId;
    public bool CanUnassign => IsStaff && Selected?.Entry.AssignedUserId is not null;

    [RelayCommand]
    private void AssignToMe() => Assign(GlobalConfig.currentUser?.UserId);

    [RelayCommand]
    private void Unassign() => Assign(null);

    private void Assign(int? userId)
    {
        if (Selected?.Entry.Conversation is not { } conversation || GlobalConfig.currentUser is not { } me) return;
        if (Try("Assign", () => Conversations.Assign(conversation.Id, userId, me), userId is null ? "No one is assigned now." : "Assigned to you."))
            Reload();
    }

    /// <summary>The practice's answer time in working days (administrators change it; option 11).</summary>
    [ObservableProperty] private int _answerDays = MessageAnswerTime.DefaultDays;

    public IReadOnlyList<int> AnswerDayChoices { get; } = [1, 2, 3, 5, 10];

    partial void OnAnswerDaysChanged(int value)
    {
        if (_showing || _sources is null || value == _sources.AnswerDays) return;
        if (Try("Answer time", () => MessageAnswerTime.Save(value), $"Sites wait at most {value} working days before the bell shows it."))
            Reload();
    }

    // ------------------------------------------------------------------ the request card (options 1 and 2)

    private ClientRequest? Request => Selected?.Entry.Request;

    public bool HasRequest => Request is not null;

    public string RequestText => Request is { } r ? $"{r.Title}{(r.NewUnit is { } unit ? " · " + unit.Detail : "")} · {r.PreferredText} · {(r.IsUnitChange ? "reported" : "asked")} by {r.CreatedByName ?? "the site"} on {ConversationRow.Day(r.CreatedDate)}" : "";

    public string? RequestNote => Request?.Note.NullIfBlank();
    public bool HasRequestNote => RequestNote is not null;

    public string? RequestDecision => Request switch
    {
        { Status: ClientWrites.Acknowledged } r => $"Acknowledged by {r.AcknowledgedBy} on {Day(r.AcknowledgedDate)}",
        { Status: ClientWrites.Scheduled } r => $"Scheduled by {r.DecidedBy} on {Day(r.DecidedDate)}",
        { Status: SiteReportWrites.Accepted } r => $"Accepted by {r.DecidedBy} on {Day(r.DecidedDate)}: the unit register follows the report",
        { Status: ClientWrites.Declined } r => $"Declined by {r.DecidedBy}: {r.DecisionNote}",
        { Status: ClientWrites.Withdrawn } => "Withdrawn by the site",
        _ => null
    };

    public bool HasRequestDecision => RequestDecision is not null;

    private static string Day(DateTime? day) => day is { } d ? ConversationRow.Day(d) : "?";

    public bool CanAcknowledge => IsStaff && Request?.Status == ClientWrites.Open;
    public bool CanSchedule => IsStaff && Request is { IsOpen: true, IsUnitChange: false };

    /// <summary>Accept a unit change that the site reported (Q29).</summary>
    public bool CanAccept => IsStaff && SiteReportAnswers.CanAnswer && Request is { IsOpen: true, IsUnitChange: true };
    public bool CanDecline => IsStaff && Request?.IsOpen == true;
    public bool CanWithdraw => IsClient && Request is { IsOpen: true } r && r.CreatedByUserId == GlobalConfig.currentUser?.UserId;

    [RelayCommand]
    private void Acknowledge()
    {
        if (Request is not { } r || GlobalConfig.currentUser is not { } me) return;
        if (Try("Acknowledge", () => ClientRequests.Acknowledge(r.Id, me, _now()), "The site sees that you saw the request.")) Reload();
    }

    [RelayCommand]
    private void AcceptUnitChange()
    {
        if (CanAccept && Request is { } r) SiteReportAnswers.Accept(new SiteReportHost(Dialog, Try, NotifyUser, () => Reload()), r);
    }

    private readonly Planning.BookingCheck _scheduleCheck = new();

    [RelayCommand]
    private void Schedule()
    {
        if (Request is not { } r || GlobalConfig.currentUser is not { } me) return;
        // This page has no dialogs: the first press says what is wrong with the day, a second press books anyway (Q14, Q35).
        _scheduleCheck.Show(new[] { ClientRequests.BookingOf(r, me, _now().Date) });
        if (_scheduleCheck.Stops())
        {
            NotifyUser("Schedule", $"{_scheduleCheck.Text}\nPress Schedule again to book anyway.", false);
            return;
        }

        if (Try("Schedule", () => ClientRequests.Schedule(r.Id, me, _now().Date), "A calendar task was added. Plan its date on the Boards page.")) Reload();
    }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection))] private bool _isDeclining;
    [ObservableProperty] private string _declineReason = string.Empty;

    [RelayCommand]
    private void StartDecline()
    {
        DeclineReason = string.Empty;
        IsDeclining = true;
    }

    [RelayCommand]
    private void CancelDecline() => IsDeclining = false;

    [RelayCommand]
    private void ConfirmDecline()
    {
        if (Request is not { } r || GlobalConfig.currentUser is not { } me) return;
        if (Try("Decline", () => ClientRequests.Decline(r.Id, DeclineReason, me, _now().Date), "The site sees the reason."))
        {
            IsDeclining = false;
            Reload();
        }
    }

    [RelayCommand]
    private void Withdraw()
    {
        if (Request is not { } r) return;
        if (Try("Withdraw", () => ClientRequests.Withdraw(r.Id), "Your request was withdrawn.")) Reload();
    }

    // ------------------------------------------------------------------ a follow-up's case (option 12)

    public IReadOnlyList<CaseStep> CaseSteps { get; private set; } = [];
    public bool HasCaseSteps => CaseSteps.Count > 0;

    private TestIssue? Issue => Selected?.Entry.Issue;

    public bool CanAnswerFollowUp => IsClient && Issue is { IsOpen: true } i && i.Response?.Kind != ClientWrites.Fixed;
    public bool CanRequestRetest => IsClient && Issue is { IsOpen: true } i && RetestRequestOf(i.Id) is null;
    public bool CanResolve => IsStaff && Issue is { IsOpen: true };

    [RelayCommand]
    private void ServiceBooked() => Answer(ClientWrites.ServiceBooked);

    [RelayCommand]
    private void MarkFixed() => Answer(ClientWrites.Fixed);

    private void Answer(string response)
    {
        if (Issue is not { } issue) return;
        var note = DraftText.NullIfBlank();
        if (Try(response, () => TestIssues.RespondAsClient(issue.Id, response, _now().Date, note), "Your physicist sees your answer."))
        {
            DraftText = string.Empty;
            Reload();
        }
    }

    [RelayCommand]
    private void RequestRetest()
    {
        if (Issue is not { } issue || Selected is not { } row) return;
        var note = DraftText.NullIfBlank();
        if (Try("Request a retest", () => ClientRequests.Add(row.Entry.SiteId, issue.UnitId, ClientRequests.Retest, null, null, note, _now(), issue.Id),
                "Your physicist sees the request."))
        {
            DraftText = string.Empty;
            Reload();
        }
    }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection))] private bool _isResolving;
    [ObservableProperty] private string _resolution = string.Empty;

    [RelayCommand]
    private void StartResolve()
    {
        Resolution = string.Empty;
        IsResolving = true;
    }

    [RelayCommand]
    private void CancelResolve() => IsResolving = false;

    [RelayCommand]
    private void ConfirmResolve()
    {
        if (Issue is not { } issue) return;
        if (Try("Resolve", () => TestIssues.Resolve(issue.Id, Resolution, _now()), "The follow-up is resolved."))
        {
            IsResolving = false;
            Reload();
        }
    }

    // ------------------------------------------------------------------ the composer (options 3, 6, 9, 10)

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SendCommand))] private string _draftText = string.Empty;

    public bool CanWrite => Selected?.Entry.CanWrite == true;

    public string ComposerHint => Selected?.Entry.Kind switch
    {
        ConversationEntryKind.Request => "Write a note on this request",
        ConversationEntryKind.FollowUp => "Write about this follow-up",
        _ => "Write a message"
    };

    /// <summary>Staff: the practice's quick replies (option 6); a client account: three fixed quick asks.</summary>
    public IReadOnlyList<QuickReply> QuickReplies => Selected is null ? [] : _quickReplies ??= LoadQuickReplies();

    private IReadOnlyList<QuickReply>? _quickReplies;

    private static IReadOnlyList<QuickReply> LoadQuickReplies() => IsClient
        ? Models.Messages.QuickReplies.QuickAsks.Select((a, i) => new QuickReply(-1 - i, a.Name, a.Body, i)).ToList()
        : Models.Messages.QuickReplies.All();

    public bool HasQuickReplies => QuickReplies.Count > 0;

    [RelayCommand]
    private void UseQuickReply(QuickReply? reply)
    {
        if (reply is null || Selected is null) return;
        var text = FillReply(reply);
        DraftText = string.IsNullOrWhiteSpace(DraftText) ? text : DraftText.TrimEnd() + Environment.NewLine + text;
    }

    /// <summary>The quick reply's text with the open row's {site}, {unit} and {date} filled in.</summary>
    private string FillReply(QuickReply reply)
    {
        if (Selected is not { } row) return reply.Body;
        int? unitId = row.Entry.Request?.UnitId ?? row.Entry.Issue?.UnitId;
        var unit = unitId is { } id && _sources?.Units.TryGetValue(id, out var u) == true ? ExportService.UnitLabel(u) : null;
        return Models.Messages.QuickReplies.Fill(reply.Body, row.SiteName, unit, row.Entry.Request?.PreferredFrom);
    }

    /// <summary>The records the message can carry (option 9).</summary>
    [ObservableProperty] private IReadOnlyList<CardChoice> _cardChoices = [];

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedCard))] private CardChoice? _selectedCard;

    public bool HasSelectedCard => SelectedCard is not null;

    [RelayCommand]
    private void ClearCard() => SelectedCard = null;

    /// <summary>Files to send with the message (option 10).</summary>
    public ObservableCollection<AttachmentFile> PendingFiles { get; } = [];

    /// <summary>Asks the view for files to attach (the storage picker); it calls <see cref="AddFiles"/>.</summary>
    public event Action? PickFilesRequested;

    [RelayCommand]
    private void AttachFiles() => PickFilesRequested?.Invoke();

    /// <summary>Adds picked files; refuses a type a message can't carry or a file over 10 MB with a toast.</summary>
    public void AddFiles(IEnumerable<AttachmentFile> files)
    {
        foreach (var file in files)
        {
            if (!ClientWrites.IsAllowedAttachment(file.FileName))
                NotifyUser("Attach file", $"{file.FileName}: attach a PDF, picture, text, Word, Excel or DICOM file.", success: false);
            else if (file.Data.LongLength > SyncPayload.MaxBlobColumnBytes)
                NotifyUser("Attach file", $"{file.FileName} is over 10 MB.", success: false);
            else if (file.Data.Length == 0)
                NotifyUser("Attach file", $"{file.FileName} is empty.", success: false);
            else PendingFiles.Add(file);
        }
    }

    /// <summary>Q5: an image pasted into the message box is attached like a picked picture (the same type and size checks).</summary>
    [RelayCommand]
    private void PasteImage(PastedImage? image)
    {
        if (image is not null) AddFiles([new AttachmentFile(image.FileName, image.Png)]);
    }

    /// <summary>A picked file over 10 MB (not read).</summary>
    public void RefuseTooLarge(string fileName) => NotifyUser("Attach file", $"{fileName} is over 10 MB.", success: false);

    [RelayCommand]
    private void RemoveFile(AttachmentFile? file)
    {
        if (file is not null) PendingFiles.Remove(file);
    }

    private bool CanSend() => !string.IsNullOrWhiteSpace(DraftText);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        if (Selected is not { } row) return;
        if (WritesStaffNote)
        {
            SendStaffNote(row);
            return;
        }
        var body = DraftText;
        var card = SelectedCard?.Card;
        var files = PendingFiles.ToList();
        var entry = row.Entry;
        var sent = Try("Send", () =>
        {
            if (entry.Conversation is { } conversation) Conversations.Send(conversation.Id, body, card, files, _now());
            else if (entry.Request is { } request)
                Conversations.StartAndSend(entry.SiteId, request.Title, ClientWrites.RequestConversation, request.Id, null, body, card, files, _now());
            else if (entry.Issue is { } issue)
                Conversations.StartAndSend(entry.SiteId, issue.TestName, ClientWrites.FollowUpConversation, null, issue.Id, body, card, files, _now());
        });
        if (!sent) return;
        DraftText = string.Empty;
        PendingFiles.Clear();
        SelectedCard = null;
        Reload();
    }

    // ------------------------------------------------------------------ files (option 10)

    /// <summary>Asks the view to open a saved file with the computer's default app.</summary>
    public event Action<string>? OpenFileRequested;

    [RelayCommand]
    private void OpenFile(MessageAttachment? file)
    {
        if (file is null) return;
        string? path = null;
        if (!Try("Open file", () =>
            {
                var data = Conversations.AttachmentData(file.Id) ?? throw new InvalidOperationException("That file is no longer there.");
                path = MessageFiles.SaveForOpening(Path.Combine(Path.GetTempPath(), "Olympus", "Messages"), file.Id, file.FileName, data);
            }))
            return;
        if (path is not null) OpenFileRequested?.Invoke(path);
    }

    // ------------------------------------------------------------------ a new message (option 3)

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection))] private bool _isComposingNew;
    [ObservableProperty] private string _newSubject = string.Empty;
    [ObservableProperty] private string _newBody = string.Empty;
    [ObservableProperty] private SiteOption? _newSite;

    public IReadOnlyList<SiteOption> NewSiteOptions => SiteOptions.Where(o => o.SiteId is not null).ToList();

    public bool CanStartNew => NewSiteOptions.Count > 0;

    [RelayCommand]
    private void StartNew()
    {
        NewSubject = string.Empty;
        NewBody = string.Empty;
        NewArea = ConversationAreaChoice.WholeSite;
        NewSite = NewSiteOptions.FirstOrDefault(o => o.SiteId == SelectedSiteOption?.SiteId) ?? NewSiteOptions.FirstOrDefault();
        OnPropertyChanged(nameof(NewSiteOptions));
        IsComposingNew = true;
    }

    [RelayCommand]
    private void CancelNew() => IsComposingNew = false;

    [RelayCommand]
    private void SendNew()
    {
        if (NewSite?.SiteId is not { } siteId) return;
        var id = 0;
        if (!Try("New message", () => id = Conversations.StartAndSend(siteId, NewSubject, ClientWrites.MessageConversation, null, null, NewBody, null, null, _now(),
                    IsStaff ? NewArea.Modality : null),
                "Your message was sent."))
            return;
        IsComposingNew = false;
        _pendingKey = ConversationList.MessageKey(id);
        Reload();
    }
}
