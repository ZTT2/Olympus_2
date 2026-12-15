using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One test report of a report email: its test session, its line in the body ("Siemens Ysio · Annual survey · 2026-12-08") and its PDF's file name.</summary>
public sealed record ReportEmailItem(int SessionId, string Line, string FileName);

/// <summary>What the compose dialog starts from.</summary>
/// <param name="Site">The site's name.</param>
/// <param name="Unit">The unit (or "3 units") for the body's {unit}.</param>
/// <param name="Date">The test date (or the visit day).</param>
/// <param name="Subject">The subject to start with.</param>
/// <param name="Reports">The reports in the email.</param>
/// <param name="Contacts">The site's contacts (primary first).</param>
/// <param name="Physicist">The body's {physicist}.</param>
/// <param name="NeedsSigning">The test is complete and not signed: the primary button is Sign and Email.</param>
/// <param name="CombinedFileName">Set on the site visit plan: the combined visit report is offered instead of one PDF per report.</param>
public sealed record ReportEmailRequest(string Site, string Unit, DateTime Date, string Subject, IReadOnlyList<ReportEmailItem> Reports,
    IReadOnlyList<SiteContact> Contacts, string? Physicist, bool NeedsSigning = false, string? CombinedFileName = null)
{
    /// <summary>A drafted text in place of the standard body (a visit letter, SWS.12); null keeps the standard body.</summary>
    public string? Body { get; init; }
}

/// <summary>What the user chose in the compose dialog: the recipients, subject and body, and the combined visit report or one PDF per report.</summary>
public sealed record ReportEmailChoice(IReadOnlyList<EmailAddress> To, IReadOnlyList<EmailAddress> Cc, string Subject, string Body, bool Combined)
{
    /// <summary>Q89: lock every PDF attachment with this password (null: send open). Held in memory only; never stored or logged.</summary>
    public string? PdfPassword { get; init; }

    /// <summary>The draft with its attachments (PDFs locked when <see cref="PdfPassword"/> is set; throws InvalidOperationException when one can't be).</summary>
    public EmailDraft ToDraft(IReadOnlyList<EmailAttachment> attachments) => new(To, Cc, Subject, Body,
        string.IsNullOrEmpty(PdfPassword)
            ? attachments
            : attachments.Select(a => a.ContentType == "application/pdf" ? a with { Content = Services.PdfPassword.Protect(a.Content, PdfPassword) } : a).ToList());
}

/// <summary>A site contact with an email address, offered in the compose dialog with To and Cc buttons.</summary>
public sealed record ReportEmailContact(SiteContact Contact)
{
    public string Address => Contact.Email!.Trim();

    /// <summary>"Jane Doe · Radiation safety officer · Primary".</summary>
    public string Label => string.Join(" · ", new[] { Contact.Name, Contact.Role, Contact.IsPrimary ? "Primary" : null }
        .Where(t => !string.IsNullOrWhiteSpace(t)));
}

