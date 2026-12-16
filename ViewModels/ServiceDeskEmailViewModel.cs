using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A finding of the test in the Email Service Desk dialog: ticked ones are in the message.</summary>
public sealed partial class ServiceDeskFindingChoice(ServiceDeskFinding finding, Action changed) : ObservableObject
{
    public ServiceDeskFinding Finding { get; } = finding;
    public string Label => Finding.Found is null ? Finding.Title : $"{Finding.Title}: {Finding.Found}";

    [ObservableProperty] private bool _isIncluded = true;

    partial void OnIsIncludedChanged(bool value) => changed();
}

/// <summary>A photo in the Email Service Desk dialog. None is chosen from the start: the user looks at each one that goes out.</summary>
public sealed partial class ServiceDeskPhotoChoice : ObservableObject
{
    private const int ThumbnailWidth = 320;
    private readonly Action _changed;

    public ServiceDeskPhotoChoice(ServiceDeskPhoto photo, Action changed)
    {
        Photo = photo;
        _changed = changed;
        using var stream = new MemoryStream(photo.Jpeg);
        Thumbnail = Bitmap.DecodeToWidth(stream, ThumbnailWidth);
    }

    public ServiceDeskPhoto Photo { get; }
    public Bitmap Thumbnail { get; }
    public string Caption => $"{Photo.From} · {Photo.Name}";

    [ObservableProperty] private bool _isIncluded;

    partial void OnIsIncludedChanged(bool value) => _changed();
}

/// <summary>What the user chose: an email to open now in the mail app, or one already queued with Send later.</summary>
public sealed record ServiceDeskChoice(EmailDraft Draft, string Vendor, IReadOnlyList<ServiceDeskFinding> Findings, bool LogsCall, bool KeepsAddress, DateTime? QueuedFor, int QueuedId = 0)
{
    public string Address => Draft.To[0].Address;
}

