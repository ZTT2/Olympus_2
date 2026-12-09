using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Start Verification sheet's instruments (SHD-08): the method, then the check source (check-source method only) and the
/// meter, each listed with its calibration pill on the survey date. A meter whose calibration has lapsed by then can't be
/// chosen to start (the editor refuses it too); a lapsed check source shows a Bad pill, and the editor refuses to complete
/// with it.
/// </summary>
public partial class ShieldingVerificationStartViewModel
{
    private readonly IReadOnlyList<TestInstrument> _inventory;

    public IReadOnlyList<string> MethodOptions => VerificationMethods.All;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsCheckSourceMethod))]
    private string _method = VerificationMethods.CheckSource;

    public bool IsCheckSourceMethod => Method == VerificationMethods.CheckSource;

    partial void OnMethodChanged(string value) => ValidationMessage = null;

    public BulkObservableCollection<StartInstrumentChoice> CheckSources { get; } = new();
    public BulkObservableCollection<StartInstrumentChoice> Meters { get; } = new();

    [ObservableProperty] private StartInstrumentChoice? _selectedCheckSource;

    [ObservableProperty] private StartInstrumentChoice? _selectedMeter;

    partial void OnSelectedMeterChanged(StartInstrumentChoice? value) => ValidationMessage = null;

    public bool HasCheckSources => CheckSources.Count > 0;
    public bool HasMeters => Meters.Count > 0;

    /// <summary>The check source chosen when the sheet closed with Start (check-source method only).</summary>
    public TestInstrument? ChosenCheckSource => IsCheckSourceMethod ? SelectedCheckSource?.Instrument : null;

    /// <summary>The meter chosen when the sheet closed with Start.</summary>
    public TestInstrument? ChosenMeter => SelectedMeter?.Instrument;

    /// <summary>The instruments again with their pills on the survey date, keeping the choices.</summary>
    private void FillInstruments()
    {
        var day = (Date ?? DateTime.Today).Date;
        var source = SelectedCheckSource?.Instrument.Id;
        var meter = SelectedMeter?.Instrument.Id;
        var active = _inventory.Where(i => !i.IsRetired).ToList();
        CheckSources.ReplaceAll(active.Where(i => i.IsCheckSource).Select(i => StartInstrumentChoice.On(i, day)));
        Meters.ReplaceAll(active.Where(i => i.Category is { } c && TestInstrument.ReadingCategories.Contains(c))
            .Select(i => StartInstrumentChoice.On(i, day)));
        SelectedCheckSource = CheckSources.FirstOrDefault(c => c.Instrument.Id == source) ?? FirstUsable(CheckSources);
        SelectedMeter = Meters.FirstOrDefault(c => c.Instrument.Id == meter) ?? FirstUsable(Meters);
        OnPropertyChanged(nameof(HasCheckSources));
        OnPropertyChanged(nameof(HasMeters));
    }

    /// <summary>The only instrument of its kind, when it is in calibration on the day (nothing to choose); else none.</summary>
    private static StartInstrumentChoice? FirstUsable(IReadOnlyList<StartInstrumentChoice> choices) =>
        choices.Count == 1 && !choices[0].IsExpired ? choices[0] : null;

    /// <summary>Why Start can't go on with the chosen meter (its calibration lapsed by the survey date); null when it can.</summary>
    public string? MeterProblem()
    {
        var day = (Date ?? DateTime.Today).Date;
        return SelectedMeter?.Instrument is { } meter && meter.IsExpiredOn(day)
            ? $"{meter.Label}'s calibration expired on {meter.CalibrationDueDisplay}. Choose another meter, or record its new calibration on the Test Equipment page."
            : null;
    }
}

/// <summary>An instrument in the Start Verification sheet with its calibration state on the survey date, as a pill.</summary>
public sealed record StartInstrumentChoice(TestInstrument Instrument, CalibrationState State, string StateText)
{
    public static StartInstrumentChoice On(TestInstrument instrument, DateTime day)
    {
        var state = instrument.StateOn(day);
        return new StartInstrumentChoice(instrument, state, TestInstrument.StateText(state, instrument.CalibrationDue, day));
    }

    public string Label => Instrument.Label;

    public bool IsExpired => State == CalibrationState.Expired;

    /// <summary>The pill's tone: lapsed Bad, due soon Warn, in calibration Ok, not recorded Neutral.</summary>
    public string Tone => State switch
    {
        CalibrationState.Expired => "Bad",
        CalibrationState.DueSoon => "Warn",
        CalibrationState.Current => "Ok",
        _ => "Neutral"
    };
}
