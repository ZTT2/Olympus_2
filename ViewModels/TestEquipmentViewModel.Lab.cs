using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

// Test Equipment ideas wave 2: the calibration lab round trip (TEQ.01 send-out day, TEQ.02 Send to Lab / Mark Returned, TEQ.15 the
// shipment list), the certificate's factors (TEQ.03, TEQ.09 key facts, TEQ.04 the factor trend), the instrument log (TEQ.05
// cross-checks, TEQ.06 constancy, TEQ.10 maintenance), pairing (TEQ.08), calibration costs (TEQ.11), Who is free (TEQ.12), Source
// Inventory (TEQ.13) and Photos and files (TEQ.17).
public partial class TestEquipmentViewModel
{
    private LazyTab<List<InstrumentLogEntry>> _logTab = null!;

    /// <summary>Photos and files of the selected instrument (shared block 1, TEQ.17).</summary>
    public RecordAttachmentListViewModel Files { get; private set; } = null!;

    private void InitLabTabs()
    {
        _logTab = new LazyTab<List<InstrumentLogEntry>>(Loading, "the instrument log",
            () => _detailInstrument is { Id: { } id } ? InstrumentLog.Of(id) : new List<InstrumentLogEntry>(),
            ApplyLog);
        Files = new RecordAttachmentListViewModel("TestInstruments", () => CanEdit) { Dialog = Dialog };
    }

    public LazyTab<List<InstrumentLogEntry>> LogTabState => _logTab;

    private void ClearLabDetail()
    {
        LogEntries.Clear();
        _logEntries = new List<InstrumentLogEntry>();
        ApplyLog(new List<InstrumentLogEntry>());
        FactorTrend = null;
        foreach (var name in new[]
                 {
                     nameof(SelectedSendOutText), nameof(SelectedLabText), nameof(SelectedIsAtLab), nameof(ShowsSendToLab), nameof(ShowsMarkReturned),
                     nameof(SelectedPairText), nameof(SelectedCorrectionsText), nameof(SelectedRangeText), nameof(SelectedUncertaintyText), nameof(HasCorrections),
                     nameof(SelectedConstancyText)
                 })
            OnPropertyChanged(name);
    }

    // ------------------------------------------------------------------ key facts (TEQ.01, 02, 03, 08, 09)

    /// <summary>"Due 2027-03-01. Send out by 2027-02-08." when the instrument has a lab turnaround; else null.</summary>
    public string? SelectedSendOutText => Selected is { IsRetired: false, IsAtLab: false } i ? i.SendOutText : null;

    public bool SelectedIsAtLab => Selected?.IsAtLab == true;

    /// <summary>"Sent 2026-12-01, back 2026-12-22", or null.</summary>
    public string? SelectedLabText => Selected?.IsAtLab == true ? Selected.LabDetailText : null;

    /// <summary>"Calibrated together with Chamber 2 (SN 123)", or null.</summary>
    public string? SelectedPairText => Selected?.PairedInstrumentId is { } partner
        ? "Calibrated together with " + (Items.FirstOrDefault(i => i.Id == partner)?.Label ?? "a deleted instrument")
        : null;

    public bool HasCorrections => Selected is { } i && (CalibrationUncertainty.Of(i).HasAny || InstrumentCorrectionFactors.Of(i).HasAny || CalibratedRange.Of(i).HasAny);

    /// <summary>The certificate's factors: "Ncal 4.83E+07 Gy/C · 20 °C, 101.325 kPa · kQ at 3 voltages".</summary>
    public string? SelectedCorrectionsText => Selected is { } i && InstrumentCorrectionFactors.Of(i) is { HasAny: true } f ? f.Summary : null;

    /// <summary>"Uncertainty ± kVp 1.5 %, mGy 5 % (k=2)" (Q40), or null.</summary>
    public string? SelectedUncertaintyText => Selected is { } i && CalibrationUncertainty.Of(i) is { HasAny: true } u ? "Uncertainty ± " + u.Summary : null;

    /// <summary>The calibrated range, one line each ("70 to 120 kVp", "0.1 to 50 mGy/s", "RQR 5 to RQR 9").</summary>
    public string? SelectedRangeText => Selected is { } i && CalibratedRange.Of(i) is { HasAny: true } r ? string.Join("\n", r.Lines) : null;

    /// <summary>"Reference 100 nC ± 5 %" for a meter or chamber with a constancy reference.</summary>
    public string? SelectedConstancyText => Selected is { IsCheckSource: false, ConstancyReference: { } reference } i
        ? $"Reference {TestInstrument.FormatNumber(reference)} {i.ConstancyUnit}".TrimEnd() +
          $" ± {(i.ConstancyTolerance ?? InstrumentLog.DefaultTolerancePercent).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture)} %"
        : null;

    // ------------------------------------------------------------------ Send to Lab / Mark Returned (TEQ.02)

    public bool ShowsSendToLab => CanEdit && Selected is { IsRetired: false, IsAtLab: false };
    public bool ShowsMarkReturned => CanEdit && Selected?.IsAtLab == true;

