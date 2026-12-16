using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Sync;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>What a link is made for: one signed report with its client copy (<see cref="Pdf"/>), or one follow-up with the text an engineer sees.</summary>
public sealed record ExpiringLinkSubject(string Purpose, string RecordUid, string Lead, IReadOnlyList<string> Facts, string EmailSubject, byte[]? Pdf = null, string? PdfName = null, string? Problem = null, long? RecordSeq = null)
{
    public bool IsReport => Purpose == ExpiringLinks.Report;
}

/// <summary>A choice of how long a link works.</summary>
public sealed record LinkDaysChoice(int Days)
{
    public static IReadOnlyList<LinkDaysChoice> All { get; } = new[] { 3, 7, ExpiringLinks.DefaultDays, ExpiringLinks.MaxDays }.Select(d => new LinkDaysChoice(d)).ToList();
    public override string ToString() => $"{Days} days";
}

/// <summary>
/// Share Report Link and Ask Engineer (Q87, Q91): the person looks at the PDF that goes out, or edits the text the engineer sees, then makes
/// an expiring link. The address is shown once, to copy or to put in an email draft; Olympus sends nothing. The draft file holds the address,
/// and the PDF that was looked at stays in a temporary folder: <see cref="TempReportFile.Purge"/> removes both at sign-out
/// and at exit when they are older than ten minutes, else at the next start.
/// </summary>
public sealed partial class ExpiringLinkViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ExpiringLinkSubject _subject;
    private readonly IExpiringLinkCalls _calls;

    public ExpiringLinkViewModel(DialogManager dialog, ExpiringLinkSubject subject, IExpiringLinkCalls calls)
    {
        (_dialog, _subject, _calls) = (dialog, subject, calls);
        _problem = subject.Problem ?? string.Empty;
    }

    public bool IsReport => _subject.IsReport;
    public bool IsEngineer => !IsReport;
    public string Title => IsReport ? "Share Report Link" : "Ask Service Engineer";
    public string Lead => _subject.Lead;

    /// <summary>What the page of an engineer's link shows besides the text.</summary>
    public string FactsText => string.Join(Environment.NewLine, _subject.Facts);

    public string Explanation => IsReport
        ? "Anyone with the link opens this one report in a browser, without an account. It is the client copy, without internal notes. The sync server can't check that the PDF belongs to this test: look at it before it goes out."
        : "Anyone with the link sees the text below and these facts about the unit, and answers once: what was done, parts, the date, and a service report. The answer comes to this follow-up for you to accept.";

    public IReadOnlyList<LinkDaysChoice> DayChoices => LinkDaysChoice.All;

    [ObservableProperty] private LinkDaysChoice _days = LinkDaysChoice.All.First(d => d.Days == ExpiringLinks.DefaultDays);

    /// <summary>The text the engineer sees.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ProblemCount))] private string _problem;

    public string ProblemCount => $"{Problem.Trim().Length} of {ExpiringLinks.MaxProblemLength} characters";
    public string CheckText => IsReport ? "I looked at the PDF: it may go out *" : "I checked: no patient data and no names in the text *";

    /// <summary>The person looked at the PDF or the text. A report's tick waits until the PDF was opened; a change of the text takes it off.</summary>
    [ObservableProperty] private bool _isChecked;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanCheck))] private bool _hasSeenFile;

    public bool CanCheck => IsEngineer || HasSeenFile;

    partial void OnProblemChanged(string value)
    {
        IsChecked = false;
        ValidationMessage = null;
    }

    partial void OnIsCheckedChanged(bool value) => ValidationMessage = null;

    [ObservableProperty] private string? _validationMessage;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(MakeCommand), nameof(CancelCommand))] private bool _isBusy;

    // ------------------------------------------------------------------ The PDF

    /// <summary>Tests: replaces opening the PDF and the email draft.</summary>
    internal Func<Control?, string, Task<bool>>? Launch { get; set; }

    internal string? LastDraftPath { get; private set; }

    /// <summary>Opens the PDF that goes out, exactly as the link gives it.</summary>
    [RelayCommand]
    private async Task OpenPdf(Control? anchor)
    {
        if (_subject.Pdf is not { } pdf) return;
        string? path = null;
        if (Attempt(() =>
            {
                path = TempReportFile.PathFor(_subject.PdfName ?? "report.pdf", TempReportFile.Links);
                File.WriteAllBytes(path, pdf);
            }, "Could not write the PDF.") is { } failure)
        {
            ValidationMessage = failure;
            return;
        }

        if (await LauncherService.OpenFileAsync(anchor, path!, Launch) is OpenFileResult.Opened) HasSeenFile = true;
        else ValidationMessage = $"No app opened the PDF. It is saved as {path}.";
    }

    // ------------------------------------------------------------------ Make the link

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMade), nameof(IsNotMade), nameof(FooterCommand), nameof(CancelText), nameof(EndsText))]
    private NewLink? _link;

    public bool IsMade => Link is not null;
    public bool IsNotMade => !IsMade;

    /// <summary>Make Link until the link is made; then the footer has only Close.</summary>
    public IAsyncRelayCommand? FooterCommand => IsMade ? null : MakeCommand;
    public string CancelText => IsMade ? "Close" : "Cancel";

    public string EndsText => Link is { } link
        ? $"The link works until {link.EndsAt.ToString("g", CultureInfo.CurrentCulture)}. Copy it now: Olympus does not show it again. You can revoke it in Multi-user Sync › Expiring links."
        : string.Empty;

    internal const string ChangedText = "This test changed after the PDF was made. Close this window, sync, then make the link again.";

    private bool CanMake => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanMake))]
    private async Task Make()
    {
        if (IsMade) return;
        ValidationMessage = Missing();
        if (ValidationMessage is not null) return;
        // The test may have changed while the dialog was open: the PDF is then no longer its report.
        if (Attempt(() =>
            {
                if (_subject.RecordSeq is { } seq && ExpiringLinkCalls.SyncedSeq("TestSessions", _subject.RecordUid) != seq) ValidationMessage = ChangedText;
            }, "Could not read the test.") is { } unread) ValidationMessage = unread;
        if (ValidationMessage is not null) return;
        IsBusy = true;
        NewLink? made = null;
        var request = new CreateLinkRequest(_subject.Purpose, _subject.RecordUid, Days.Days, Problem: IsEngineer ? Problem.Trim() : null, RecordSeq: _subject.RecordSeq);
        var failure = await CallAsync(async () => made = await _calls.CreateAsync(request, _subject.Pdf, CancellationToken.None), "make");
        IsBusy = false;
        if (failure is null) Link = made;
        else ValidationMessage = failure;
    }

    private string? Missing() =>
        IsEngineer && string.IsNullOrWhiteSpace(Problem) ? "Write what the engineer must look at."
        : IsEngineer && Problem.Trim().Length > ExpiringLinks.MaxProblemLength ? $"Keep the text under {ExpiringLinks.MaxProblemLength} characters."
        : IsEngineer && ServiceDeskEmail.PatientDataProblem(Problem) is { } patient ? patient
        : !IsChecked ? IsReport ? "Open the PDF, look at it, and tick that it may go out." : "Tick that the text holds no patient data and no names."
        : null;

    /// <summary>A call to the sync service; the message for the person when it failed.</summary>
    internal static async Task<string?> CallAsync(Func<Task> call, string what)
    {
        try
        {
            await call();
            return null;
        }
        catch (SyncRefusedException e)
        {
            LogService.Info($"Expiring link: {what} refused ({e.Code})");
            return e.Code is "not_found" or "http_404" or "http_405" ? "The sync server is older than this version of Olympus and has no expiring links yet." : e.Message;
        }
        catch (HttpRequestException e)
        {
            LogService.Warn($"Expiring link: {what}: the sync service could not be reached", e);
            return "The sync server could not be reached. Check that this computer is online.";
        }
        catch (OperationCanceledException e)
        {
            LogService.Warn($"Expiring link: {what}: no answer in time", e);
            return "The sync server did not answer in time.";
        }
    }

    // ------------------------------------------------------------------ Give it to the person

    [ObservableProperty] private string? _doneMessage;

    [RelayCommand]
    private async Task CopyLink(Control? anchor)
    {
        if (Link is not { } link) return;
        if (TopLevel.GetTopLevel(anchor)?.Clipboard is not { } clipboard)
        {
            ValidationMessage = "Could not reach the clipboard.";
            return;
        }

        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, link.Address);
        DoneMessage = "Link copied.";
    }

    /// <summary>Opens an email draft with the link in the mail app; the person chooses who gets it and sends it.</summary>
    [RelayCommand]
    private async Task DraftEmail(Control? anchor)
    {
        if (Link is not { } link) return;
        string? path = null;
        if (Attempt(() => path = EmailDraftFile.Write(new EmailDraft([], [], _subject.EmailSubject, EmailBody(link), [])), "Could not write the email.") is { } failure)
        {
            ValidationMessage = failure;
            return;
        }

        LastDraftPath = path;
        if (await LauncherService.OpenEmailDraftAsync(anchor, path!, Launch)) DoneMessage = "The email draft is open in your mail app. Olympus sends nothing.";
        else ValidationMessage = $"Could not open the mail app. The email is saved as {path}: open it from there.";
    }

    internal string EmailBody(NewLink link)
    {
        var lines = new List<string> { "Hello,", "", IsReport ? "You can open this report in a browser, without an account:" : "Please open this page and write what you did on the unit. No account is needed:" };
        if (IsReport) lines.Add(_subject.Lead);
        lines.AddRange(["", link.Address, "", $"The link works until {link.EndsAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}. Anyone who has it can use it, so please do not pass it on.", "", "Kind regards,"]);
        if (GlobalConfig.currentUser?.DisplayName.NullIfBlank() is { } name) lines.Add(name);
        return string.Join(Environment.NewLine, lines);
    }

    // Not while the link is being made: its address would be lost.
    [RelayCommand(CanExecute = nameof(CanMake))]
    private void Cancel()
    {
        _dialog.Close(this, new CloseDialogOptions { Success = IsMade });
    }
}
