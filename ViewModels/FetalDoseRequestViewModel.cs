using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Request a Fetal Dose Estimate (B3.08): a client account asks its physicist to estimate the dose to a pregnancy from exams already done:
/// the patient (MRN, name, date of birth), the exam date and exams, the gestational age, how soon, the unit and a note. Only this account and the
/// practice see the patient; the site's other accounts see only that a request is waiting (<see cref="FetalDoseRequests.Ask"/>).
/// </summary>
public sealed partial class FetalDoseRequestViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Func<DateTime> _now;

    public FetalDoseRequestViewModel(DialogManager dialog, IReadOnlyList<ReportSite> sites, int? siteId, Func<DateTime>? now = null, bool? patientDetailsOn = null)
    {
        _dialog = dialog;
        AsksForPatient = patientDetailsOn ?? FetalDoseRequests.PatientDetailsOn;
        _now = now ?? (() => DateTime.Now);
        Sites = sites;
        _site = sites.FirstOrDefault(s => s.Id == siteId) ?? (sites.Count == 1 ? sites[0] : null);
        ExamDate = _now().Date;
    }

    public IReadOnlyList<ReportSite> Sites { get; }

    /// <summary>
    /// The practice takes the patient's MRN, name and birth date with a request (D-NEW-B3G2a, Administration › Practice). Off: the form asks only
    /// for the site's own reference.
    /// </summary>
    public bool AsksForPatient { get; }

    public bool AsksForReference => !AsksForPatient;

    public int MaxReferenceLength => FetalDoseWrites.MaxReferenceLength;
    public bool HasSeveralSites => Sites.Count > 1;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SiteUnits), nameof(SiteName))]
    private ReportSite? _site;

    partial void OnSiteChanged(ReportSite? value) => Unit = null;

    public string SiteName => Site?.Name ?? string.Empty;
    public IReadOnlyList<Units> SiteUnits => Site?.Units ?? [];

    [ObservableProperty] private Units? _unit;
    [ObservableProperty] private string? _patientMrn;
    [ObservableProperty] private string? _reference;
    [ObservableProperty] private string? _patientName;
    [ObservableProperty] private DateTime? _patientBirthDate;
    [ObservableProperty] private DateTime? _examDate;
    [ObservableProperty] private string? _exams;
    [ObservableProperty] private string? _gestationalWeeks;
    [ObservableProperty] private string? _note;

    /// <summary>Routine (within 5 days) or Urgent (the next day).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsUrgent), nameof(DueText))]
    private string _urgency = FetalDoseWrites.Routine;

    public bool IsUrgent { get => Urgency == FetalDoseWrites.Urgent; set => Urgency = value ? FetalDoseWrites.Urgent : FetalDoseWrites.Routine; }

    /// <summary>"Your physicist answers by 2026-12-23."</summary>
    public string DueText => $"Your physicist answers by {FetalDoseRequests.DueDay(Urgency, _now()).ToIsoDay()}.";

    [ObservableProperty] private string? _siteError;
    [ObservableProperty] private string? _mrnError;
    [ObservableProperty] private string? _examsError;
    [ObservableProperty] private string? _dateError;
    [ObservableProperty] private string? _weeksError;
    [ObservableProperty] private string? _validationMessage;

    partial void OnPatientMrnChanged(string? value) => MrnError = null;
    partial void OnReferenceChanged(string? value) => MrnError = null;
    partial void OnExamsChanged(string? value) => ExamsError = null;
    partial void OnExamDateChanged(DateTime? value) => DateError = null;
    partial void OnGestationalWeeksChanged(string? value) => WeeksError = null;

    [RelayCommand]
    private void Send()
    {
        SiteError = MrnError = ExamsError = DateError = WeeksError = ValidationMessage = null;
        if (Site is null) SiteError = "Choose the site.";
        if (AsksForPatient && string.IsNullOrWhiteSpace(PatientMrn)) MrnError = "Enter the patient's MRN.";
        if (AsksForReference && string.IsNullOrWhiteSpace(Reference)) MrnError = "Enter your reference for this patient.";
        if (string.IsNullOrWhiteSpace(Exams)) ExamsError = "Say which exams the patient had.";
        if (ExamDate is null) DateError = "Enter the exam date.";
        double? weeks = null;
        if (!string.IsNullOrWhiteSpace(GestationalWeeks))
        {
            if (double.TryParse(GestationalWeeks, NumberStyles.Float, CultureInfo.CurrentCulture, out var w) && w >= 0 && w <= FetalDoseWrites.MaxWeeks) weeks = w;
            else WeeksError = $"Enter the weeks as a number from 0 to {FetalDoseWrites.MaxWeeks}.";
        }
        ValidationMessage = SiteError ?? MrnError ?? ExamsError ?? DateError ?? WeeksError;
        if (ValidationMessage is not null) return;

        var ask = AsksForPatient
            ? new FetalDoseAsk(Site!.Id, Unit?.id, PatientMrn, PatientName, PatientBirthDate, ExamDate!.Value, Exams!, weeks, Urgency, Note)
            : new FetalDoseAsk(Site!.Id, Unit?.id, null, null, null, ExamDate!.Value, Exams!, weeks, Urgency, Note, Reference);
        ValidationMessage = FetalDoseRequests.Problem(ask, _now(), AsksForPatient) ?? Attempt(() => FetalDoseRequests.Ask(ask, _now()), "Could not send the request.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
