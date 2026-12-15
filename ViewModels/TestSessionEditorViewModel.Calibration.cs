using System;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// TST.07: the ticked test instrument's calibration factors (shared block 21) applied to the raw dose readings, shown beside them
/// as "Corrected 1.024 mGy". The readings stay as typed and the results are worked out from them; the corrected values are a view
/// the user turns off with "Show corrected readings" on the Test equipment tab. k_TP uses the room conditions; k_Q the test's kVp
/// reading when it has one.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The "Show corrected readings" switch.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCorrectionSummary))]
    private bool _showCorrectedReadings = true;

    partial void OnShowCorrectedReadingsChanged(bool value) => RefreshCorrections();

    partial void OnRoomTemperatureTextChanged(string? value) => RefreshCorrections();

    partial void OnRoomPressureTextChanged(string? value) => RefreshCorrections();

    private bool _correctionsHooked;

    /// <summary>Listens for instruments ticked or unticked (called once from the dialog's set-up).</summary>
    private void HookCorrections()
    {
        if (_correctionsHooked) return;
        _correctionsHooked = true;
        SessionEquipment.PropertyChanged += OnSessionEquipmentChanged;
    }

    private void OnSessionEquipmentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionEquipmentViewModel.InstrumentsSummary)) RefreshCorrections();
    }

    /// <summary>The first ticked instrument with correction factors on record; null when none is ticked.</summary>
    public TestInstrument? CorrectionInstrument =>
        SessionEquipment.Instruments.Where(i => i.IsSelected && i.Instrument is not null).Select(i => i.Instrument!)
            .FirstOrDefault(i => InstrumentCorrectionFactors.Of(i).HasAny);

    /// <summary>"Readings corrected with Dose 1 (S/N 12): Ncal 1.012 mGy/mGy · 20 °C, 101.325 kPa"; empty without an instrument.</summary>
    public string CorrectionSummary => CorrectionInstrument is { } instrument
        ? $"Readings corrected with {instrument.Name}: {InstrumentCorrectionFactors.Of(instrument).Summary}"
        : string.Empty;

    public bool HasCorrectionSummary => CorrectionSummary.Length > 0;

    /// <summary>The input's readings corrected with <see cref="CorrectionInstrument"/>, or null (switched off, no instrument, not a dose reading).</summary>
    internal (string Text, string Tip)? CorrectionFor(TestInputViewModel input)
    {
        if (!ShowCorrectedReadings || !input.IsNumeric || CorrectionInstrument is not { } instrument || string.IsNullOrWhiteSpace(input.Unit)) return null;
        var factors = InstrumentCorrectionFactors.Of(instrument);
        var numbers = input.Readings.Select(r => TestFormat.TryParse(r.Value, out var v) ? v : (double?)null).OfType<double>().ToList();
        var room = RoomConditionsNow();
        var conditions = new ReadingConditions(room?.TemperatureC, room?.PressureKPa, KvpOf(input.Entry));
        if (ReadingCorrection.Correct(numbers, input.Unit, factors, conditions) is not { } corrected) return null;
        var unit = ReadingCorrection.CorrectedUnit(input.Unit!, factors);
        var tip = $"{instrument.Name}: {corrected[0].FactorsText}";
        var warnings = corrected.SelectMany(c => c.Warnings).Distinct().ToList();
        if (warnings.Count > 0) tip += Environment.NewLine + string.Join(Environment.NewLine, warnings);
        return (ReadingCorrection.Text(corrected, unit), tip);
    }

    /// <summary>The tube voltage typed in the test (an input named kVp or in kV), for k_Q; null when it has none.</summary>
    private static double? KvpOf(TestEntryViewModel test)
    {
        foreach (var input in test.Inputs)
        {
            var id = input.Input.Id;
            var isKvp = id is "kvp" or "kv" or "kvNom" or "kvMeas" or "kvSet" || string.Equals(input.Unit?.Trim(), "kVp", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(input.Unit?.Trim(), "kV", StringComparison.OrdinalIgnoreCase);
            if (!isKvp) continue;
            if (TestFormat.TryParse(input.Value, out var typed)) return typed;
            if (TestFormat.TryParse(input.Target, out var target)) return target;
        }

        return null;
    }

    /// <summary>Shows the corrected values again (instruments, room conditions or the switch changed).</summary>
    internal void RefreshCorrections()
    {
        OnPropertyChanged(nameof(CorrectionInstrument));
        OnPropertyChanged(nameof(CorrectionSummary));
        OnPropertyChanged(nameof(HasCorrectionSummary));
        foreach (var input in Tests.SelectMany(t => t.Inputs)) input.RefreshCorrection();
        RefreshUncertainty();
    }
}
