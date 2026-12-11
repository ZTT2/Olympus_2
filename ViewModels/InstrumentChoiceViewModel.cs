using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>An instrument in the testing dialog's Test Equipment tab (ticked when it was used).</summary>
public sealed partial class InstrumentChoiceViewModel : ObservableObject
{
    private readonly SessionEquipmentViewModel _owner;

    /// <summary>The current instrument (null when it has since been deleted).</summary>
    private readonly TestInstrument? _instrument;

    /// <summary>What this session recorded when it was saved (kept so later recalibrations don't change it).</summary>
    private readonly SessionInstrument? _recorded;

    private readonly bool _keepRecorded;

    public InstrumentChoiceViewModel(SessionEquipmentViewModel owner, TestInstrument? instrument, SessionInstrument? recorded,
        DateTime testDate, bool keepRecorded)
    {
        _owner = owner;
        _instrument = instrument;
        _recorded = recorded;
        _keepRecorded = keepRecorded || instrument is null;
        _isSelected = recorded is not null;
        Evaluate(testDate);
    }

    private SessionInstrument Snapshot =>
        _recorded is not null && _keepRecorded ? _recorded : _instrument?.ToSessionInstrument() ?? _recorded!;

    /// <summary>The instrument as it is now (null when deleted since).</summary>
    public TestInstrument? Instrument => _instrument;

    public int InstrumentId => Snapshot.InstrumentId;
    public string Name => Snapshot.Name;
    public string Detail => string.Join(" · ", new[]
    {
        _instrument?.Category, Snapshot.MakeModel,
        string.IsNullOrWhiteSpace(Snapshot.SerialNumber) ? null : $"S/N {Snapshot.SerialNumber}",
        _instrument is null ? "no longer in the equipment list" : _instrument.IsRetired ? "retired" : null
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanSelect))]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => _owner.InstrumentsChanged();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanSelect), nameof(IsPending))]
    private bool _isExpired;

    /// <summary>Calibration due within <see cref="TestInstrument.DueSoonDays"/> days of the test date.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsPending))]
    private bool _isDueSoon;

    /// <summary>Calibration valid on the test date and not due soon.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsPending))]
    private bool _isCurrent;

    /// <summary>No calibration due date recorded (shown neutral).</summary>
    public bool IsPending => !IsExpired && !IsDueSoon && !IsCurrent;

    [ObservableProperty] private string _statusText = string.Empty;

    /// <summary>An instrument whose calibration had run out by the test date can't be chosen (it can be unticked).</summary>
    public bool CanSelect => _owner.CanEdit && (IsSelected || !IsExpired);

    /// <summary>Re-checks the calibration against the test date.</summary>
    internal void Evaluate(DateTime testDate)
    {
        var due = Snapshot.CalibrationDue;
        var state = TestInstrument.StateOf(due, testDate);
        IsExpired = state == CalibrationState.Expired;
        IsDueSoon = state == CalibrationState.DueSoon;
        IsCurrent = state == CalibrationState.Current;
        StatusText = TestInstrument.StateText(state, due, testDate) + (IsExpired ? " (before the test date)" : "");
    }

    public SessionInstrument ToSessionInstrument() => Snapshot;
}
