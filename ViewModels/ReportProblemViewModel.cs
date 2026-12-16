using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Report a Problem… (Q23): the person says what went wrong and sees each part that goes with it, word for word: the version line, the
/// last errors of the log with personal data cut out, and a picture of the window. Each part can be left out and the log lines can be
/// changed; the picture is off until the person turns it on, because any page can show a patient's data. It goes to the practice's
/// own administrators in Olympus, or into an email draft that the person sends. Olympus sends nothing to anybody else.
/// </summary>
public sealed partial class ReportProblemViewModel(DialogManager dialog, User user, ApplicationPageNames page, byte[]? picture) : ViewModelBase
{
    private readonly string _page = page.ToString();
    private string? _askedAbout;

    public bool CanSendToAdministrators { get; } = ProblemReports.CanSend(user);

    public string Lead => CanSendToAdministrators
        ? "The administrators of this practice read it in Olympus. Nothing goes to anybody else."
        : "Olympus makes an email draft. You choose who gets it and send it yourself.";

    public string PrimaryText => CanSendToAdministrators ? "Send to Administrators" : "Open Email Draft";

    public ICommand PrimaryCommand => CanSendToAdministrators ? SendCommand : OpenEmailCommand;

    [ObservableProperty] private string _body = string.Empty;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(GoesOutText))] private bool _includeDetails = true;

    public string Details { get; } = ProblemReports.DetailsText(page.ToString());

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(GoesOutText))] private bool _includeLog;

    /// <summary>The errors as they go out; the person can delete more.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(GoesOutText))] private string _logLines = string.Empty;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoLog))] private bool _isReading = true;

    /// <summary>There were log lines to send; stays true when the person empties the box.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoLog))] private bool _hasLog;

    public bool HasNoLog => !HasLog && !IsReading;

    /// <summary>Off at first on every page: Olympus has no mark for the pages that show patient data.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(GoesOutText))] private bool _includePicture;

    public bool HasPicture => picture is not null;

    /// <summary>The picture exactly as it goes out; made when the person asks for it.</summary>
    [ObservableProperty] private Bitmap? _preview;

    /// <summary>The picture shows in its own size, to read small text in it; off, it fits the dialog.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PictureSizeText))] private bool _isFullSize;

    public string PictureSizeText => IsFullSize ? "Fit to Dialog" : "Show in Full Size";

    [RelayCommand]
    private void TogglePictureSize() => IsFullSize = !IsFullSize;

    [ObservableProperty] private string? _message;

    /// <summary>One line with the parts that go out.</summary>
    public string GoesOutText
    {
        get
        {
            var parts = new List<string> { "your text" };
            if (IncludeDetails) parts.Add("the version and page");
            if (Log is not null) parts.Add("the log lines");
            if (IncludePicture && HasPicture) parts.Add("the picture");
            return "Goes out: " + string.Join(", ", parts) + (CanSendToAdministrators ? ", and your name." : ".");
        }
    }

    private string? Log => IncludeLog && !string.IsNullOrWhiteSpace(LogLines) ? LogLines : null;

    public bool IsClosed { get; private set; }

    /// <summary>Tests: replaces reading the log.</summary>
    internal Func<string> ReadLog { get; set; } = () => ProblemReports.ReadLog(DateTime.Now);

    /// <summary>Tests: replaces opening the mail app.</summary>
    internal Func<Control?, string, Task<bool>>? LaunchMail { get; set; }

    internal string? LastDraftPath { get; private set; }

    /// <summary>Reads the last errors. When the names to cut out can't be read, no log lines are offered.</summary>
    public async Task LoadAsync()
    {
        var text = string.Empty;
        var failure = await AttemptAsync(async () => text = await Loader.Heavy(ReadLog), "Could not read the log.");
        IsReading = false;
        if (failure is not null) Message = failure;
        if (text.Length == 0) return;
        HasLog = true;
        LogLines = text;
        IncludeLog = true;
    }

    partial void OnIncludePictureChanged(bool value)
    {
        if (!value || Preview is not null || picture is null) return;
        using var stream = new MemoryStream(picture);
        Preview = new Bitmap(stream);
    }

    /// <summary>False, with a message, while the report can't go out. Text that looks like patient data is asked about once.</summary>
    private bool IsReady()
    {
        Message = ProblemReportRules.Problem(Body, IncludeDetails ? Details : null, Log, IncludePicture ? picture : null);
        if (Message is not null) return false;
        var text = Body + "\n" + Log;
        if (_askedAbout == text || (AssistantPrivacy.Scrub(Body).RemovedCount == 0 && AssistantPrivacy.Scrub(Log).RemovedCount == 0)) return true;
        _askedAbout = text;
        Message = "The text looks like it has patient data, an email address or a telephone number. Take it out, or press the button again to send it as it is.";
        return false;
    }

    [RelayCommand]
    private async Task Send()
    {
        if (!CanSendToAdministrators || IsClosed || !IsReady()) return;
        var (body, shownPage, details, log, png) = (Body, IncludeDetails ? _page : null, IncludeDetails ? Details : null, Log, IncludePicture ? picture : null);
        Message = await AttemptAsync(() => Loader.Heavy(() => ProblemReports.Send(user, shownPage, body, details, log, png)), "Could not send the report.");
        if (Message is not null) return;
        Close();
        UserNotices.Info("Report a Problem", "Your report is with the administrators of this practice.");
    }

    [RelayCommand]
    private async Task OpenEmail(Control? anchor)
    {
        if (IsClosed || !IsReady()) return;
        var draft = Draft();
        string? path = null;
        Message = Attempt(() => path = EmailDraftFile.Write(draft), "Could not write the email.");
        if (path is null) return;
        LastDraftPath = path;
        if (await LauncherService.OpenEmailDraftAsync(anchor, path, LaunchMail)) Close();
        else Message = $"Could not open the mail app. The email is saved as {path}: open it from there.";
    }

    internal EmailDraft Draft()
    {
        var text = Body.Trim();
        if (IncludeDetails) text += "\n\n" + Details;
        if (Log is { } log) text += "\n\nLog:\n" + log;
        return new EmailDraft([], [], "Olympus problem report", text,
            IncludePicture && picture is not null ? [new EmailAttachment("Window.png", picture, "image/png")] : []);
    }

    [RelayCommand]
    private void Close()
    {
        if (IsClosed) return;
        Dismissed();
        dialog.Close(this);
    }

    internal void Dismissed()
    {
        IsClosed = true;
        var shown = Preview;
        Preview = null;
        shown?.Dispose();
    }
}
