using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// Test Equipment's detail pane: the action bar (TEQ-07), the tabs Calibration, Bookings, Constancy and Used in, each read the first
// time it is shown and again when the selection changes (TEQ-05), Record Calibration in the side sheet (TEQ-04, TEQ-09), and the
// Used in list with its hand-off to the Site Workspace (TEQ-08). The page is kept between visits (FND-06).
public partial class TestEquipmentViewModel : IKeptPage
{
    public const int CalibrationTab = 0, BookingsTab = 1, ConstancyTab = 2, UsedInTab = 3, LogTab = 4, FilesTab = 5;

    private LazyTabs _detailTabs = null!;
    private LazyTab<List<InstrumentCalibration>> _calibrationTab = null!;
    private LazyTab<List<ConstancyReading>> _constancyTab = null!;
    private LazyTab<List<InstrumentUse>> _usedInTab = null!;

    /// <summary>The instrument the detail tabs read (set on the UI thread before a read starts; the reads run off it).</summary>
    private volatile TestInstrument? _detailInstrument;

    private void InitDetailTabs()
    {
        _calibrationTab = new LazyTab<List<InstrumentCalibration>>(Loading, "the calibration history",
            () => _detailInstrument is { Id: { } id } ? InstrumentCalibrations.Of(id) : new List<InstrumentCalibration>(),
            recorded =>
            {
                CalibrationHistory.ReplaceAll(_detailInstrument is { } i ? InstrumentCalibrations.HistoryOf(i, recorded) : new List<InstrumentCalibration>());
                ShowFactorTrend();
            });
        _constancyTab = new LazyTab<List<ConstancyReading>>(Loading, "the constancy readings",
            () => _detailInstrument is { IsCheckSource: true, Id: { } id } ? CheckSourceConstancy.ReadingsOf(id) : new List<ConstancyReading>(),
            ApplyConstancy);
        _usedInTab = new LazyTab<List<InstrumentUse>>(Loading, "where the instrument was used",
            () => _detailInstrument is { Id: { } id } ? InstrumentUsage.Of(id) : new List<InstrumentUse>(),
            uses =>
            {
                _uses = uses;
                ShowUses();
            });
        InitLabTabs();
        _detailTabs = new LazyTabs(_calibrationTab, null, _constancyTab, _usedInTab, _logTab, null);
        _ = _detailTabs.OpenAsync(CalibrationTab);
    }

    public LazyTab<List<InstrumentCalibration>> CalibrationTabState => _calibrationTab;
    public LazyTab<List<ConstancyReading>> ConstancyTabState => _constancyTab;
    public LazyTab<List<InstrumentUse>> UsedInTabState => _usedInTab;

    /// <summary>The detail pane's open tab (<see cref="CalibrationTab"/> …); opening one reads it if it is due.</summary>
    [ObservableProperty] private int _detailTabIndex = CalibrationTab;

    partial void OnDetailTabIndexChanged(int value)
    {
        _ = _detailTabs.OpenAsync(value);
        if (value == FilesTab) ShowFiles();
    }

    partial void OnSelectedChanged(TestInstrument? value) => RefreshSelectedDetail();

    /// <summary>
    /// Shows what the detail pane has beside the instrument itself: checkout and bookings (already read with the list), then the
    /// open tab, read again for the new selection (the other tabs are read when opened).
    /// </summary>
    private void RefreshSelectedDetail()
    {
        SelectedBookings.ReplaceAll(Selected?.Id is { } id
            ? _bookings.Where(b => b.InstrumentId == id && !b.IsCheckout).ToList()
            : new List<InstrumentBooking>());
        OnPropertyChanged(nameof(HasSelectedBookings));
        OnPropertyChanged(nameof(BookingsCountText));
        OnPropertyChanged(nameof(SelectedWithText));
        OnPropertyChanged(nameof(SelectedIsCheckedOut));
        OnPropertyChanged(nameof(CheckoutButtonText));
        OnPropertyChanged(nameof(SelectedIsCheckSource));
        OnPropertyChanged(nameof(SelectedCalibrationText));
        OnNextStepChanged();

        _detailInstrument = Selected;
        CalibrationHistory.Clear();
        ApplyConstancy(new List<ConstancyReading>());
        _uses = new List<InstrumentUse>();
        UsedIn.Clear();
        if (DetailTabIndex == ConstancyTab && !SelectedIsCheckSource) DetailTabIndex = CalibrationTab;
        ClearLabDetail();
        if (Selected is not null) _ = _detailTabs.RefreshAsync();
        if (Selected is not null && DetailTabIndex == FilesTab) ShowFiles();
    }