    [RelayCommand]
    private void SendToLab()
    {
        if (!ShowsSendToLab || Selected is not { } instrument) return;
        Dialog.CreateDialog(new SendToLabViewModel(Dialog, instrument))
            .WithSuccessCallback(_ =>
            {
                Refresh();
                NotifyUser("Test equipment", $"{instrument.Name} is at the lab");
            })
            .Show();
    }

    /// <summary>Mark Returned: back from the lab without a new calibration (Record Calibration offers "Back from the lab" too).</summary>
    [RelayCommand]
    private void MarkReturned()
    {
        if (!ShowsMarkReturned || Selected is not { Id: { } id } instrument) return;
        if (Try("Test equipment", () => InstrumentManager.MarkReturned(id), $"{instrument.Name} is back from the lab", "Could not mark the instrument returned."))
            Refresh();
    }

    // ------------------------------------------------------------------ the factor trend (TEQ.04)

    /// <summary>The calibration factor over the recorded calibrations (two or more), else null.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasFactorTrend), nameof(FactorTrendTone))]
    private CalibrationFactorTrend? _factorTrend;

    public bool HasFactorTrend => FactorTrend?.HasTrend == true;

    /// <summary>The change pill: Warn over 2 %, else Ok.</summary>
    public string FactorTrendTone => FactorTrend?.IsFlagged == true ? Controls.StatusBadgeCell.Warn : Controls.StatusBadgeCell.Ok;

    private void ShowFactorTrend() => FactorTrend = InstrumentCalibrations.FactorTrend(CalibrationHistory);

    // ------------------------------------------------------------------ the log (TEQ.05, TEQ.06, TEQ.10)

    private List<InstrumentLogEntry> _logEntries = new();

    /// <summary>The selected instrument's log, newest first, as seen from it.</summary>
    public BulkObservableCollection<InstrumentLogRow> LogEntries { get; } = new();

    public bool HasLogEntries => LogEntries.Count > 0;

    /// <summary>"Leak test due 2027-06-01 · Battery change overdue since …", or null.</summary>
    [ObservableProperty] private string? _logDueText;

    [ObservableProperty] private bool _logDueOverdue;

    /// <summary>The constancy readings' percent differences, oldest first (the Log tab's sparkline, TEQ.06).</summary>
    [ObservableProperty] private IReadOnlyList<double>? _constancyTrend;

    public bool HasConstancyTrend => ConstancyTrend is { Count: >= 2 };

    partial void OnConstancyTrendChanged(IReadOnlyList<double>? value) => OnPropertyChanged(nameof(HasConstancyTrend));

    private void ApplyLog(List<InstrumentLogEntry> entries)
    {
        _logEntries = entries;
        var id = _detailInstrument?.Id ?? 0;
        LogEntries.ReplaceAll(entries.OrderByDescending(e => e.EntryDate).ThenByDescending(e => e.Id)
            .Select(e => new InstrumentLogRow(e, e.SummaryFor(id), e.InstrumentId == id)).ToList());
        var due = InstrumentLog.DueDates(entries, id, DateTime.Today);
        LogDueText = due.Count == 0 ? null : string.Join(" · ", due.Select(d => d.Text));
        LogDueOverdue = due.Any(d => d.IsOverdue);
        ConstancyTrend = InstrumentLog.ConstancyTrend(entries, id);
        OnPropertyChanged(nameof(HasLogEntries));
    }