/// <summary>
/// The Email Service Desk dialog (Q90): the vendor's address, the findings, the photos and the message the user may change. Before it
/// goes on, the user confirms that the text and the photos hold no patient data; a change after that takes the tick off again.
/// </summary>
public partial class ServiceDeskEmailViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ServiceDeskSource _source;
    private readonly Func<DateTime> _now;
    private string _written;

    public ServiceDeskEmailViewModel(DialogManager dialog, ServiceDeskSource source, Func<DateTime>? now = null, bool? service = null)
    {
        _dialog = dialog;
        _source = source;
        _now = now ?? (() => DateTime.Now);
        CanSendLater = service ?? ScheduledSends.HasService();
        Findings = source.Findings.Select(f => new ServiceDeskFindingChoice(f, Rewrite)).ToList();
        Photos = source.Photos.Select(p => new ServiceDeskPhotoChoice(p, Rewrite)).ToList();
        _to = source.Address ?? string.Empty;
        _vendor = source.Vendor;
        _subject = ServiceDeskEmail.Subject(source, source.Findings);
        _body = _written = ServiceDeskEmail.Body(source, source.Findings, 0);
        _dayText = Reminders.Tomorrow(_now()).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public string Lead => $"{ExportService.UnitLabel(_source.Unit)} · {_source.SiteName}. Olympus writes a draft; nothing goes out until you send it.";

    public IReadOnlyList<ServiceDeskFindingChoice> Findings { get; }
    public bool HasFindingChoice => Findings.Count > 1;
    public IReadOnlyList<ServiceDeskPhotoChoice> Photos { get; }
    public bool HasPhotos => Photos.Count > 0;

    /// <summary>The photos that could not be read, or that there are none.</summary>
    public string? PhotoNotice => _source.UnreadablePhotos.Count > 0 ? $"Could not read: {string.Join(", ", _source.UnreadablePhotos)}."
        : HasPhotos ? null : "There are no photos on this test or follow-up.";

    [ObservableProperty] private string _to;
    [ObservableProperty] private string? _vendor;
    [ObservableProperty] private string _subject;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WasChangedByHand))]
    private string _body;

    /// <summary>The message is not the drafted one any more: a new choice of findings or photos leaves it alone, and Draft Again writes it anew.</summary>
    public bool WasChangedByHand => Body != _written;

    [ObservableProperty] private string? _toError;
    [ObservableProperty] private string? _vendorError;
    [ObservableProperty] private string? _subjectError;
    [ObservableProperty] private string? _validationMessage;

    partial void OnToChanged(string value) => ToError = null;
    partial void OnVendorChanged(string? value) => VendorError = null;

    partial void OnSubjectChanged(string value)
    {
        SubjectError = null;
        HasNoPatientData = false;
    }

    partial void OnBodyChanged(string value) => HasNoPatientData = false;

    /// <summary>The user looked at the text and the photos: no patient name, number or date of birth.</summary>
    [ObservableProperty] private bool _hasNoPatientData;

    /// <summary>Keep the email as a service call of the unit (on).</summary>
    [ObservableProperty] private bool _logsCall = true;

    public bool OffersKeepAddress => _source.CanKeepAddress;

    /// <summary>Add the address to the unit's service contact (off).</summary>
    [ObservableProperty] private bool _keepsAddress;

    // ------------------------------------------------------------------ Send later

    /// <summary>A sync service can send it at a later time.</summary>
    public bool CanSendLater { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PrimaryText), nameof(WhenPreview))]
    private bool _sendsLater;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WhenPreview))] private string? _dayText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WhenPreview))] private string? _timeText = "08:00";

    public string PrimaryText => SendsLater ? "Send Later" : "Open in Mail App";

    /// <summary>When it goes out and to which addresses the service sends, or how to type a day and a time.</summary>
    public string WhenPreview => ScheduledSends.Parse(DayText, TimeText, _now()) is { } at
        ? $"Goes out on {DateWords.Describe(at, CultureInfo.CurrentCulture)} at {at.ToString("HH:mm", CultureInfo.CurrentCulture)}. {ScheduledSends.WhoSends(CanSendLater, ScheduledSends.KindEmail)} {Olympus.Sync.Contracts.MailBridge.RecipientRule} The photos go as one PDF."
        : "Type a day (tomorrow, fri, in 3 days or 2026-12-20) and a time such as 08:30.";

    // ------------------------------------------------------------------ The message

    private List<ServiceDeskFinding> Chosen => Findings.Where(f => f.IsIncluded).Select(f => f.Finding).ToList();
    private List<ServiceDeskPhoto> ChosenPhotos => Photos.Where(p => p.IsIncluded).Select(p => p.Photo).ToList();

    /// <summary>A finding or photo was ticked or not: the drafted text follows, unless the user changed it by hand.</summary>
    private void Rewrite()
    {
        HasNoPatientData = false;
        if (!WasChangedByHand) DraftAgain();
    }

    [RelayCommand]
    private void DraftAgain()
    {
        var chosen = Chosen;
        if (chosen.Count > 0) Subject = ServiceDeskEmail.Subject(_source, chosen);
        _written = ServiceDeskEmail.Body(_source, chosen, ChosenPhotos.Count);
        Body = _written;
        OnPropertyChanged(nameof(WasChangedByHand));
    }

    /// <summary>Opens a photo at full size, as it would go out, so that small text on it can be read.</summary>
    [RelayCommand]
    private async Task OpenPhoto(ServiceDeskPhotoChoice? photo)
    {
        if (photo is null) return;
        string? path = null;
        if (Attempt(() =>
            {
                path = TempReportFile.PathFor("Photo.jpg");
                File.WriteAllBytes(path, photo.Photo.Jpeg);
            }, "Could not open the photo.") is { } failure) ValidationMessage = failure;
        else if (await LauncherService.OpenFileAsync(null, path!) is not OpenFileResult.Opened) ValidationMessage = "Could not open the photo.";
    }

    /// <summary>Set when the dialog closes with the primary button.</summary>
    public ServiceDeskChoice? Result { get; private set; }

    [RelayCommand]
    private void Send()
    {
        ValidationMessage = ToError = VendorError = SubjectError = null;
        var to = ReportEmail.ParseAddresses(To, [], out var toProblem);
        if (to is null || to.Count == 0)
            ValidationMessage = ToError = toProblem ?? "Enter the email address of the service desk.";
        else if ((LogsCall || KeepsAddress) && string.IsNullOrWhiteSpace(Vendor))
            ValidationMessage = VendorError = "Enter the vendor.";
        else if (string.IsNullOrWhiteSpace(Subject))
            ValidationMessage = SubjectError = "Enter a subject.";
        else if (Chosen.Count == 0)
            ValidationMessage = "Choose at least one finding.";
        else if (string.IsNullOrWhiteSpace(Body))
            ValidationMessage = "Type the message first.";
        else if (ServiceDeskEmail.PatientDataProblem(Subject, Body) is { } patient)
            ValidationMessage = patient;
        else if (!HasNoPatientData)
            ValidationMessage = "Read the text and look at the photos, then tick that they hold no patient data.";
        if (ValidationMessage is not null) return;

        DateTime? queuedFor = null;
        var queuedId = 0;
        if (SendsLater)
        {
            var at = ScheduledSends.Parse(DayText, TimeText, _now());
            ValidationMessage = ScheduledSends.Problem(Body, at, _now()) ?? Attempt(() => queuedId = Queue(to!, at!.Value), "Could not queue the email.");
            if (ValidationMessage is not null) return;
            queuedFor = at;
        }

        Result = new ServiceDeskChoice(new EmailDraft(to!, [], Subject.Trim(), Body, ServiceDeskEmail.Attachments(ChosenPhotos)),
            Vendor?.Trim() ?? string.Empty, Chosen, LogsCall, KeepsAddress && OffersKeepAddress, queuedFor, queuedId);
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    private int Queue(IReadOnlyList<EmailAddress> to, DateTime at)
    {
        var photos = ChosenPhotos;
        (string, byte[])? file = photos.Count == 0 ? null
            : ServiceDeskEmail.PhotoPdf(_source, new LetterDraft(Vendor.NullIfBlank()?.Trim() ?? "Service desk", null, Subject.Trim(), Body), photos, _now().Date);
        return ScheduledSends.AddEmail(Subject, Body, to.Select(a => a.Address), at, _now(), file);
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