    /// <summary>"Bookings 2" on the tab, nothing without bookings.</summary>
    public string? BookingsCountText => SelectedBookings.Count > 0 ? SelectedBookings.Count.ToString(System.Globalization.CultureInfo.CurrentCulture) : null;

    /// <summary>"2026-03-01 → due 2027-03-01", or "Not recorded".</summary>
    public string SelectedCalibrationText => Selected?.CalibrationDate is { } date
        ? date.ToIsoDay() + (Selected.CalibrationDue is { } due ? $" → due {due.ToIsoDay()}" : string.Empty)
        : "Not recorded";

    /// <summary>The selected instrument's calibrations, newest first (the Calibration tab).</summary>
    public BulkObservableCollection<InstrumentCalibration> CalibrationHistory { get; } = new();

    // ------------------------------------------------------------------ the action bar (TEQ-07)

    /// <summary>
    /// The action bar's primary, the state's next step: Record Calibration when the calibration expired, is due or was never recorded;
    /// Return when it is checked out to you; otherwise Check Out. None for a retired instrument or a read-only account.
    /// </summary>
    public string? NextStepText => NextStep switch
    {
        NextStepKind.RecordCalibration => "Record Calibration",
        NextStepKind.Return => "Return",
        NextStepKind.CheckOut => "Check Out",
        _ => null
    };

    public LucideIconKind NextStepIcon => NextStep switch
    {
        NextStepKind.RecordCalibration => LucideIconKind.ClipboardCheck,
        NextStepKind.Return => LucideIconKind.LogIn,
        _ => LucideIconKind.LogOut
    };

    public bool HasNextStep => NextStep != NextStepKind.None;

    /// <summary>Check Out / Return shows on the bar as a secondary when the primary is Record Calibration.</summary>
    public bool ShowsCheckoutSecondary => NextStep == NextStepKind.RecordCalibration;

    /// <summary>Record Calibration shows on the bar as a secondary when it is not the primary (it was only in the ⋯ menu before).</summary>
    public bool ShowsRecordCalibrationSecondary => NextStep is NextStepKind.Return or NextStepKind.CheckOut;

    private enum NextStepKind { None, RecordCalibration, Return, CheckOut }

    private NextStepKind NextStep
    {
        get
        {
            if (!CanEdit || Selected is not { } i || i.IsRetired) return NextStepKind.None;
            if (i.StateOn(DateTime.Today) is CalibrationState.Expired or CalibrationState.DueSoon or CalibrationState.NotRecorded)
                return NextStepKind.RecordCalibration;
            return SelectedIsCheckedOut ? NextStepKind.Return : NextStepKind.CheckOut;
        }
    }

    private void OnNextStepChanged()
    {
        OnPropertyChanged(nameof(NextStepText));
        OnPropertyChanged(nameof(NextStepIcon));
        OnPropertyChanged(nameof(HasNextStep));
        OnPropertyChanged(nameof(ShowsCheckoutSecondary));
        OnPropertyChanged(nameof(ShowsRecordCalibrationSecondary));
    }

    /// <summary>Runs the action bar's primary.</summary>
    [RelayCommand]
    private void NextStepAction()
    {
        switch (NextStep)
        {
            case NextStepKind.RecordCalibration: RecordCalibration(); break;
            case NextStepKind.Return or NextStepKind.CheckOut: ToggleCheckout(); break;
        }
    }

    // ------------------------------------------------------------------ Record Calibration (TEQ-04, TEQ-09)

    /// <summary>Record Calibration, in the side sheet beside the list.</summary>
    public SideSheetState<RecordCalibrationViewModel> CalibrationSheet { get; } = new();

    [RelayCommand]
    private void RecordCalibration()
    {
        if (!CanEdit || Selected is not { Id: { } id } instrument) return;
        if (CalibrationSheet.Editor?.Instrument.Id == id) return;   // already open
        if (!CanReplaceSheet()) return;
        CalibrationSheet.Open(new RecordCalibrationViewModel(CalibrationSheet, instrument), (_, saved) =>
        {
            if (!saved) return;
            DetailTabIndex = CalibrationTab;
            Refresh();
            NotifyUser("Test equipment", $"Calibration of {instrument.Name} recorded");
        });
    }

    /// <summary>Open Certificate: the calibration's certificate file in the program the computer uses for it.</summary>
    [RelayCommand]
    private Task OpenCertificate(InstrumentCalibration? calibration) => TryAsync("Test equipment", async () =>
    {
        if (calibration?.ResolvedFile is not { } file)
        {
            NotifyUser("Test equipment", "The certificate file is not on this computer yet.", success: false);
            return;
        }

        if (await LauncherService.OpenFileAsync(null, file) != OpenFileResult.Opened)
            NotifyUser("Test equipment", "Could not open the certificate file.", success: false);
    }, failure: "Could not open the certificate file.");

