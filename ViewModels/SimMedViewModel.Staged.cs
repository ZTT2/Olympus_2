using System;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>One vital in Run's Vitals panel compared with the monitor (SMD-08): changed, and what the monitor has now.</summary>
public sealed partial class SimMedStagedVital : ObservableObject
{
    [ObservableProperty] private bool _isChanged;
    [ObservableProperty] private string _nowText = string.Empty;

    internal void Set(bool staged, decimal? field, double monitor, string format)
    {
        IsChanged = staged && (field is not { } f || Math.Abs((double)f - monitor) > 0.049);
        NowText = "now " + monitor.ToString(format, CultureInfo.CurrentCulture);
    }
}

/// <summary>Staged vitals (SMD-08): which fields differ from what the monitor is moving towards, and by how much.</summary>
public sealed partial class SimMedViewModel
{
    public SimMedStagedVital HeartRateStage { get; } = new();
    public SimMedStagedVital RespiratoryRateStage { get; } = new();
    public SimMedStagedVital SpO2Stage { get; } = new();
    public SimMedStagedVital EtCo2Stage { get; } = new();
    public SimMedStagedVital TemperatureStage { get; } = new();
    public SimMedStagedVital ArtSystolicStage { get; } = new();
    public SimMedStagedVital ArtDiastolicStage { get; } = new();
    public SimMedStagedVital CvpStage { get; } = new();
    public SimMedStagedVital NibpSystolicStage { get; } = new();
    public SimMedStagedVital NibpDiastolicStage { get; } = new();

    /// <summary>How many fields differ from the monitor.</summary>
    [ObservableProperty] private int _stagedCount;

    /// <summary>"3 changes not on the monitor", for the Vitals panel's warn pill.</summary>
    public string StagedText => StagedCount == 1 ? "1 change not on the monitor" : $"{StagedCount} changes not on the monitor";

    public bool HasStaged => IsDirty && StagedCount > 0;

    /// <summary>Beside Send to Patient: "over 30 s", or "at once".</summary>
    public string SendOverText => SelectedTransition.Seconds <= 0 ? "at once" : SelectedTransition.Name.ToLowerInvariant();

    partial void OnStagedCountChanged(int value)
    {
        OnPropertyChanged(nameof(StagedText));
        OnPropertyChanged(nameof(HasStaged));
    }

    partial void OnIsDirtyChanged(bool value)
    {
        UpdateStaged();
        OnPropertyChanged(nameof(HasStaged));
    }

    partial void OnSelectedTransitionChanged(VitalsTransition value) => OnPropertyChanged(nameof(SendOverText));

    /// <summary>Compares every field with the vitals the monitor is moving towards.</summary>
    internal void UpdateStaged()
    {
        var t = Monitor.Target;
        HeartRateStage.Set(IsDirty, HeartRate, t.HeartRate, "0");
        RespiratoryRateStage.Set(IsDirty, RespiratoryRate, t.RespiratoryRate, "0");
        SpO2Stage.Set(IsDirty, SpO2, t.SpO2, "0");
        EtCo2Stage.Set(IsDirty, EtCo2, t.EtCo2, "0");
        TemperatureStage.Set(IsDirty, Temperature, t.Temperature, "0.0");
        ArtSystolicStage.Set(IsDirty, ArtSystolic, t.ArtSystolic, "0");
        ArtDiastolicStage.Set(IsDirty, ArtDiastolic, t.ArtDiastolic, "0");
        CvpStage.Set(IsDirty, Cvp, t.Cvp, "0");
        NibpSystolicStage.Set(IsDirty, NibpSystolic, t.NibpSystolic, "0");
        NibpDiastolicStage.Set(IsDirty, NibpDiastolic, t.NibpDiastolic, "0");
        StagedCount = new[]
        {
            HeartRateStage, RespiratoryRateStage, SpO2Stage, EtCo2Stage, TemperatureStage, ArtSystolicStage, ArtDiastolicStage, CvpStage,
            NibpSystolicStage, NibpDiastolicStage
        }.Count(s => s.IsChanged);
    }
}
