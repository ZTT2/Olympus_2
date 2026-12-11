using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Send to Lab… (TEQ.02): the day the instrument is sent for calibration and the day it is expected back (the lab turnaround on, or two
/// weeks). While it is away it is not offered for kits, bookings or checkouts.
/// </summary>
public sealed partial class SendToLabViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public SendToLabViewModel(DialogManager dialog, TestInstrument instrument)
    {
        _dialog = dialog;
        Instrument = instrument;
        _expectedBack = DateTime.Today.AddDays(instrument.CalibrationLeadDays is > 0 and var lead ? lead : 14);
    }

    public TestInstrument Instrument { get; }
    public string DialogTitle => $"Send {Instrument.Name} to the Lab";
    public string Lead => "While it is at the lab, kits show it as away and it can't be booked or checked out.";

    [ObservableProperty] private DateTime? _sentDate = DateTime.Today;
    [ObservableProperty] private DateTime? _expectedBack;
    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (SentDate is not { } sent)
        {
            ValidationMessage = "Enter the day it was sent.";
            return;
        }

        ValidationMessage = Attempt(() => InstrumentManager.SendToLab(Instrument.Id ?? 0, sent, ExpectedBack), "Could not mark the instrument as sent.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}

/// <summary>
/// Add Log Entry… (TEQ.05, TEQ.06, TEQ.10): a battery change, zero check, leak test or service with its result and next-due date; a
/// cross-check against a second instrument (both readings, percent difference against a tolerance); or a constancy reading against
/// the instrument's reference. The comparison is shown live.
/// </summary>
public sealed partial class InstrumentLogEntryViewModel : ViewModelBase
{
    public const string NotRecorded = "Not recorded";
    public static readonly IReadOnlyList<string> ResultOptions = new[] { NotRecorded, "Pass", "Fail" };

    private readonly DialogManager _dialog;
    private readonly List<TestInstrument> _others;

    public InstrumentLogEntryViewModel(DialogManager dialog, TestInstrument instrument, IReadOnlyList<TestInstrument> others, string? kind = null)
    {
        _dialog = dialog;
        Instrument = instrument;
        _others = others.Where(o => o.Id is not null && o.Id != instrument.Id && !o.IsRetired && !o.IsCheckSource).ToList();
        OtherOptions = _others.Select(o => o.Label).ToArray();
        KindOptions = InstrumentLogEntry.Kinds.Where(k => k != InstrumentLogEntry.Constancy || instrument.ConstancyReference is not null).ToArray();
        _kind = kind is not null && KindOptions.Contains(kind) ? kind : KindOptions[0];
        _other = OtherOptions.FirstOrDefault();
        _unit = instrument.ConstancyUnit ?? instrument.ReadingUnit;
        _toleranceText = (instrument.ConstancyTolerance ?? InstrumentLog.DefaultTolerancePercent).ToString("0.##", CultureInfo.CurrentCulture);
        ApplyKindDefaults();
    }

    public TestInstrument Instrument { get; }
    public string DialogTitle => $"Add Log Entry: {Instrument.Name}";
    public IReadOnlyList<string> KindOptions { get; }
    public IReadOnlyList<string> OtherOptions { get; }
    public IReadOnlyList<string> ResultChoices => ResultOptions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCrossCheck), nameof(IsConstancy), nameof(IsMaintenance), nameof(ComparisonText), nameof(ReferenceText))]
    private string _kind;

    partial void OnKindChanged(string value) => ApplyKindDefaults();

    public bool IsCrossCheck => Kind == InstrumentLogEntry.CrossCheck;
    public bool IsConstancy => Kind == InstrumentLogEntry.Constancy;
    public bool IsMaintenance => !IsCrossCheck && !IsConstancy;

    [ObservableProperty] private DateTime? _entryDate = DateTime.Today;
    [ObservableProperty] private string _result = NotRecorded;
    [ObservableProperty] private DateTime? _nextDue;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ComparisonText))] private string? _other;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ComparisonText))] private string? _readingText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ComparisonText))] private string? _otherReadingText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ComparisonText))] private string? _unit;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ComparisonText))] private string _toleranceText;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>A leak test is next due in six months; other kinds start without a next-due date.</summary>
    private void ApplyKindDefaults()
    {
        NextDue = Kind == InstrumentLogEntry.LeakTest ? (EntryDate ?? DateTime.Today).AddMonths(6) : null;
        if (IsConstancy)
        {
            Unit = Instrument.ConstancyUnit;
            ToleranceText = (Instrument.ConstancyTolerance ?? InstrumentLog.DefaultTolerancePercent).ToString("0.##", CultureInfo.CurrentCulture);
        }
    }

    /// <summary>"Reference 100 nC (± 2 %)" for a constancy reading.</summary>
    public string? ReferenceText => IsConstancy && Instrument.ConstancyReference is { } r
        ? $"Reference {TestInstrument.FormatNumber(r)} {Instrument.ConstancyUnit}".TrimEnd() + $" (± {ToleranceText} %)"
        : null;

    private double? Reference => IsConstancy ? Instrument.ConstancyReference : Number(OtherReadingText);

    /// <summary>"+2.0 % · Pass (± 5 %)", or what is missing.</summary>
    public string ComparisonText
    {
        get
        {
            if (IsMaintenance) return string.Empty;
            if (Number(ReadingText) is not { } reading || Reference is not { } reference || reference == 0) return "Enter the readings to compare them.";
            var tolerance = Number(ToleranceText) ?? InstrumentLog.DefaultTolerancePercent;
            var pass = InstrumentLog.Evaluate(reading, reference, tolerance) == true;
            return $"{CheckSourceConstancy.FormatPercent((reading - reference) / reference * 100)} · {(pass ? "Pass" : "Fail")} (± {tolerance.ToString("0.##", CultureInfo.CurrentCulture)} %)";
        }
    }

    private static double? Number(string? text) =>
        !string.IsNullOrWhiteSpace(text) && InstrumentEditorViewModel.TryParseNumber(text, out var v) ? v : null;

    public InstrumentLogEntry? Stored { get; private set; }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (EntryDate is not { } day)
        {
            ValidationMessage = "Enter the date.";
            return;
        }

        var other = IsCrossCheck ? _others.FirstOrDefault(o => o.Label == Other) : null;
        var entry = new InstrumentLogEntry
        {
            InstrumentId = Instrument.Id ?? 0, Kind = Kind, EntryDate = day.Date, NextDue = NextDue?.Date, Notes = Notes,
            Reading = Number(ReadingText), ReferenceReading = IsMaintenance ? null : Reference,
            Unit = Unit, OtherInstrumentId = other?.Id, OtherInstrumentName = other?.Label,
            TolerancePercent = IsMaintenance ? null : Number(ToleranceText),
            Passed = IsMaintenance ? Result switch { "Pass" => true, "Fail" => false, _ => null } : null
        };
        InstrumentLogEntry? stored = null;
        ValidationMessage = Attempt(() => stored = InstrumentLog.Record(entry), "Could not record the entry.");
        if (ValidationMessage is not null) return;
        Stored = stored;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}

