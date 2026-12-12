using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels.SimMed;

/// <summary>One vital's alarm limits in Run › Alarm limits (SMD.01): low and high, changed live.</summary>
public sealed partial class AlarmLimitRow(AlarmLimit limit, Action changed) : ObservableObject
{
    public AlarmVital Vital { get; } = limit.Vital;

    public string Name { get; } = MonitorAlarms.Name(limit.Vital);

    [ObservableProperty] private decimal? _low = limit.Low;
    [ObservableProperty] private decimal? _high = limit.High;

    partial void OnLowChanged(decimal? value) => changed();
    partial void OnHighChanged(decimal? value) => changed();

    /// <summary>The limit as set; an empty field keeps the default's value.</summary>
    public AlarmLimit Build(AlarmLimit fallback) =>
        new(Vital, Low is { } l ? (int)Math.Round(l) : fallback.Low, High is { } h ? (int)Math.Round(h) : fallback.High);
}
