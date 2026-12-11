using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

// Test Equipment's Kits and Bookings views (TEQ-10): the kits with their readiness and holder, edited in the page's side sheet, and
// the next two weeks of bookings and checkouts across instruments. The kits are read when the Kits view is first shown.
public partial class TestEquipmentViewModel
{
    /// <summary>The header's primary (S1): Add Kit in the Kits view, else Add Instrument; none for a read-only account.</summary>
    public string? HeaderPrimaryText => !CanEdit ? null : IsKitsView ? "Add Kit" : "Add Instrument";

    /// <summary>The header's primary and Ctrl+N.</summary>
    public System.Windows.Input.ICommand HeaderPrimaryCommand => IsKitsView ? AddKitCommand : AddCommand;

    /// <summary>The empty list's action: Add Instrument, none for a read-only account.</summary>
    public string? AddInstrumentText => CanEdit ? "Add Instrument" : null;

    /// <summary>How far ahead the Bookings view looks.</summary>
    public const int BookingsAheadDays = 14;

    private List<InstrumentKit>? _kits;

    /// <summary>The Kits view's rows, in name order.</summary>
    public BulkObservableCollection<InstrumentKitRow> KitRows { get; } = new();

    /// <summary>The Kits view has been read (until then it shows a skeleton, never "no kits").</summary>
    public bool KitsLoaded => _kits is not null;

    public bool HasNoKits => KitsLoaded && KitRows.Count == 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedKit))]
    private InstrumentKitRow? _selectedKit;

    public bool HasSelectedKit => SelectedKit is not null;

    /// <summary>The Bookings view's rows: open checkouts and bookings that start within <see cref="BookingsAheadDays"/> days.</summary>
    public BulkObservableCollection<InstrumentBookingRow> BookingRows { get; } = new();

    public bool HasNoBookings => BookingRows.Count == 0;

    [ObservableProperty] private InstrumentBookingRow? _selectedBookingRow;

    /// <summary>The kit editor, in the side sheet beside the kits.</summary>
    public SideSheetState<KitEditorViewModel> KitSheet { get; } = new();

    /// <summary>Fills the view shown when it is not the instrument list (after each reload and on switching views).</summary>
    private void RefreshOtherViews()
    {
        if (IsBookingsView) ShowBookingRows();
        else if (IsKitsView) ReadKits();
    }

    private void ShowBookingRows()
    {
        var last = DateTime.Today.AddDays(BookingsAheadDays);
        var names = Items.Where(i => i.Id is not null).ToDictionary(i => i.Id!.Value, i => i.Name);
        BookingRows.ReplaceAll(_bookings.Where(b => b.IsOpenCheckout || b.StartDate.Date <= last)
            .OrderBy(b => b.StartDate).ThenBy(b => names.GetValueOrDefault(b.InstrumentId), StringComparer.CurrentCultureIgnoreCase)
            .Select(b => new InstrumentBookingRow(b, names.GetValueOrDefault(b.InstrumentId) ?? "Deleted instrument")).ToList());
        OnPropertyChanged(nameof(HasNoBookings));
    }

    private void ReadKits() => _ = Loading.Run("the equipment kits", InstrumentKits.GetAll, kits =>
    {
        _kits = kits;
        var keep = SelectedKit?.Kit.Id;   // read here: Retry runs this again later
        var today = DateTime.Today;
        KitRows.ReplaceAll(kits.Select(k => InstrumentKitRow.For(k, Items, _bookings, today)).ToList());
        SelectedKit = KitRows.FirstOrDefault(r => r.Kit.Id == keep);
        OnPropertyChanged(nameof(KitsLoaded));
        OnPropertyChanged(nameof(HasNoKits));
        ShowKitAvailability();
    });

    /// <summary>Add Kit: a new kit in the side sheet.</summary>
    [RelayCommand]
    private void AddKit() => OpenKitEditor(null);

    /// <summary>Edit Kit (F2 or Enter on a kit).</summary>
    [RelayCommand]
    private void EditKit()
    {
        if (SelectedKit is { } row) OpenKitEditor(row.Kit);
    }

    private void OpenKitEditor(InstrumentKit? kit)
    {
        if (!CanEdit) return;
        if (kit is not null && KitSheet.Editor?.Existing?.Id == kit.Id) return;
        if (!CanReplaceSheet()) return;
        KitSheet.Open(new KitEditorViewModel(KitSheet, kit, Items.ToList()), (editor, saved) =>
        {
            if (!saved) return;
            NotifyUser("Test equipment", kit is null ? $"Kit {editor.Result?.Name} added" : "Kit saved");
            ReadKits();
            SelectedKit = KitRows.FirstOrDefault(r => r.Kit.Id == editor.Result?.Id);
        });
    }

    /// <summary>Delete Kit (the kit sheet's ⋯ menu, or Delete on a kit): its instruments stay.</summary>
    [RelayCommand]
    private void DeleteKit()
    {
        var kit = KitSheet.Editor?.Existing ?? SelectedKit?.Kit;
        if (!CanEdit || kit?.Id is not { } id) return;
        Dialog.CreateDialog($"Delete the kit \"{kit.Name}\"?", "Its instruments stay in the equipment list.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    if (KitSheet.Editor?.Existing?.Id == id) KitSheet.Close(saved: false);
                    if (Try("Test equipment", () => InstrumentKits.Delete(id), "Kit deleted", "Could not delete the kit.")) ReadKits();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Cancel Booking on a row of the Bookings view.</summary>
    [RelayCommand]
    private void CancelBookingRow(InstrumentBookingRow? row)
    {
        if (row?.Booking is { IsCheckout: false } booking) CancelBooking(booking);
    }
}
