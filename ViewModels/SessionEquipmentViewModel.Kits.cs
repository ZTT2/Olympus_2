using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// The Test Equipment tab's Use Kit: the equipment kits for the unit's modality, and ticking a kit's instruments in one go.
public sealed partial class SessionEquipmentViewModel
{
    private List<InstrumentBooking> _bookings = new();
    private DateTime _testDate = DateTime.Today;

    /// <summary>The kits for the unit's modality (and those for any modality).</summary>
    public ObservableCollection<InstrumentKit> Kits { get; } = new();

    public bool HasKits => Kits.Count > 0;

    /// <summary>Show Use Kit: there are kits and the test can be edited.</summary>
    public bool ShowKits => HasKits && CanEdit;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(UseKitCommand))]
    private InstrumentKit? _selectedKit;

    /// <summary>What the last Use Kit did: ticked, skipped (calibration expired, not listed) and booked by someone else.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasKitNote))]
    private string? _kitNote;

    public bool HasKitNote => !string.IsNullOrWhiteSpace(KitNote);

    /// <summary>The signed-in account (a checkout or booking by it is not a warning); tests set it.</summary>
    internal Func<int?> CurrentUserId { get; set; } = () => GlobalConfig.currentUser?.UserId;

    private void LoadKits(string? modality, DateTime testDate)
    {
        _testDate = testDate.Date;
        var kits = new List<InstrumentKit>();
        string? favourite = null;
        // A failed read only hides Use Kit (logged); the instruments can still be ticked one by one.
        Attempt(() =>
        {
            kits = InstrumentKits.ForModality(InstrumentKits.GetAll(), modality);
            _bookings = InstrumentBookings.GetActive(DateTime.Today);
            favourite = AccountPreferences.Work().FavouriteKit;   // Settings › Work defaults (SET.09)
        }, "Could not load the equipment kits.");
        Kits.Clear();
        foreach (var kit in kits) Kits.Add(kit);
        SelectedKit = Kits.FirstOrDefault(k => string.Equals(k.Name, favourite, StringComparison.Ordinal)) ?? Kits.FirstOrDefault();
        OnPropertyChanged(nameof(HasKits));
        OnPropertyChanged(nameof(ShowKits));
    }

    private bool CanUseKit() => SelectedKit is not null;

    /// <summary>Ticks every instrument of the chosen kit that is listed and in calibration on the test date, and says what it skipped.</summary>
    [RelayCommand(CanExecute = nameof(CanUseKit))]
    private void UseKit()
    {
        if (SelectedKit is { } kit && CanEdit) KitNote = Apply(kit);
    }

    /// <summary>Ticks the kit's instruments (not expired ones) and returns the note shown under the picker.</summary>
    internal string Apply(InstrumentKit kit)
    {
        var ticked = 0;
        var expired = new List<string>();
        var missing = 0;
        var held = new List<string>();
        var atLab = new List<string>();
        foreach (var id in kit.InstrumentIds)
        {
            var choice = Instruments.FirstOrDefault(i => i.InstrumentId == id);
            if (choice is null)
            {
                missing++;
                continue;
            }

            if (choice.IsExpired && !choice.IsSelected)
            {
                expired.Add(choice.Name);
                continue;
            }

            // At the calibration lab on the test date (TEQ.02): not ticked.
            if (choice.Instrument is { } instrument && instrument.IsAtLabOn(_testDate, DateTime.Today) && !choice.IsSelected)
            {
                atLab.Add(choice.Name);
                continue;
            }

            if (!choice.IsSelected)
            {
                choice.IsSelected = true;
                ticked++;
            }

            if (InstrumentBookings.HeldOn(_bookings, id, _testDate, CurrentUserId()) is { } booking)
                held.Add($"{choice.Name} {booking.Describe()}.");
        }

        var parts = new List<string> { $"{kit.Name}: ticked {ticked.Plural("instrument")}." };
        if (expired.Count > 0) parts.Add($"Skipped (calibration expired by the test date): {string.Join(", ", expired)}.");
        if (atLab.Count > 0) parts.Add($"Skipped (at the calibration lab): {string.Join(", ", atLab)}.");
        if (missing > 0) parts.Add($"Skipped {missing.Plural("instrument")} no longer in the equipment list.");
        parts.AddRange(held);
        return string.Join(" ", parts);
    }
}
