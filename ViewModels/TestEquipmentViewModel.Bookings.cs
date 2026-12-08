using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

// Test Equipment: who has each instrument (Check Out / Return), its bookings (Book…, Cancel Booking), and the equipment kits dialog.
public partial class TestEquipmentViewModel
{
    /// <summary>The open checkouts and the bookings not yet over, read with the instruments.</summary>
    private List<InstrumentBooking> _bookings = new();

    /// <summary>The grid's With column: the holder of an open checkout, else empty.</summary>
    public string WithText(TestInstrument instrument) =>
        instrument.Id is { } id && InstrumentBookings.CheckoutOf(_bookings, id) is { } checkout ? checkout.HolderName : string.Empty;

    /// <summary>The grid's Booked column: the next booking's dates ("2026-12-10 – 2026-12-12"), else empty.</summary>
    public string BookedText(TestInstrument instrument) =>
        instrument.Id is { } id && _bookings.FirstOrDefault(b => b.InstrumentId == id && !b.IsCheckout) is { } booking
            ? $"{booking.StartDate.ToIsoDay()} – {(booking.EndDate ?? booking.StartDate).ToIsoDay()}"
            : string.Empty;

    /// <summary>The selected instrument's open checkout, or null.</summary>
    private InstrumentBooking? SelectedCheckout =>
        Selected?.Id is { } id ? InstrumentBookings.CheckoutOf(_bookings, id) : null;

    /// <summary>The detail pane's With line: "Checked out to Ann Lee since 2026-12-01" or "Not checked out".</summary>
    public string SelectedWithText => SelectedCheckout?.CheckoutText ?? "Not checked out";

    public bool SelectedIsCheckedOut => SelectedCheckout is not null;

    /// <summary>The checkout button: Check Out, or Return while it is out.</summary>
    public string CheckoutButtonText => SelectedIsCheckedOut ? "Return" : "Check Out";

    /// <summary>The selected instrument's bookings not yet over, earliest first.</summary>
    public BulkObservableCollection<InstrumentBooking> SelectedBookings { get; } = new();

    public bool HasSelectedBookings => SelectedBookings.Count > 0;

    partial void OnSelectedChanged(TestInstrument? value) => RefreshSelectedDetail();

    /// <summary>Re-reads what the detail pane shows beside the instrument itself: checkout, bookings and constancy.</summary>
    private void RefreshSelectedDetail()
    {
        SelectedBookings.ReplaceAll(Selected?.Id is { } id
            ? _bookings.Where(b => b.InstrumentId == id && !b.IsCheckout).ToList()
            : new List<InstrumentBooking>());
        OnPropertyChanged(nameof(HasSelectedBookings));
        OnPropertyChanged(nameof(SelectedWithText));
        OnPropertyChanged(nameof(SelectedIsCheckedOut));
        OnPropertyChanged(nameof(CheckoutButtonText));
        LoadConstancy();
    }

    private static (int? Id, string Name) Holder() =>
        (GlobalConfig.currentUser?.UserId, GlobalConfig.currentUser?.DisplayName is { Length: > 0 } name ? name : "Unknown");

    /// <summary>Check Out (to the signed-in account, today) or Return the selected instrument.</summary>
    [RelayCommand]
    private void ToggleCheckout()
    {
        if (!CanEdit || Selected is not { Id: { } id } instrument) return;
        if (SelectedIsCheckedOut)
        {
            if (!Try("Test equipment", () => InstrumentBookings.Return(id, DateTime.Today), $"{instrument.Name} returned",
                    "Could not return the instrument.")) return;
        }
        else
        {
            var (userId, name) = Holder();
            if (!Try("Test equipment", () => InstrumentBookings.CheckOut(id, DateTime.Today, userId, name),
                    $"{instrument.Name} checked out to {name}", "Could not check out the instrument.")) return;
        }

        Refresh();
    }

    /// <summary>Book…: reserves the selected instrument for a date range (refused when another booking overlaps it).</summary>
    [RelayCommand]
    private void Book()
    {
        if (!CanEdit || Selected is not { Id: not null } instrument) return;
        var (userId, name) = Holder();
        var editor = new InstrumentBookingViewModel(Dialog, instrument, userId, name);
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                Refresh();
                NotifyUser("Test equipment", $"{instrument.Name} booked");
            })
            .Show();
    }

    [RelayCommand]
    private void CancelBooking(InstrumentBooking? booking)
    {
        if (!CanEdit || booking?.Id is not { } id) return;
        if (!Try("Test equipment", () => InstrumentBookings.Cancel(id), "Booking cancelled", "Could not cancel the booking.")) return;
        Refresh();
    }

    /// <summary>Kits: the equipment kits dialog (add, edit, delete).</summary>
    [RelayCommand]
    private void OpenKits()
    {
        if (!CanEdit) return;
        Dialog.CreateDialog(new InstrumentKitsViewModel(Dialog)).Dismissible().Show();
    }
}
