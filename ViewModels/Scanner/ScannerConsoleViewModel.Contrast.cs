using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Services.SimRad;

namespace Olympus_2.ViewModels.Scanner;

/// <summary>An option the injector card offers: its label and value.</summary>
public sealed record ScannerChoice<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

// The injector and the contrast timeline (D265): how much contrast, how fast, and when the scan starts after it; the timing decides the
// phase the body is imaged in.
public sealed partial class ScannerConsoleViewModel
{
    /// <summary>Monitoring scans for bolus tracking start this long after the injection, s, and repeat every <see cref="MonitoringEveryS"/> s.</summary>
    public const double MonitoringStartS = 8, MonitoringEveryS = 1.5;

    /// <summary>The study's own phase (from the Sim Rad study table), before the injector changes it.</summary>
    public ContrastPhase StudyPhase { get; private set; }

    /// <summary>False for a head study: the head is scanned with the head technique, without contrast (a head and neck angiogram has contrast).</summary>
    public bool CanUseContrast => Exam.Region != BodyRegion.Head;

    /// <summary>The Sim Rad study this exam scans as: a Sim Med order's own, else the practice study for its region.</summary>
    public string StudyKey => Exam.StudyKey ?? SimRadScannerScan.StudyKeyFor(Exam.Region.ToString());

    public IReadOnlyList<ScannerChoice<double>> ConcentrationOptions { get; } = new[]
    {
        new ScannerChoice<double>("300 mg I/mL", 300), new ScannerChoice<double>("350 mg I/mL", 350), new ScannerChoice<double>("370 mg I/mL", 370),
    };

    public IReadOnlyList<ScannerChoice<ScanTiming>> TimingOptions { get; } = new[]
    {
        new ScannerChoice<ScanTiming>("Bolus tracking", ScanTiming.BolusTracking), new ScannerChoice<ScanTiming>("Fixed delay", ScanTiming.FixedDelay),
    };

    public IReadOnlyList<ScannerChoice<BolusTrackingSite>> SiteOptions { get; } = new[]
    {
        new ScannerChoice<BolusTrackingSite>("Pulmonary trunk", BolusTrackingSite.PulmonaryTrunk),
        new ScannerChoice<BolusTrackingSite>("Descending aorta", BolusTrackingSite.DescendingAorta),
    };

    [ObservableProperty] private bool _useContrast;
    [ObservableProperty] private ScannerChoice<double>? _selectedConcentration;
    [ObservableProperty] private decimal _contrastVolumeMl;
    [ObservableProperty] private decimal _injectionRateMlPerS;
    [ObservableProperty] private decimal _salineMl;
    [ObservableProperty] private ScannerChoice<ScanTiming>? _selectedTiming;
    [ObservableProperty] private ScannerChoice<BolusTrackingSite>? _selectedSite;
    [ObservableProperty] private decimal _triggerThresholdHu;
    [ObservableProperty] private decimal _scanDelayS;

    [ObservableProperty] private string _injectionText = string.Empty;
    [ObservableProperty] private string _timingText = string.Empty;
    [ObservableProperty] private string _phaseText = string.Empty;
    [ObservableProperty] private bool _isTimingWarning;

    /// <summary>The bolus for the injector's settings, or null without contrast.</summary>
    public ContrastBolus? Bolus { get; private set; }

    /// <summary>When the scan starts and ends, s after the injection starts (0 and the scan time without contrast).</summary>
    public double ScanStartS { get; private set; }
    public double ScanEndS => ScanStartS + Plan.ScanTimeS;

    /// <summary>When the ROI reached the threshold (bolus tracking), or null.</summary>
    public double? TriggerS { get; private set; }

    /// <summary>The number of monitoring scans bolus tracking took (0 for a fixed delay or no trigger).</summary>
    public int MonitoringScans { get; private set; }

    /// <summary>The phase the scan images: from the timing with contrast, non-contrast without.</summary>
    public ContrastPhase ScanPhase { get; private set; }

    public bool IsBolusTracking => SelectedTiming?.Value == ScanTiming.BolusTracking;

    /// <summary>Sets the injector for the study: a CT angiogram tracks the pulmonary trunk; a contrast body study waits 70 s; else no contrast.</summary>
    private void InitContrast()
    {
        var study = Olympus_2.Models.SimMed.ImagingStudies.Find(StudyKey);
        StudyPhase = study is null || !CanUseContrast ? ContrastPhase.NonContrast : SimRadContrastPhases.For(study);
        var arterial = StudyPhase == ContrastPhase.Arterial;
        var injection = arterial ? ContrastInjection.Angiogram : ContrastInjection.RoutineBody;
        _timingSuspended = true;
        SelectedConcentration = ConcentrationOptions[1];
        ContrastVolumeMl = (decimal)injection.VolumeMl;
        InjectionRateMlPerS = (decimal)injection.RateMlPerS;
        SalineMl = (decimal)injection.SalineMl;
        SelectedTiming = arterial ? TimingOptions[0] : TimingOptions[1];
        SelectedSite = Exam.Region == BodyRegion.Chest ? SiteOptions[0] : SiteOptions[1];
        TriggerThresholdHu = 100;
        UseContrast = StudyPhase != ContrastPhase.NonContrast;
        _timingSuspended = false;
        RefreshTiming();
    }

