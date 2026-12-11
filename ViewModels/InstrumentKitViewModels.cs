using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// One row of Test Equipment's Kits view (TEQ-10): the kit's name, modality and instrument count, its readiness (the worst
/// calibration in the kit) and who holds its instruments.
/// </summary>
public sealed record InstrumentKitRow(InstrumentKit Kit, string Readiness, string ReadinessTone, string? ReadinessTip, string HeldBy)
{
    public string Name => Kit.Name;

    /// <summary>"CT · 3 instruments".</summary>
    public string Detail => $"{Kit.Modality ?? KitEditorViewModel.AnyModality} · {Kit.InstrumentIds.Count.Plural("instrument")}";

    /// <summary>
    /// The row for <paramref name="kit"/>: Ready (every instrument in calibration), Due soon, Not ready (one expired or retired, or
    /// missing), Calibration not recorded, or Empty; held by the holders of its checked-out instruments.
    /// </summary>
    public static InstrumentKitRow For(InstrumentKit kit, IReadOnlyList<TestInstrument> instruments, IReadOnlyList<InstrumentBooking> active, DateTime today)
    {
        var members = kit.InstrumentIds.Select(id => instruments.FirstOrDefault(i => i.Id == id)).ToList();
        var holders = kit.InstrumentIds.Select(id => InstrumentBookings.CheckoutOf(active, id)?.HolderName)
            .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
        var heldBy = holders.Count == 0 ? "—" : string.Join(", ", holders);
        if (members.Count == 0) return new InstrumentKitRow(kit, "Empty", StatusBadgeCell.Neutral, "No instruments in the kit", heldBy);

        var notReady = members.Where(i => i is null || i.IsRetired || i.StateOn(today) == CalibrationState.Expired).ToList();
        if (notReady.Count > 0)
            return new InstrumentKitRow(kit, "Not ready", StatusBadgeCell.Bad,
                string.Join(", ", notReady.Select(i => i is null ? "a deleted instrument" : i.IsRetired ? $"{i.Name} (retired)" : $"{i.Name} (expired)")), heldBy);
        var atLab = members.Where(i => i!.IsAtLab).ToList();
        if (atLab.Count > 0)
            return new InstrumentKitRow(kit, "At the lab", StatusBadgeCell.Info, string.Join(", ", atLab.Select(i => $"{i!.Name}: {i.LabText}")), heldBy);
        var dueSoon = members.Where(i => i!.StateOn(today) == CalibrationState.DueSoon).ToList();
        if (dueSoon.Count > 0)
            return new InstrumentKitRow(kit, "Due soon", StatusBadgeCell.Warn, string.Join(", ", dueSoon.Select(i => i!.StatusText)), heldBy);
        var unknown = members.Where(i => i!.StateOn(today) == CalibrationState.NotRecorded).ToList();
        if (unknown.Count > 0)
            return new InstrumentKitRow(kit, "Calibration not recorded", StatusBadgeCell.Neutral, string.Join(", ", unknown.Select(i => i!.Name)), heldBy);
        return new InstrumentKitRow(kit, "Ready", StatusBadgeCell.Ok, "Every instrument is in calibration", heldBy);
    }
}

/// <summary>One row of Test Equipment's Bookings view (TEQ-10): a booking or open checkout of the next two weeks.</summary>
public sealed record InstrumentBookingRow(InstrumentBooking Booking, string InstrumentName)
{
    public string Dates => Booking.IsCheckout
        ? $"Since {Booking.StartDate.ToIsoDay()}"
        : $"{Booking.StartDate.ToIsoDay()} – {(Booking.EndDate ?? Booking.StartDate).ToIsoDay()}";

    public string KindText => Booking.IsCheckout ? "Checked out" : "Booked";
    public string KindTone => Booking.IsCheckout ? StatusBadgeCell.Info : StatusBadgeCell.Neutral;
    public string Holder => Booking.HolderName;
    public string Note => Booking.Note ?? string.Empty;
}

/// <summary>An instrument in the kit editor's checklist (ticked when it is in the kit).</summary>
public sealed partial class KitInstrumentChoice(TestInstrument instrument, bool isSelected) : ObservableObject
{
    public TestInstrument Instrument { get; } = instrument;
    public int InstrumentId => Instrument.Id ?? 0;
    public string Name => Instrument.Name;

    /// <summary>"Ion chamber · S/N 1234 · retired".</summary>
    public string Detail => string.Join(" · ", new[]
    {
        TestEquipmentViewModel.TypeText(Instrument), string.IsNullOrWhiteSpace(Instrument.SerialNumber) ? null : $"S/N {Instrument.SerialNumber}",
        Instrument.IsRetired ? "retired" : null
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    [ObservableProperty] private bool _isSelected = isSelected;
}

/// <summary>
/// Adds or edits one equipment kit (name, modality, notes and its instruments) in Test Equipment's side sheet (TEQ-10). Save stores
/// it; Delete (the sheet's ⋯ menu) removes it, and its instruments stay.
/// </summary>
public sealed partial class KitEditorViewModel : ViewModelBase
{
    public const string AnyModality = "Any modality";

    private readonly SideSheetState<KitEditorViewModel> _sheet;

    public KitEditorViewModel(SideSheetState<KitEditorViewModel> sheet, InstrumentKit? existing, IReadOnlyList<TestInstrument> instruments)
    {
        _sheet = sheet;
        Existing = existing;
        _editName = existing?.Name;
        _editModality = existing?.Modality ?? AnyModality;
        _editNotes = existing?.Notes;
        var inKit = existing?.InstrumentIds ?? new List<int>();
        Choices = instruments.Where(i => i.Id is { } id && (!i.IsRetired || inKit.Contains(id)))
            .Select(i => new KitInstrumentChoice(i, inKit.Contains(i.Id!.Value))).ToList();
        foreach (var choice in Choices)
            choice.PropertyChanged += (_, _) => IsDirty = true;
    }

    /// <summary>The kit being edited; null for a new one.</summary>
    public InstrumentKit? Existing { get; }

    public bool IsNew => Existing is null;
    public string Title => IsNew ? "Add Kit" : "Edit Kit";
    public string SaveText => IsNew ? "Add Kit" : "Save Changes";

    /// <summary>The instruments to tick: those in use, plus retired ones already in the kit.</summary>
    public IReadOnlyList<KitInstrumentChoice> Choices { get; }

    public IReadOnlyList<string> ModalityOptions { get; } = new[] { AnyModality }.Concat(Modalities.All).ToArray();

    [ObservableProperty] private string? _editName;
    [ObservableProperty] private string _editModality;
    [ObservableProperty] private string? _editNotes;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>A field changed since the sheet opened: closing it asks first.</summary>
    [ObservableProperty] private bool _isDirty;

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(EditName) or nameof(EditModality) or nameof(EditNotes)) IsDirty = true;
    }

    public InstrumentKit? Result { get; private set; }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        var kit = new InstrumentKit
        {
            Id = Existing?.Id, Name = EditName?.Trim() ?? string.Empty, Modality = EditModality == AnyModality ? null : EditModality,
            Notes = EditNotes, InstrumentIds = Choices.Where(c => c.IsSelected).Select(c => c.InstrumentId).ToList(),
            CreatedDate = Existing?.CreatedDate
        };
        ValidationMessage = InstrumentKits.Problem(kit) ?? Attempt(() => InstrumentKits.Save(kit), "The kit could not be saved.");
        if (ValidationMessage is not null) return;
        Result = kit;
        IsDirty = false;
        _sheet.Close(saved: true);
    }

    [RelayCommand]
    private void Cancel() => _sheet.Close(saved: false);
}
