using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Paste readings from a meter log (SHD.13): readings matched to the selected barrier's points by order.</summary>
public partial class ShieldingVerificationEditorViewModel
{
    /// <summary>The paste box shows (toggled by "Paste Meter Log").</summary>
    [ObservableProperty] private bool _showMeterLog;

    /// <summary>The pasted log: a CSV export or a column of numbers.</summary>
    [ObservableProperty] private string? _meterLogText;

    /// <summary>Fill the open readings instead of the shielded ones.</summary>
    [ObservableProperty] private bool _meterLogOpenReadings;

    /// <summary>Also replace readings already typed (off: only empty points are filled).</summary>
    [ObservableProperty] private bool _meterLogReplace;

    /// <summary>"6 readings filled; 2 lines skipped.", after Apply.</summary>
    [ObservableProperty] private string? _meterLogMessage;

    [RelayCommand]
    private void ApplyMeterLog()
    {
        if (IsReadOnly || SelectedBarrier is not { } barrier) return;
        var log = MeterImport.ParseLog(MeterLogText ?? "");
        var targets = barrier.Points
            .Where(p => MeterLogReplace || (MeterLogOpenReadings ? p.Point.OpenReading : p.Point.ShieldedReading) is null)
            .ToList();
        var count = System.Math.Min(targets.Count, log.Values.Count);
        for (var i = 0; i < count; i++)
        {
            var text = log.Values[i].ToString("0.#####", CultureInfo.CurrentCulture);
            if (MeterLogOpenReadings) targets[i].OpenReadingText = text;
            else targets[i].ShieldedReadingText = text;
        }

        var parts = new System.Collections.Generic.List<string> { $"{count.Plural("reading")} filled" };
        if (log.Values.Count > count) parts.Add($"{(log.Values.Count - count).Plural("reading")} left over (no empty point)");
        if (log.Warnings.Count > 0) parts.Add($"{log.Warnings.Count.Plural("line")} skipped: {log.Warnings[0]}");
        if (log.Unit is { } unit && !string.IsNullOrWhiteSpace(_v.ReadingUnit) &&
            !string.Equals(unit.Trim(), _v.ReadingUnit.Trim(), System.StringComparison.OrdinalIgnoreCase))
            parts.Add($"the log is in {unit}, the survey in {_v.ReadingUnit}");
        MeterLogMessage = string.Join("; ", parts) + ".";
        if (count > 0) MeterLogText = null;
    }
}