    private bool _timingSuspended;

    partial void OnUseContrastChanged(bool value) => RefreshTiming();
    partial void OnSelectedConcentrationChanged(ScannerChoice<double>? value) => RefreshTiming();
    partial void OnContrastVolumeMlChanged(decimal value) => RefreshTiming();
    partial void OnInjectionRateMlPerSChanged(decimal value) => RefreshTiming();
    partial void OnSalineMlChanged(decimal value) => RefreshTiming();
    partial void OnTriggerThresholdHuChanged(decimal value) => RefreshTiming();
    partial void OnScanDelaySChanged(decimal value) => RefreshTiming();
    partial void OnSelectedSiteChanged(ScannerChoice<BolusTrackingSite>? value) => RefreshTiming();

    partial void OnSelectedTimingChanged(ScannerChoice<ScanTiming>? value)
    {
        // Each way of timing has its own usual delay: a few seconds after the trigger, or 70 s (portal venous) after the injection starts.
        ScanDelayS = value?.Value == ScanTiming.BolusTracking ? 5 : 70;
        OnPropertyChanged(nameof(IsBolusTracking));
        RefreshTiming();
    }

    /// <summary>Works out the timeline and the phase it gives; called when the injector or the plan changes.</summary>
    private void RefreshTiming()
    {
        if (_timingSuspended) return;
        var c = CultureInfo.CurrentCulture;
        TriggerS = null;
        MonitoringScans = 0;
        if (!UseContrast || !CanUseContrast)
        {
            Bolus = null;
            ScanStartS = 0;
            ScanPhase = ContrastPhase.NonContrast;
            InjectionText = string.Empty;
            TimingText = string.Empty;
            PhaseText = "Non-contrast";
            IsTimingWarning = false;
            OnPropertyChanged(nameof(Bolus));
            return;
        }
        var injection = new ContrastInjection(SelectedConcentration?.Value ?? 350, Math.Max(0, (double)ContrastVolumeMl), Math.Max(0.1, (double)InjectionRateMlPerS),
            Math.Max(0, (double)SalineMl));
        var bolus = new ContrastBolus(injection, Exam.WeightKg, Exam.AgeYears);
        Bolus = bolus;
        InjectionText = $"{injection.DurationS.ToString("0", c)} s · {injection.IodineG.ToString("0.#", c)} g I · {injection.IodineDeliveryRateGPerS.ToString("0.00", c)} g I/s";
        IsTimingWarning = false;
        if (IsBolusTracking)
        {
            var site = SelectedSite?.Value ?? BolusTrackingSite.DescendingAorta;
            TriggerS = bolus.TriggerS(site, (double)TriggerThresholdHu, MonitoringStartS, MonitoringEveryS);
            if (TriggerS is { } trig)
            {
                MonitoringScans = (int)Math.Round((trig - MonitoringStartS) / MonitoringEveryS) + 1;
                ScanStartS = trig + (double)ScanDelayS;
                TimingText = $"Trigger at {trig.ToString("0.0", c)} s ({MonitoringScans} monitoring scans), scan {ScanStartS.ToString("0", c)}–{ScanEndS.ToString("0", c)} s";
            }
            else
            {
                MonitoringScans = (int)Math.Round((90 - MonitoringStartS) / MonitoringEveryS) + 1;
                ScanStartS = 90 + (double)ScanDelayS;
                IsTimingWarning = true;
                TimingText = $"The ROI never reached {TriggerThresholdHu.ToString("0", c)} HU; the scan started by hand at {ScanStartS.ToString("0", c)} s.";
            }
        }
        else
        {
            ScanStartS = (double)ScanDelayS;
            TimingText = $"Scan {ScanStartS.ToString("0", c)}–{ScanEndS.ToString("0", c)} s after the injection starts";
        }
        var mid = (ScanStartS + ScanEndS) / 2;
        // A pulmonary angiogram targets the pulmonary arteries; every other study the aorta and what it feeds.
        var target = StudyPhase == ContrastPhase.Arterial && Exam.Region == BodyRegion.Chest
            ? BolusTrackingSite.PulmonaryTrunk : BolusTrackingSite.DescendingAorta;
        ScanPhase = bolus.PhaseAt(mid, target);
        var targetHu = bolus.HuAt(target, mid);
        PhaseText = $"{Phase(ScanPhase)} · {(target == BolusTrackingSite.PulmonaryTrunk ? "pulmonary trunk" : "aorta")} about {targetHu.ToString("0", c)} HU at mid-scan";
        if (ScanPhase == ContrastPhase.NonContrast)
        {
            IsTimingWarning = true;
            PhaseText = "Too early: the scan misses the bolus (it images as non-contrast)";
        }
        else if (StudyPhase != ContrastPhase.NonContrast && ScanPhase != StudyPhase)
        {
            IsTimingWarning = true;
            PhaseText += $"; this study wants the {SimRadContrastPhases.Words(StudyPhase)}";
        }
        OnPropertyChanged(nameof(Bolus));
    }

    private static string Phase(ContrastPhase p)
    {
        var w = SimRadContrastPhases.Words(p);
        return char.ToUpper(w[0], CultureInfo.CurrentCulture) + w[1..];
    }
}