    /// <summary>Add Log Entry…: maintenance, a cross-check or a constancy reading of the selected instrument.</summary>
    [RelayCommand]
    private void AddLogEntry()
    {
        if (!CanEdit || Selected is not { Id: not null } instrument) return;
        Dialog.CreateDialog(new InstrumentLogEntryViewModel(Dialog, instrument, Items.ToList()))
            .WithSuccessCallback(_ =>
            {
                DetailTabIndex = LogTab;
                ReloadLog();
                NotifyUser("Test equipment", "Log entry recorded");
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteLogEntry(InstrumentLogRow? row)
    {
        if (!CanEdit || row?.Entry.Id is not { } id || !row.IsOwn) return;
        Dialog.CreateDialog("Delete this log entry?", row.Text)
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    if (Try("Test equipment", () => InstrumentLog.Delete(id), "Log entry deleted", "Could not delete the log entry."))
                        _ = _logTab.ReloadAsync();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    // ------------------------------------------------------------------ Photos and files (TEQ.17)

    private void ReloadLog() => _ = _logTab.ReloadAsync();

    private void ShowFiles() => _ = Files.ShowAsync(Selected?.Id);

    // ------------------------------------------------------------------ page actions: costs (TEQ.11), shipment (TEQ.15), sources (TEQ.13)

    /// <summary>
    /// Export Calibration Costs…: each calibration's cost and days at the lab as CSV. The parameter is "this" (this year), "last"
    /// (last year) or "all".
    /// </summary>
    [RelayCommand]
    private Task ExportCalibrationCosts(string? which)
    {
        int? year = which switch { "this" => DateTime.Today.Year, "last" => DateTime.Today.Year - 1, _ => null };
        var instruments = Items.Where(i => i.Id is not null).ToDictionary(i => i.Id!.Value);
        return TryAsync("Test equipment", async () =>
        {
            var name = $"Calibration costs {(year?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "all years")}.csv";
            var saved = await ExportService.SaveAsync(null, "Export calibration costs", name, ExportService.CsvFile,
                () => Task.Run(() => System.Text.Encoding.UTF8.GetBytes(InstrumentCalibrations.CostCsv(InstrumentCalibrations.All(), instruments, year))));
            if (saved is not null) NotifyUser("Test equipment", $"Saved {saved}");
        }, failure: "Could not export the calibration costs.");
    }

    /// <summary>Shipment List…: the instruments going to the lab as one PDF or CSV, optionally marked sent.</summary>
    [RelayCommand]
    private void ShipmentList()
    {
        var editor = new ShipmentListViewModel(Dialog, Items, DateTime.Today);
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                if (editor.MarkedSent > 0) Refresh();
                NotifyUser("Test equipment", editor.MarkedSent > 0 ? $"Shipment list saved; {editor.MarkedSent.Plural("instrument")} marked at the lab" : "Shipment list saved");
            })
            .Show();
    }

    /// <summary>Source Inventory…: check-source totals per nuclide against the licence limits, and the disposal days.</summary>
    [RelayCommand]
    private void SourceInventory() =>
        Dialog.CreateDialog(new SourceInventoryViewModel(Dialog, Items, CanEdit, DateTime.Today)).Show();

    /// <summary>Packing List… (TEQ.07): one of your planned visits, its kits' instruments and the extras, ticked at loading.</summary>
    [RelayCommand]
    private void PackingList()
    {
        if (GlobalConfig.currentUser is not { } user) return;
        _ = Loading.Run("your planned visits", () => PackingListData.Read(user, DateTime.Now),
            data => Dialog.CreateDialog(new PackingListViewModel(Dialog, data, user.UserId, DateTime.Today)).Dismissible().Show());
    }

    // ------------------------------------------------------------------ Who is free (TEQ.12, the Kits view)

    public const string AnyModality = "Any modality";

    /// <summary>"Any modality" and the modalities the kits are for.</summary>
    public IReadOnlyList<string> AvailabilityModalityOptions =>
        new[] { AnyModality }.Concat((_kits ?? new List<InstrumentKit>()).Select(k => k.Modality).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.CurrentCultureIgnoreCase)).ToArray();

    /// <summary>Who is free is shown under the kits (a toggle; off keeps the kits view as it was).</summary>
    [ObservableProperty] private bool _showAvailability;

    [ObservableProperty] private DateTime? _availabilityDay = DateTime.Today;
    [ObservableProperty] private string _availabilityModality = AnyModality;

    public BulkObservableCollection<KitAvailabilityRow> Availability { get; } = new();

    partial void OnShowAvailabilityChanged(bool value) => ShowKitAvailability();
    partial void OnAvailabilityDayChanged(DateTime? value) => ShowKitAvailability();
    partial void OnAvailabilityModalityChanged(string value) => ShowKitAvailability();

    private void ShowKitAvailability()
    {
        if (!ShowAvailability || _kits is null)
        {
            Availability.Clear();
            return;
        }

        var day = (AvailabilityDay ?? DateTime.Today).Date;
        var modality = AvailabilityModality == AnyModality ? null : AvailabilityModality;
        Availability.ReplaceAll(InstrumentKits.AvailabilityOn(_kits, Items, _bookings, day, modality, DateTime.Today, GlobalConfig.currentUser?.UserId)
            .Select(a => new KitAvailabilityRow(a)).ToList());
        OnPropertyChanged(nameof(AvailabilityModalityOptions));
    }
}

/// <summary>A line of the Log tab: the entry as seen from the selected instrument; only its own entries can be deleted.</summary>
public sealed record InstrumentLogRow(InstrumentLogEntry Entry, string Text, bool IsOwn)
{
    public string DateText => Entry.DateText;
    public string? Notes => Entry.Notes;

    public string Tone => Entry.Passed switch
    {
        true => Controls.StatusBadgeCell.Ok,
        false => Controls.StatusBadgeCell.Bad,
        _ => Controls.StatusBadgeCell.Neutral
    };
}

/// <summary>A kit of Who is free with its pill tone.</summary>
public sealed record KitAvailabilityRow(KitAvailability Availability)
{
    public string Name => Availability.Name;
    public string State => Availability.State;
    public string Detail => Availability.Detail;

    public string Tone => Availability.State switch
    {
        KitAvailability.Ready => Controls.StatusBadgeCell.Ok,
        KitAvailability.DueSoon => Controls.StatusBadgeCell.Warn,
        KitAvailability.AtLab => Controls.StatusBadgeCell.Info,
        KitAvailability.Booked => Controls.StatusBadgeCell.Neutral,
        _ => Controls.StatusBadgeCell.Bad
    };
}
