using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models.Testing;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Test Equipment (physicist applications): the meters, chambers and phantoms used for testing, with their
/// calibration. The testing dialog records which were used; one whose calibration has expired can't be used
/// to complete a test, and the Dashboard lists calibrations that are due. The page has the standard header (S1), the
/// filter bar with calibration chips and the Instruments / Kits / Bookings view switch (S2, <c>TestEquipmentViewModel.Filters.cs</c>),
/// the instrument list, and the selected instrument's detail pane with one action bar (TEQ-07) and tabs read on first
/// open (TEQ-05, <c>TestEquipmentViewModel.Detail.cs</c>).
/// </summary>
public partial class TestEquipmentViewModel : PageViewModel, IPageLeaveGuard
{
    /// <summary>The header's one-line lead.</summary>
    public const string Lead = "Keep every meter, chamber, phantom and check source in calibration, and know where each one is.";

    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    public TestEquipmentViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<InstrumentBookingView, InstrumentBookingViewModel>();
        Dialog.Register<ConstancyReadingView, ConstancyReadingViewModel>();
        Dialog.Register<SendToLabView, SendToLabViewModel>();
        Dialog.Register<InstrumentLogEntryView, InstrumentLogEntryViewModel>();
        Dialog.Register<ShipmentListView, ShipmentListViewModel>();
        Dialog.Register<SourceInventoryView, SourceInventoryViewModel>();
        Dialog.Register<PackingListView, PackingListViewModel>();
        Toast = new ToastManager();