    // ------------------------------------------------------------------ Used in (TEQ-08)

    private List<InstrumentUse> _uses = new();

    /// <summary>The tests and shielding verifications that used the selected instrument (the Used in tab), newest first.</summary>
    public BulkObservableCollection<InstrumentUse> UsedIn { get; } = new();

    /// <summary>The "Since last good calibration" chip: only the uses on or after the instrument's calibration date.</summary>
    [ObservableProperty] private bool _usedInSinceCalibration;

    partial void OnUsedInSinceCalibrationChanged(bool value) => ShowUses();

    /// <summary>The chip's words: "Since last good calibration (2026-03-01)".</summary>
    public string SinceCalibrationText => Selected?.CalibrationDate is { } date ? $"Since last good calibration ({date.ToIsoDay()})" : "Since last good calibration";

    private void ShowUses()
    {
        UsedIn.ReplaceAll(InstrumentUsage.Since(_uses, UsedInSinceCalibration ? Selected?.CalibrationDate : null).ToList());
        OnPropertyChanged(nameof(HasUses));
        OnPropertyChanged(nameof(UsedInSummary));
        OnPropertyChanged(nameof(SinceCalibrationText));
    }

    public bool HasUses => UsedIn.Count > 0;

    /// <summary>"3 tests · 1 shielding verification", or what is empty.</summary>
    public string UsedInSummary
    {
        get
        {
            if (_uses.Count == 0) return "Not used in any recorded test or shielding verification yet.";
            if (UsedIn.Count == 0) return "Not used since the last good calibration.";
            var tests = UsedIn.Count(u => u.Kind == InstrumentUse.TestKind);
            var verifications = UsedIn.Count - tests;
            return string.Join(" · ", new[] { tests > 0 ? tests.Plural("test") : null, verifications > 0 ? verifications.Plural("shielding verification") : null }
                .Where(p => p is not null));
        }
    }

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(OpenUseCommand))]
    private InstrumentUse? _selectedUse;

    /// <summary>The hand-off is offered (a shell is there to open the Site Workspace).</summary>
    public bool CanOpenInSiteWorkspace => SiteWorkspaceNavigator.IsAvailable;

    /// <summary>Open in Site Workspace (Enter on a Used in row): the test, or the verification's shielding design, at its site.</summary>
    [RelayCommand]
    private void OpenUse(InstrumentUse? use)
    {
        if ((use ?? SelectedUse) is not { } row || !SiteWorkspaceNavigator.IsAvailable) return;
        var request = row.Kind == InstrumentUse.TestKind
            ? SiteWorkspaceRequest.Test(row.SiteId, row.UnitId, row.Id)
            : row.DesignId is { } design
                ? SiteWorkspaceRequest.ShieldingDesign(row.SiteId, design)
                : SiteWorkspaceRequest.Unit(row.SiteId, row.UnitId);
        SiteWorkspaceNavigator.Open(request with { ReturnLabel = $"Test Equipment · {SelectedHeading}" });
    }

    /// <summary>Export: the Used in list as shown (a spreadsheet for the recall letter).</summary>
    [RelayCommand]
    private Task ExportUsedIn(Control? anchor)
    {
        if (Selected is not { } instrument || UsedIn.Count == 0) return Task.CompletedTask;
        var rows = UsedIn.ToList();
        return TryAsync("Test equipment", async () =>
        {
            var saved = await ExportService.SaveAsync(anchor, "Export where the instrument was used",
                GlobalConfig.SafeFileName($"{instrument.Name} used in", "Instrument") + ".csv", ExportService.CsvFile,
                () => Task.FromResult(System.Text.Encoding.UTF8.GetBytes(UsedInCsv(instrument, rows))));
            if (saved is not null) NotifyUser("Test equipment", $"Saved {saved}");
        }, failure: "Could not export the list.");
    }

    /// <summary>The Used in list as CSV: date, kind, site, unit, what, state, with the instrument's name and serial number.</summary>
    public static string UsedInCsv(TestInstrument instrument, IEnumerable<InstrumentUse> uses) =>
        CsvWriter.Build(new[] { "Date", "Kind", "Site", "Unit", "Test", "State", "Instrument", "Serial number" },
            uses.Select(u => new[] { u.DateText, u.Kind, u.SiteName, u.UnitText, u.What, u.State, instrument.Name, instrument.SerialNumber }));

    // ------------------------------------------------------------------ page lifetime (FND-06)

    /// <summary>Coming back to the page reads the instruments again and keeps the filters, the selection and the open tab.</summary>
    public void RefreshOnReturn() => Refresh();
}
