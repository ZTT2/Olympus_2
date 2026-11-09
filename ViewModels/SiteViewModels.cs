using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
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
    private SiteContact? _selected;

    public bool HasSelected => Selected is not null;
    public bool CanDelete => CanEdit && Selected?.Id is not null;
    public string SaveText => Selected?.Id is null ? "Add Contact" : "Save Contact";
    public bool HasNoContacts => Contacts.Count == 0;

    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _role;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _email;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private bool _isPrimary;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    partial void OnSelectedChanged(SiteContact? value)
    {
        ValidationMessage = null;
        Name = value?.Name;
        Role = value?.Role;
        Phone = value?.Phone;
        Email = value?.Email;
        Notes = value?.Notes;
        IsPrimary = value?.IsPrimary ?? false;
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

    [RelayCommand]
    private void Save()
    {
        if (!CanEdit || Selected is null) return;
        var contact = new SiteContact
        {
            Id = Selected.Id, SiteId = Site.SiteID ?? 0, Name = Name?.Trim() ?? string.Empty, Role = Role, Phone = Phone, Email = Email?.Trim(),
            Notes = Notes, IsPrimary = IsPrimary
        };
        if (SiteContacts.Problem(contact) is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        var id = 0;
        ValidationMessage = Attempt(() => id = SiteContacts.Save(contact), "Could not save the contact.");
        if (ValidationMessage is not null) return;

        Changed = true;
        Reload();
        Selected = Contacts.FirstOrDefault(c => c.Id == id);
        ValidationMessage = null;
    }

    [RelayCommand]
    private void Delete()
    {
        if (!CanDelete || Selected?.Id is not { } id) return;
        ValidationMessage = Attempt(() => SiteContacts.Delete(id), "Could not delete the contact.");
        if (ValidationMessage is not null) return;

        Changed = true;
        Reload();
        Selected = Contacts.FirstOrDefault();
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this, new CloseDialogOptions { Success = Changed });
}

/// <summary>
/// Today's site visit: every unit at the site that is overdue, never tested, or due within 30 days, most urgent first.
/// Start testing a unit from here; when its test is completed the plan comes back with the units still to do. The
/// visit report puts every test completed at the site that day into one PDF.
/// </summary>
public partial class SiteVisitViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<Units> _startTest;

    public SiteVisitViewModel(DialogManager dialog, Sites site, Action<Units> startTest, DateTime? day = null)
    {
        _dialog = dialog;
        _startTest = startTest;
        Site = site;
        Day = (day ?? DateTime.Today).Date;
        Reload();
    }

    public Sites Site { get; }
    public DateTime Day { get; }
    public string Title => $"Site Visit · {Site.Name}";
    public string DayText => Day.ToString("D", System.Globalization.CultureInfo.CurrentCulture);

    public BulkObservableCollection<VisitItem> Items { get; } = new();
    public BulkObservableCollection<string> DoneToday { get; } = new();

    public bool HasItems => Items.Count > 0;
    public bool HasNoItems => Items.Count == 0;
    public bool HasDoneToday => DoneToday.Count > 0;
    public string Summary => Items.Count switch
    {
        0 => "Nothing is due at this site in the next 30 days.",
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
        var done = new List<string>();
        var failure = Attempt(() =>
        {
            plan = SiteVisit.Plan(Site.SiteID ?? 0, Day);
            foreach (var (unit, session) in SiteVisitReport.CompletedOn(Site.SiteID ?? 0, Day))
                done.Add($"{ExportService.UnitLabel(unit)} · {unit.Modality} · {session.OverallResult}");
        }, "Could not plan the visit.");
        if (failure is not null) Message = failure;
        else
        {
            Items.ReplaceAll(plan);
            DoneToday.ReplaceAll(done);
        }

        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(HasNoItems));
        OnPropertyChanged(nameof(HasDoneToday));
        OnPropertyChanged(nameof(Summary));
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
        try
        {
            var saved = await ExportService.SaveAsync(anchor, "Export visit plan",
                $"{Olympus_2.Data.GlobalConfig.SafeFileName(Site.Name, "Site")}_visit_{Day.ToIsoDay()}.csv", ExportService.CsvFile,
                () => Task.FromResult(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(SiteVisit.ToCsv(Items))).ToArray()));
            if (saved is not null) Message = $"Plan saved: {saved}";
        }
        catch (Exception e)
        {
            // Async, so it can't go through Attempt: same logging and message rules.
            const string fallback = "Could not export the plan.";
            LogService.Error($"{nameof(SiteVisitViewModel)}: {fallback}", e);
            Message = UserMessages.For(e, fallback);
        }
    }

    /// <summary>One PDF with every test completed at the site on the visit day.</summary>
    [RelayCommand]
    private async Task ExportVisitReport(Control? anchor)
    {
        try
        {
            var done = SiteVisitReport.CompletedOn(Site.SiteID ?? 0, Day);
            if (done.Count == 0)
            {
                Message = "No tests have been completed at this site today yet.";
                return;
            }

            var reports = done.Select(d => new TestReportData(Site, d.Unit, d.Session, TestProtocolService.For(d.Session.UnitType))).ToList();
            var saved = await ExportService.SaveAsync(anchor, "Export site visit report",
                $"{Olympus_2.Data.GlobalConfig.SafeFileName(Site.Name, "Site")}_site visit_{Day.ToIsoDay()}.pdf", ExportService.PdfFile,
                async () =>
                {
                    var withImages = new List<TestReportData>();
                    foreach (var r in reports) withImages.Add(await ReportImages.AttachAsync(r));
                    return await Task.Run(() =>
                    {
                        var letterhead = PracticeBrandManager.LoadLetterhead();
                        return TestReportService.GenerateCombinedPdf(withImages.Select(r => r with { Letterhead = letterhead }).ToList(), $"Site visit – {Site.Name} – {DayText}");
                    });
                });
            if (saved is not null) Message = $"Visit report ({reports.Count} test{(reports.Count == 1 ? "" : "s")}) saved: {saved}";
        }
        catch (Exception e)
        {
            const string fallback = "Could not create the visit report.";
            LogService.Error($"{nameof(SiteVisitViewModel)}: {fallback}", e);
            Message = UserMessages.For(e, fallback);
        }
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