        // Grouped by instrument category; the instrument's name is each row's own text. Make / model, source / range
        // and the calibration date are in the detail pane beside the list. The serial number is sized to its content so
        // it is never cut off; Type takes the width left over and trims first.
        Source = EquipmentManagerViewModel.StretchedGrouped(Groups, "Instrument", TrimmedGridColumns.Share(2), TrimmedGridColumns.TextMinWidth)
            .WithItemTrimmedText<TestInstrument>("Type", i => TypeText(i), TrimmedGridColumns.Share())
            .WithItemText<TestInstrument, string>("Serial number", i => i.SerialNumber ?? string.Empty)
            .WithItemText<TestInstrument, string>("Calibration due", i => i.CalibrationDueDisplay)
            // Who has it now and its next booking (InstrumentBookings; TestEquipmentViewModel.Bookings.cs).
            .WithItemText<TestInstrument, string>("With", i => WithText(i))
            .WithItemText<TestInstrument, string>("Booked", i => BookedText(i))
            // The chip column is sized to its widest chip, and the name and type columns give way (trim) first, so no chip is cut off.
            .WithItemTemplate<TestInstrument>("Status", StatusCell, i => i.StatusText, GridLength.Auto)
            // Row-end actions (S3): shown on the hovered and the selected row.
            .WithItemTemplate<TestInstrument>(string.Empty, RowActionsCell);
        Source.RowSelection!.SelectionChanged += (_, _) => Selected = Source.RowSelection?.SelectedItem?.Item;

        Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoItems));
        Sheet.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsSheetOpen));
        CalibrationSheet.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsSheetOpen));
        KitSheet.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsSheetOpen));

        CanEdit = HomeViewModel.CanOpenPhysicistApplications;
        InitFilters();
        InitDetailTabs();
        Refresh();
    }

    /// <summary>Every instrument read (retired ones too: the Retired chip shows them without reading again, TEQ-06).</summary>
    public BulkObservableCollection<TestInstrument> Items { get; } = new();

    /// <summary>No instrument has been recorded (the empty state: Add Instrument).</summary>
    public bool HasNoItems => Items.Count == 0;

    /// <summary>The rows of the grid: the instruments that pass the filters, grouped by category.</summary>
    public BulkObservableCollection<GroupRow<TestInstrument>> Groups { get; } = new();
    public HierarchicalTreeDataGridSource<GroupRow<TestInstrument>> Source { get; }

    /// <summary>The status pill's tone (a <see cref="StatusBadgeCell"/> tone) for an instrument.</summary>
    public static string StatusBadgeClass(TestInstrument instrument)
    {
        if (instrument.IsRetired) return StatusBadgeCell.Neutral;
        if (instrument.IsAtLab) return StatusBadgeCell.Info;   // TEQ.02
        return instrument.StateOn(DateTime.Today) switch
        {
            CalibrationState.Expired => StatusBadgeCell.Bad,
            CalibrationState.DueSoon => StatusBadgeCell.Warn,
            CalibrationState.Current => StatusBadgeCell.Ok,
            _ => StatusBadgeCell.Neutral
        };
    }

    public bool CanEdit { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(SelectedIsRetired), nameof(RetireText), nameof(SelectedHeading),
        nameof(SelectedType), nameof(SelectedStatusChip))]
    private TestInstrument? _selected;

    /// <summary>An instrument's category, or "Uncategorized".</summary>
    public static string TypeText(TestInstrument i) => string.IsNullOrWhiteSpace(i.Category) ? "Uncategorized" : i.Category;

    /// <summary>The detail pane's title: the selected instrument's name.</summary>
    public string SelectedHeading => Selected?.Name ?? "Instrument";

    public string SelectedType => Selected is { } i ? TypeText(i) : string.Empty;

    /// <summary>The selected instrument's status chip (icon and words, same as the list's Status column).</summary>
    public Control? SelectedStatusChip => Selected is { } i ? StatusBadgeCell.Create(i.StatusText, StatusBadgeClass(i)) : null;

    public bool HasSelected => Selected is not null;
    public bool SelectedIsRetired => Selected?.IsRetired == true;
    public string RetireText => SelectedIsRetired ? "Return to Use" : "Retire";

    /// <summary>Reload (F5): the instruments, checkouts and bookings, and the open tab of the detail pane.</summary>
    [RelayCommand]
    public void Refresh()
    {
        _ = Loading.Run("the test equipment",
            () => (Instruments: InstrumentManager.GetInstruments(includeRetired: true), Bookings: InstrumentBookings.GetActive(DateTime.Today),
                Pending: PendingSync.Load()), data =>
        {
            PendingSync.Use(data.Pending);
            var selectedId = _revealId ?? Selected?.Id;   // read here, not captured: Retry runs this again later
            var reveal = _revealId;
            _revealId = null;
            _bookings = data.Bookings;
            Items.ReplaceAll(PendingDeletes.Current.Visible(data.Instruments, "TestInstruments", i => i.Id));   // hidden while Undo is offered
            // A scanned label's retired instrument shows with the Retired chip (no second read).
            if (reveal is { } id && Items.FirstOrDefault(i => i.Id == id) is { IsRetired: true } && Filters.Chip(RetiredKey) is { IsActive: false } retired)
                retired.IsActive = true;
            UpdateChipCounts();
            BuildGroups();
            // The rows are new objects, so the selection changes and the detail pane reads its open tab again.
            Select(Items.FirstOrDefault(i => i.Id == selectedId));
            RefreshOtherViews();
        });
    }

    private void Select(TestInstrument? instrument)
    {
        Selected = instrument;
        if (instrument is null) return;
        GroupedRows.Select(Source, Groups, i => i.Id == instrument.Id);
        Selected ??= instrument;
    }

    [RelayCommand]
    private void Add() => OpenEditor(null);

    [RelayCommand]
    private void Edit()
    {
        if (Selected is { } i) OpenEditor(i);
    }

    /// <summary>Enter on the list (and double-click): opens the selected instrument in the detail pane (the view moves focus there).</summary>
    [RelayCommand]
    private void Open()
    {
        if (Selected is not null) OpenRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised by <see cref="OpenCommand"/>: the view moves keyboard focus into the detail pane.</summary>
    public event EventHandler? OpenRequested;

    /// <summary>The instrument editor, in the side sheet that takes the detail pane's place while it is open.</summary>
    public SideSheetState<InstrumentEditorViewModel> Sheet { get; } = new();

    /// <summary>A side sheet is open (the instrument editor, Record Calibration or a kit): the detail pane gives it its place.</summary>
    public bool IsSheetOpen => Sheet.IsOpen || CalibrationSheet.IsOpen || KitSheet.IsOpen;

    /// <summary>The open sheet has unsaved changes.</summary>
    public bool SheetIsDirty => Sheet.Editor?.IsDirty == true || CalibrationSheet.Editor?.IsDirty == true || KitSheet.Editor?.IsDirty == true;

    /// <summary>Another sheet may open: the open one (if any) has nothing unsaved, and is closed.</summary>
    private bool CanReplaceSheet()
    {
        if (SheetIsDirty)
        {
            NotifyUser("Test equipment", "Save or cancel the sheet you are editing first.", success: false);
            return false;
        }

        CloseSheets();
        return true;
    }

    private void CloseSheets()
    {
        Sheet.Close(saved: false);
        CalibrationSheet.Close(saved: false);
        KitSheet.Close(saved: false);
    }

    private void OpenEditor(TestInstrument? existing)
    {
        if (!CanEdit) return;
        if (existing is not null && Sheet.Editor?.Existing?.Id == existing.Id) return;   // already open
        if (!CanReplaceSheet()) return;

        var editor = new InstrumentEditorViewModel(Dialog, existing, Items.ToList()) { Sheet = Sheet };
        Sheet.Open(editor, (closed, saved) =>
        {
            if (!saved) return;
            Refresh();
            Select(Items.FirstOrDefault(i => i.Id == closed.Result?.Id));
            NotifyUser("Test equipment", existing is null ? "Instrument added" : "Instrument saved");
        });
    }

    /// <summary>
    /// Leaving the page with unsaved changes in a side sheet asks first (a foundation follow-up): Discard closes the sheet and
    /// leaves, Keep Editing stays.
    /// </summary>
    public bool TryLeave(Action leave)
    {
        if (!SheetIsDirty) return true;
        Dialog.CreateDialog("Discard your unsaved changes?", "The side sheet has changes that are not saved.")
            .WithPrimaryButton("Discard", () =>
                {
                    Dialog.Close(true);
                    CloseSheets();
                    leave();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Keep Editing", () => Dialog.Close(false))
            .Dismissible()
            .Show();
        return false;
    }

    /// <summary>Delete in the side sheet's ⋯ menu: the instrument being edited (not the row selected meanwhile).</summary>
    [RelayCommand]
    private void DeleteEdited()
    {
        if (Sheet.Editor?.Existing is { } instrument) DeleteInstrument(instrument);
    }

    /// <summary>Retires the selected instrument (or returns a retired one to use).</summary>
    [RelayCommand]
    private void ToggleRetired()
    {
        if (!CanEdit || Selected is not { } instrument) return;
        instrument.IsRetired = !instrument.IsRetired;
        if (!Try("Test equipment", () => InstrumentManager.Save(instrument), failure: "Could not change the instrument."))
        {
            instrument.IsRetired = !instrument.IsRetired;
            return;
        }

        NotifyUser("Test equipment", instrument.IsRetired ? $"{instrument.Name} retired" : $"{instrument.Name} is back in use");
        Refresh();
    }

    [RelayCommand]
    private void Delete()
    {
        if (Selected is { } instrument) DeleteInstrument(instrument);
    }

    private void DeleteInstrument(TestInstrument instrument)
    {
        if (!CanEdit || instrument.Id is not { } id) return;
        var uses = 0;
        if (!Try("Test equipment", () => uses = InstrumentManager.UsageCount(id), failure: "Could not check the instrument.")) return;

        if (uses > 0)
        {
            NotifyUser("Test equipment",
                $"{instrument.Name} was used in {uses.Plural("recorded test")} or {uses.PluralWord("verification")}, so it can't be deleted. Retire it instead.",
                success: false);
            return;
        }

        Dialog.CreateDialog($"Delete \"{instrument.Name}\"?", "It hasn't been used in any recorded test. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    if (Sheet.Editor?.Existing?.Id == id) Sheet.Close(saved: false);
                    if (CalibrationSheet.Editor?.Instrument.Id == id) CalibrationSheet.Close(saved: false);
                    Selected = null;
                    DeleteWithUndo("Test equipment", "TestInstruments", id, $"\"{instrument.Name}\"",
                        () => InstrumentManager.Delete(id), Refresh, "Could not delete the instrument.");
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }
}