/// <summary>An instrument on the shipment list's checklist (ticked when it goes in this shipment).</summary>
public sealed partial class ShipmentChoice(TestInstrument instrument, bool isSelected) : ObservableObject
{
    public TestInstrument Instrument { get; } = instrument;
    public string Name => Instrument.Label;

    /// <summary>"Calibration due in 12 days · Cert 1234".</summary>
    public string Detail => string.Join(" · ", new[]
    {
        Instrument.StatusText, string.IsNullOrWhiteSpace(Instrument.CertificateNumber) ? null : $"Cert {Instrument.CertificateNumber}"
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    [ObservableProperty] private bool _isSelected = isSelected;
}

/// <summary>
/// Shipment List… (TEQ.15): tick the instruments going to the lab (those due soon or expired are ticked), name the lab and an RMA or
/// reference number, and save one PDF (or CSV) for the box. Mark Sent sets them at the lab with the expected return.
/// </summary>
public sealed partial class ShipmentListViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public ShipmentListViewModel(DialogManager dialog, IEnumerable<TestInstrument> instruments, DateTime today)
    {
        _dialog = dialog;
        var list = instruments.Where(i => !i.IsRetired && !i.IsAtLab && i.Id is not null)
            .OrderBy(i => i.CalibrationDue ?? DateTime.MaxValue).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Choices = list.Select(i => new ShipmentChoice(i, i.StateOn(today) is CalibrationState.Expired or CalibrationState.DueSoon)).ToList();
        foreach (var c in Choices) c.PropertyChanged += (_, _) => OnPropertyChanged(nameof(SelectedCountText));
        _laboratory = Choices.Where(c => c.IsSelected).Select(c => c.Instrument.CalibratedBy).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l));
        var lead = Choices.Where(c => c.IsSelected).Select(c => c.Instrument.CalibrationLeadDays ?? 0).DefaultIfEmpty(0).Max();
        _expectedBack = today.AddDays(lead > 0 ? lead : 21);
    }

    public string DialogTitle => "Calibration Shipment List";
    public string Lead => "Tick the instruments going to the lab: those due soon or expired are ticked. The list carries each serial number and last certificate.";

    public IReadOnlyList<ShipmentChoice> Choices { get; }
    public bool HasChoices => Choices.Count > 0;

    public string SelectedCountText => $"{Choices.Count(c => c.IsSelected).Plural("instrument")} ticked";

    [ObservableProperty] private string? _laboratory;
    [ObservableProperty] private string? _reference;
    [ObservableProperty] private string? _notes;

    /// <summary>Mark the ticked instruments as sent to the lab today, expected back on <see cref="ExpectedBack"/>.</summary>
    [ObservableProperty] private bool _markSent = true;

    [ObservableProperty] private DateTime? _expectedBack;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>How many instruments were marked sent (for the page's toast).</summary>
    public int MarkedSent { get; private set; }

    public ShipmentSheetData Sheet(DateTime day) => new(Laboratory.NullIfBlank(), Reference.NullIfBlank(), day,
        Choices.Where(c => c.IsSelected).Select(c => ShipmentLine.Of(c.Instrument)).ToList(), Notes.NullIfBlank());

    [RelayCommand]
    private Task SavePdf(Control? anchor) => Export(anchor, pdf: true);

    [RelayCommand]
    private Task SaveCsv(Control? anchor) => Export(anchor, pdf: false);

    private async Task Export(Control? anchor, bool pdf)
    {
        ValidationMessage = null;
        if (!Choices.Any(c => c.IsSelected))
        {
            ValidationMessage = "Tick at least one instrument.";
            return;
        }

        var day = DateTime.Today;
        var sheet = Sheet(day);
        string? saved = null;
        if (await AttemptAsync(async () =>
            {
                var name = CalibrationShipmentSheet.FileName(sheet.Laboratory, day);
                saved = pdf
                    ? await ExportService.SaveAsync(anchor, "Save the shipment list", name, ExportService.PdfFile,
                        () => Task.Run(() => CalibrationShipmentSheet.GeneratePdf(sheet with { Letterhead = PracticeBrandManager.LoadLetterhead() })))
                    : await ExportService.SaveAsync(anchor, "Save the shipment list", System.IO.Path.ChangeExtension(name, ".csv"), ExportService.CsvFile,
                        () => Task.FromResult(System.Text.Encoding.UTF8.GetBytes(CalibrationShipmentSheet.Csv(sheet))));
            }, "Could not save the shipment list.") is { } error)
        {
            ValidationMessage = error;
            return;
        }

        if (saved is null) return;   // the picker was cancelled
        if (MarkSent)
        {
            var ids = Choices.Where(c => c.IsSelected).Select(c => c.Instrument.Id!.Value).ToList();
            ValidationMessage = Attempt(() =>
            {
                foreach (var id in ids) InstrumentManager.SendToLab(id, day, ExpectedBack);
            }, "The list was saved, but not every instrument could be marked as sent.");
            MarkedSent = ids.Count;
            if (ValidationMessage is not null) return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}

/// <summary>One nuclide row of Source Inventory with its pill tone.</summary>
public sealed record NuclideInventoryItem(NuclideInventoryRow Row)
{
    public string Nuclide => Row.Nuclide;
    public string Text => Row.Text;
    public string Tone => Row.IsOverLimit ? Controls.StatusBadgeCell.Bad : Row.IsNearLimit ? Controls.StatusBadgeCell.Warn : Controls.StatusBadgeCell.Ok;
    public string ToneText => Row.IsOverLimit ? "Over limit" : Row.IsNearLimit ? "Near limit" : Row.LimitMBq is null ? "No limit" : "Within limit";
}

/// <summary>
/// Source Inventory… (TEQ.13): the check sources' decay-corrected activity per nuclide against the licence limit, and when each
/// source falls below its exempt activity (disposal). Licence limits are set here, one per nuclide.
/// </summary>
public sealed partial class SourceInventoryViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly List<TestInstrument> _sources;

    public SourceInventoryViewModel(DialogManager dialog, IEnumerable<TestInstrument> instruments, bool canEdit, DateTime today)
    {
        _dialog = dialog;
        Today = today.Date;
        CanEdit = canEdit;
        _sources = instruments.Where(i => i.IsCheckSource && !i.IsRetired).ToList();
        NuclideOptions = _sources.Select(s => s.Nuclide).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n).ToArray();
        _limitNuclide = NuclideOptions.FirstOrDefault();
        Disposal = SourceInventory.Disposal(_sources, Today);
        Load();
    }

    public DateTime Today { get; }
    public bool CanEdit { get; }
    public string DialogTitle => "Source Inventory";
    public string Lead => $"Check sources in use, decay-corrected to {Today.ToIsoDay()}: the total per nuclide against the licence limit, and when each falls below its exempt activity.";

    public BulkObservableCollection<NuclideInventoryItem> Totals { get; } = new();
    public IReadOnlyList<SourceDisposalRow> Disposal { get; }
    public bool HasSources => _sources.Count > 0;
    public IReadOnlyList<string> NuclideOptions { get; }
    public IReadOnlyList<string> ActivityUnitOptions => ActivityUnits.All;

    [ObservableProperty] private string? _limitNuclide;
    [ObservableProperty] private string? _limitText;
    [ObservableProperty] private string _limitUnit = ActivityUnits.MicroCurie;
    [ObservableProperty] private string? _validationMessage;

    private void Load()
    {
        var limits = new List<SourceLicenceLimit>();
        ValidationMessage = Attempt(() => limits = SourceLicenceLimits.GetAll(), "Could not read the licence limits.");
        Totals.ReplaceAll(SourceInventory.Totals(_sources, limits, Today).Select(r => new NuclideInventoryItem(r)).ToList());
    }

    /// <summary>Set Limit: the licence limit of the chosen nuclide (an empty limit removes it).</summary>
    [RelayCommand]
    private void SetLimit()
    {
        ValidationMessage = null;
        if (!CanEdit || string.IsNullOrWhiteSpace(LimitNuclide)) return;
        double? limit = null;
        if (!string.IsNullOrWhiteSpace(LimitText))
        {
            if (!InstrumentEditorViewModel.TryParseNumber(LimitText, out var v) || v <= 0)
            {
                ValidationMessage = "Enter the licence limit as a number greater than zero (or leave it empty to remove it).";
                return;
            }

            limit = v;
        }

        ValidationMessage = Attempt(() => SourceLicenceLimits.Set(LimitNuclide, limit, LimitUnit), "Could not save the licence limit.");
        if (ValidationMessage is null) Load();
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
