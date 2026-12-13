using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// A site's points of contact: pick one on the left to edit it on the right. Physicists add, edit and delete;
/// clients see the list read-only.
/// </summary>
public partial class SiteContactsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public SiteContactsViewModel(DialogManager dialog, Sites site, bool readOnly)
    {
        _dialog = dialog;
        Site = site;
        IsReadOnly = readOnly;
        Reload();
        if (Contacts.FirstOrDefault() is { } first) Selected = first;
        else if (CanEdit) New();
    }

    public Sites Site { get; }
    public bool IsReadOnly { get; }
    public bool CanEdit => !IsReadOnly;
    public string Title => $"Points of Contact · {Site.Name}";

    public BulkObservableCollection<SiteContact> Contacts { get; } = new();

    /// <summary>True after any contact was saved or deleted (the page refreshes its summary).</summary>
    public bool Changed { get; private set; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelected), nameof(CanDelete), nameof(SaveText))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private SiteContact? _selected;

    public bool HasSelected => Selected is not null;
    public bool CanDelete => CanEdit && Selected?.Id is not null;
    public string SaveText => Selected?.Id is null ? "Add Contact" : "Save Contact";
    public bool HasNoContacts => Contacts.Count == 0;

    /// <summary>What the footer's Save button and Ctrl+S run: <see cref="SaveCommand" /> for a physicist, none (no Save button) for a read-only client.</summary>
    public IRelayCommand? FooterSaveCommand => CanEdit ? SaveCommand : null;

    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _role;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _email;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private bool _isPrimary;

    // Who gets which notice (SWS.14): the report letter, follow-up notices and billing letters go to the contacts ticked here.
    [ObservableProperty] private bool _receivesReports;
    [ObservableProperty] private bool _receivesFollowUps;
    [ObservableProperty] private bool _receivesBilling;

    /// <summary>Messages by email (MSG.20): the practice's messages to this site go to the contact by email, and a reply comes back in.</summary>
    [ObservableProperty] private bool _receivesMessages;

    /// <summary>The usual roles at a site, offered in the Role box (SWS.14); any other text is kept as typed.</summary>
    public IReadOnlyList<string> RoleSuggestions => ContactNotices.StandardRoles;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _nameError;
    [ObservableProperty] private string? _phoneError;
    [ObservableProperty] private string? _emailError;

    partial void OnNameChanged(string? value) => NameError = null;
    partial void OnPhoneChanged(string? value) => PhoneError = null;
    partial void OnEmailChanged(string? value) => EmailError = null;

    partial void OnSelectedChanged(SiteContact? value)
    {
        ValidationMessage = null;
        NameError = PhoneError = EmailError = null;
        Name = value?.Name;
        Role = value?.Role;
        Phone = value?.Phone;
        Email = value?.Email;
        Notes = value?.Notes;
        IsPrimary = value?.IsPrimary ?? false;
        ReceivesReports = value is not null && ContactNotices.Receives(value, ContactNotices.Reports);
        ReceivesFollowUps = value is not null && ContactNotices.Receives(value, ContactNotices.FollowUps);
        ReceivesBilling = value is not null && ContactNotices.Receives(value, ContactNotices.Billing);
        ReceivesMessages = value is not null && ContactNotices.Receives(value, ContactNotices.Messages);
    }

    private void Reload()
    {
        // A dialog has no banner: a failed read is logged and shown as the dialog's message; the rows stay as they were.
        List<SiteContact>? contacts = null;
        if (Attempt(() => contacts = SiteContacts.ForSite(Site.SiteID ?? 0), "Could not load the contacts.") is { } failure)
            ValidationMessage = failure;
        else
            Contacts.ReplaceAll(contacts!);

        OnPropertyChanged(nameof(HasNoContacts));
    }

    /// <summary>Starts a new contact (the first contact of a site is made primary).</summary>
    [RelayCommand]
    private void New()
    {
        if (!CanEdit) return;
        Selected = new SiteContact { SiteId = Site.SiteID ?? 0, IsPrimary = Contacts.Count == 0 };
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void Save()
    {
        if (!CanEdit || Selected is null) return;
        NameError = PhoneError = EmailError = null;
        var contact = new SiteContact
        {
            Id = Selected.Id, SiteId = Site.SiteID ?? 0, Name = Name?.Trim() ?? string.Empty, Role = Role, Phone = Phone, Email = Email?.Trim(),
            Notes = Notes, IsPrimary = IsPrimary,
            Receives = ContactNotices.Join(ReceivesReports, ReceivesFollowUps, ReceivesBilling, ReceivesMessages)
        };
        if (SiteContacts.Problem(contact) is { } problem)
        {
            ValidationMessage = problem;
            // The field the problem is about, in SiteContacts.Problem's order (name, email, phone).
            if (SiteContacts.Problem(new SiteContact { Name = contact.Name }) is not null) NameError = problem;
            else if (SiteContacts.Problem(new SiteContact { Name = contact.Name, Email = contact.Email }) is not null) EmailError = problem;
            else PhoneError = problem;
            return;
        }

        var id = 0;
        ValidationMessage = Attempt(() => id = SiteContacts.Save(contact), "Could not save the contact.");
        if (ValidationMessage is not null) return;

        Changed = true;
        if (SheetClose is { } close)
        {
            close(true);
            return;
        }

        Reload();
        Selected = Contacts.FirstOrDefault(c => c.Id == id);
        ValidationMessage = null;
    }

    /// <summary>The confirmation (Delete) opens in this host, over the contacts dialog.</summary>
    public DialogManager InnerDialog { get; } = new();

    /// <summary>Asks first, like the other deletes on the site pages; <see cref="DeleteSelected" /> does the delete.</summary>
    [RelayCommand]
    private void Delete()
    {
        if (!CanDelete || Selected is not { Id: not null } contact) return;
        var name = string.IsNullOrWhiteSpace(contact.Name) ? "this contact" : $"the contact \"{contact.Name}\"";
        InnerDialog.CreateDialog($"Delete {name}?", "It is removed from this site's points of contact. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    InnerDialog.Close(true);
                    DeleteSelected();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => InnerDialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Deletes the selected contact (after the confirmation).</summary>
    public void DeleteSelected()
    {
        if (!CanDelete || Selected?.Id is not { } id) return;
        ValidationMessage = Attempt(() => SiteContacts.Delete(id), "Could not delete the contact.");
        if (ValidationMessage is not null) return;

        Changed = true;
        Reload();
        Selected = Contacts.FirstOrDefault();
    }

    [RelayCommand]
    private void Close()
    {
        if (SheetClose is { } close) close(Changed);
        else _dialog.Close(this, new CloseDialogOptions { Success = Changed });
    }

    /// <summary>
    /// Set when one contact is shown in the Site Workspace's side sheet (SWS-01) instead of the contacts dialog: Save and Close close
    /// the sheet (true after a save).
    /// </summary>
    public Action<bool>? SheetClose { get; set; }
}

/// <summary>
/// Today's site visit plan, behind the survey (SWS-04; the Site Visit dialog is gone): every unit at the site that is overdue,
/// never tested, or due within 30 days, most urgent first (Choose units' Export Plan and test equipment warnings). The visit
/// report puts every test completed at the site that day into one PDF. Sign All, Mark Reports Sent and Email Reports act on the
/// tests completed that day (<c>SiteVisitViewModel.Signing.cs</c>); the travel is the finish step's (<c>.Travel.cs</c>).
/// </summary>
public partial class SiteVisitViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<Units> _startTest;
    private readonly Action? _changed;

    /// <param name="dialog">The page's dialog manager, which shows this dialog.</param>
    /// <param name="site">The site visited.</param>
    /// <param name="startTest">Starts a unit's test (after this dialog has closed).</param>
    /// <param name="day">The visit day; null: today.</param>
    /// <param name="changed">Called after Sign All or Mark Reports Sent changed a test session (the page re-reads its tests).</param>
    public SiteVisitViewModel(DialogManager dialog, Sites site, Action<Units> startTest, DateTime? day = null, Action? changed = null)
    {
        _dialog = dialog;
        _startTest = startTest;
        _changed = changed;
        Site = site;
        Day = (day ?? DateTime.Today).Date;
        _sentDate = Day;
        InnerDialog.Register<Olympus_2.Views.SignTestView, SignTestViewModel>();
        InnerDialog.Register<Olympus_2.Views.SignCheckView, SignCheckViewModel>();
        InnerDialog.Register<Olympus_2.Views.ReportEmailView, ReportEmailViewModel>();
        Reload();
        LoadTravel();
    }

    public Sites Site { get; }
    public DateTime Day { get; }
    public string Title => $"Site Visit · {Site.Name}";
    public string DayText => Day.ToString("D", System.Globalization.CultureInfo.CurrentCulture);

    public BulkObservableCollection<VisitItem> Items { get; } = new();
    /// <summary>The tests completed at the site on the visit day, with their signature and report state.</summary>
    public BulkObservableCollection<VisitSessionRow> DoneToday { get; } = new();

    public bool HasItems => Items.Count > 0;
    public bool HasDoneToday => DoneToday.Count > 0;
    public string Summary => Items.Count switch
    {
        0 => $"Nothing is due at this site in the next {TestSchedule.DueSoonDays} days.",
        1 => "1 unit to test",
        var n => $"{n} units to test"
    } + (DoneToday.Count > 0 ? $" · {DoneToday.Count} completed today" : "");

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);

    public void Reload()
    {
        // A dialog has no banner: a failed read is logged and shown as the dialog's message; the rows stay as they were.
        IReadOnlyList<VisitItem> plan = Array.Empty<VisitItem>();
        var done = new List<VisitSessionRow>();
        var warnings = new List<string>();
        var failure = Attempt(() =>
        {
            plan = SiteVisit.Plan(Site.SiteID ?? 0, Day);
            warnings = ReadEquipmentWarnings(plan);
            var completed = SiteVisitReport.CompletedOn(Site.SiteID ?? 0, Day);
            var deliveries = completed.Count > 0 ? ReportDeliveries.All() : new Dictionary<int, ReportDelivery>();
            foreach (var (unit, session) in completed)
                done.Add(new VisitSessionRow(unit, session, deliveries.GetValueOrDefault(session.Id ?? 0), CanEdit));
        }, "Could not plan the visit.");
        if (failure is not null) Message = failure;
        else
        {
            Items.ReplaceAll(plan);
            DoneToday.ReplaceAll(done);
            EquipmentWarnings.ReplaceAll(warnings);
        }

        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(HasDoneToday));
        OnPropertyChanged(nameof(HasEquipmentWarnings));
        OnPropertyChanged(nameof(EquipmentWarningText));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(CanSignAll));
        OnPropertyChanged(nameof(SignAllTip));
        OnPropertyChanged(nameof(CanMarkReportsSent));
        OnPropertyChanged(nameof(CanEmailReports));
    }

    [RelayCommand]
    private void StartTest(VisitItem? item)
    {
        if (item is null) return;
        _dialog.Close(this);
        // The testing dialog opens once this one has closed.
        Dispatcher.UIThread.Post(() => _startTest(item.Unit), DispatcherPriority.Background);
    }

    [RelayCommand]
    private async Task ExportPlan(Control? anchor)
    {
        // Only a failure sets Message here: a success sets it inside the action.
        if (await AttemptAsync(async () =>
            {
                var saved = await ExportService.SaveAsync(anchor, "Export visit plan",
                    $"{Olympus_2.Data.GlobalConfig.SafeFileName(Site.Name, "Site")}_visit_{Day.ToIsoDay()}.csv", ExportService.CsvFile,
                    () => Task.FromResult(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(SiteVisit.ToCsv(Items))).ToArray()));
                if (saved is not null) Message = $"Plan saved: {saved}";
            }, "Could not export the plan.") is { } failure)
            Message = failure;
    }

    /// <summary>One PDF with every test completed at the site on the visit day.</summary>
    [RelayCommand]
    private async Task ExportVisitReport(Control? anchor)
    {
        // Only a failure sets Message here: the outcomes of a working export are set inside the action.
        if (await AttemptAsync(async () =>
            {
                var done = SiteVisitReport.CompletedOn(Site.SiteID ?? 0, Day);
                if (done.Count == 0)
                {
                    Message = "No tests have been completed at this site today yet.";
                    return;
                }

                var saved = await ExportService.SaveAsync(anchor, "Export site visit report",
                    VisitReportFileName, ExportService.PdfFile,
                    () => CreateVisitPdfAsync(done));
                if (saved is not null) Message = $"Visit report ({done.Count.Plural("test")}) saved: {saved}";
            }, "Could not create the visit report.") is { } failure)
            Message = failure;
    }

    /// <summary>The site visit PDF: always a client copy, each test on its own stamped template version.</summary>
    internal Task<byte[]> CreateVisitPdfAsync(IReadOnlyList<(Units Unit, TestSession Session)> done) =>
        TestReportService.GenerateCombinedPdfAsync(done.Select(d => (Site, d.Unit, d.Session)).ToList(),
            $"Site visit – {Site.Name} – {DayText}", new RenderOptions(ClientCopy: true), CancellationToken.None);

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