/// <summary>
/// The Email Report dialog (glossary: report email): To (the site's primary contact to start with), Cc, Subject, the body from
/// <see cref="ReportEmail.DefaultBodyTemplate"/>, and the attachments. Its primary button closes it with a
/// <see cref="ReportEmailChoice"/>: Open in Mail App, or Sign and Email for a test not signed yet. The page then signs (when
/// needed), makes the PDFs and opens the email draft (<see cref="ReportEmailSending"/>).
/// </summary>
public partial class ReportEmailViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ReportEmailRequest _request;

    public ReportEmailViewModel(DialogManager dialog, ReportEmailRequest request)
    {
        _dialog = dialog;
        _request = request;
        Contacts = ReportEmail.WithEmail(request.Contacts).Select(c => new ReportEmailContact(c)).ToList();
        // The contacts that receive reports (SWS.14), else the primary contact.
        var recipients = ContactNotices.RecipientsFor(request.Contacts, ContactNotices.Reports);
        var recipient = recipients.FirstOrDefault();
        _to = recipients.Aggregate(string.Empty, (to, c) => ReportEmail.AddAddress(to, c.Email!.Trim()));
        _subject = request.Subject;
        _body = request.Body ?? ReportEmail.Expand(ReportEmail.DefaultBodyTemplate, ReportEmail.Values(request.Site, recipient?.Name, request.Unit,
            request.Date, request.Reports.Select(r => r.Line), request.Physicist));
    }

    public string Title => _request.Reports.Count == 1 ? "Email Report" : "Email Reports";

    public string Lead => _request.NeedsSigning
        ? "The test is signed first. Then the email opens in your mail app as a draft with the report attached, ready to check and send."
        : "The email opens in your mail app as a draft with the PDF attached, ready to check and send. Nothing is sent from Olympus.";

    /// <summary>The site's contacts that have an email address.</summary>
    public IReadOnlyList<ReportEmailContact> Contacts { get; }

    public bool HasContacts => Contacts.Count > 0;
    public bool HasNoContacts => !HasContacts;

    [ObservableProperty] private string _to;
    [ObservableProperty] private string? _cc;
    [ObservableProperty] private string _subject;
    [ObservableProperty] private string _body;

    [ObservableProperty] private string? _toError;
    [ObservableProperty] private string? _ccError;
    [ObservableProperty] private string? _subjectError;
    [ObservableProperty] private string? _validationMessage;

    partial void OnToChanged(string value) => ToError = null;
    partial void OnCcChanged(string? value) => CcError = null;
    partial void OnSubjectChanged(string value) => SubjectError = null;

    /// <summary>The site visit plan offers the combined visit report as the attachment.</summary>
    public bool OffersCombined => _request.CombinedFileName is not null;

    /// <summary>One PDF: the combined visit report (only when offered). Otherwise one PDF per report.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SendsSeparate), nameof(Attachments))]
    private bool _sendsCombined;

    public bool SendsSeparate
    {
        get => !SendsCombined;
        set => SendsCombined = !value;
    }

    /// <summary>The attachments' file names, one per line.</summary>
    public string Attachments => SendsCombined && _request.CombinedFileName is { } combined
        ? combined
        : string.Join("\n", _request.Reports.Select(r => r.FileName));

    /// <summary>Q89: lock the PDFs with a password (off). The password is typed here, held in memory and never stored.</summary>
    [ObservableProperty] private bool _lockPdf;

    [ObservableProperty] private string? _password;

    [ObservableProperty] private string? _passwordError;

    partial void OnPasswordChanged(string? value) => PasswordError = null;

    public string SeparateText => $"Each report as its own PDF ({_request.Reports.Count})";

    public string PrimaryText => _request.NeedsSigning ? "Sign and Email" : "Open in Mail App";

    /// <summary>Set when the dialog closes with the primary button.</summary>
    public ReportEmailChoice? Result { get; private set; }

    [RelayCommand]
    private void AddTo(ReportEmailContact? contact)
    {
        if (contact is not null) To = ReportEmail.AddAddress(To, contact.Address);
    }

    [RelayCommand]
    private void AddCc(ReportEmailContact? contact)
    {
        if (contact is not null) Cc = ReportEmail.AddAddress(Cc, contact.Address);
    }

    [RelayCommand]
    private void Send()
    {
        ValidationMessage = ToError = CcError = SubjectError = null;
        var to = ReportEmail.ParseAddresses(To, _request.Contacts, out var toProblem);
        if (to is null || to.Count == 0)
        {
            ValidationMessage = ToError = toProblem ?? "Enter the email address to send the report to.";
            return;
        }

        var cc = ReportEmail.ParseAddresses(Cc, _request.Contacts, out var ccProblem);
        if (cc is null)
        {
            ValidationMessage = CcError = ccProblem;
            return;
        }

        if (string.IsNullOrWhiteSpace(Subject))
        {
            ValidationMessage = SubjectError = "Enter a subject.";
            return;
        }

        if (LockPdf && PdfPassword.Problem(Password) is { } passwordProblem)
        {
            ValidationMessage = PasswordError = passwordProblem;
            return;
        }

        Result = new ReportEmailChoice(to, cc, Subject.Trim(), Body ?? string.Empty, SendsCombined && OffersCombined)
        {
            PdfPassword = LockPdf ? Password : null
        };
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
