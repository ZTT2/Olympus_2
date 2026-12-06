using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Services.SimRad;

namespace Olympus_2.ViewModels.Scanner;

// The technique card (D279): the protocol, and the kV, reference mAs, dose modulation, rotation time, pitch, collimation, slice thickness
// and kernel it sets, which the trainee can change; the CTDIvol, DLP, SSDE, tube current and noise follow live.
public sealed partial class ScannerConsoleViewModel
{
    private bool _applying;

    /// <summary>The protocols the console offers for this exam: Sim Rad's own first, then the protocol manager's for the exam's region.</summary>
    [ObservableProperty] private IReadOnlyList<ScannerProtocol> _protocols = [];

    /// <summary>The protocol loaded; loading one sets the technique and the topogram.</summary>
    [ObservableProperty] private ScannerProtocol? _protocol;

    public IReadOnlyList<ScannerChoice<double>> KvOptions { get; } =
        CtTechnique.KvChoices.Select(v => new ScannerChoice<double>(v.ToString("0", CultureInfo.CurrentCulture) + " kV", v)).ToList();

    public IReadOnlyList<ScannerChoice<double>> RotationOptions { get; } =
        CtTechnique.RotationChoices.Select(v => new ScannerChoice<double>(v.ToString("0.0#", CultureInfo.CurrentCulture) + " s", v)).ToList();

    public IReadOnlyList<ScannerChoice<(int Rows, double RowMm)>> CollimationOptions { get; } =
        CtTechnique.CollimationChoices.Select(c => new ScannerChoice<(int, double)>(
            $"{c.Rows} × {c.RowMm.ToString("0.0##", CultureInfo.CurrentCulture)} mm", c)).ToList();

    public IReadOnlyList<ScannerChoice<CtKernelChoice>> KernelOptions { get; } =
    [
        new("Soft tissue", CtKernelChoice.SoftTissue), new("Head", CtKernelChoice.Head),
        new("Lung (sharp)", CtKernelChoice.Lung), new("Bone (sharp)", CtKernelChoice.Bone),
    ];

    [ObservableProperty] private ScannerChoice<double>? _selectedKv;
    [ObservableProperty] private decimal? _refMas;
    [ObservableProperty] private bool _doseModulation;
    [ObservableProperty] private ScannerChoice<double>? _selectedRotation;
    [ObservableProperty] private decimal? _pitch;
    [ObservableProperty] private ScannerChoice<(int Rows, double RowMm)>? _selectedCollimation;
    [ObservableProperty] private ScannerChoice<CtKernelChoice>? _selectedKernel;

    [ObservableProperty] private string _meanMaText = string.Empty;
    [ObservableProperty] private string _noiseText = string.Empty;
    [ObservableProperty] private bool _isNoisy;
    [ObservableProperty] private string? _techniqueWarning;
    [ObservableProperty] private string _phantomText = string.Empty;

    /// <summary>The technique as the card sets it now.</summary>
    public CtTechnique Technique
    {
        get
        {
            var b = Protocol?.Technique ?? CtTechnique.For(Exam.Region);
            var (rows, rowMm) = SelectedCollimation?.Value ?? (b.Rows, b.RowMm);
            return b with
            {
                Kv = SelectedKv?.Value ?? b.Kv,
                RefMas = RefMas is { } m ? (double)m : b.RefMas,
                Modulation = DoseModulation,
                RotationS = SelectedRotation?.Value ?? b.RotationS,
                Pitch = Pitch is { } p ? (double)p : b.Pitch,
                Rows = rows,
                RowMm = rowMm,
                SliceMm = SelectedSlice?.Mm ?? b.SliceMm,
                Kernel = SelectedKernel?.Value ?? b.Kernel,
            };
        }
    }

    /// <summary>The technique the loaded protocol sets (what the noise is compared with).</summary>
    public CtTechnique ProtocolTechnique => Protocol?.Technique ?? CtTechnique.For(Exam.Region);

    /// <summary>True when the technique differs from the protocol's.</summary>
    public bool TechniqueChanged => Technique != ProtocolTechnique;

    partial void OnProtocolChanged(ScannerProtocol? value)
    {
        if (value is null) return;
        _applying = true;
        try
        {
            var t = value.Technique;
            SelectedKv = KvOptions.MinBy(o => Math.Abs(o.Value - t.Kv));
            RefMas = (decimal)t.RefMas;
            DoseModulation = t.Modulation;
            SelectedRotation = RotationOptions.MinBy(o => Math.Abs(o.Value - t.RotationS));
            Pitch = (decimal)Math.Round(t.Pitch, 2);
            SelectedCollimation = CollimationOptions.FirstOrDefault(o => o.Value.Rows == t.Rows) ?? CollimationOptions[2];
            SelectedSlice = SliceOptions.MinBy(o => Math.Abs(o.Mm - t.SliceMm));
            SelectedKernel = KernelOptions.First(o => o.Value == t.Kernel);
            ApplyTopogramSetting(value.Topogram);
        }
        finally
        {
            _applying = false;
        }
        RefreshPlan();
    }

    partial void OnSelectedKvChanged(ScannerChoice<double>? value) => TechniqueEdited();
    partial void OnRefMasChanged(decimal? value) => TechniqueEdited();
    partial void OnDoseModulationChanged(bool value) => TechniqueEdited();
    partial void OnSelectedRotationChanged(ScannerChoice<double>? value) => TechniqueEdited();
    partial void OnPitchChanged(decimal? value) => TechniqueEdited();
    partial void OnSelectedCollimationChanged(ScannerChoice<(int Rows, double RowMm)>? value) => TechniqueEdited();
    partial void OnSelectedKernelChanged(ScannerChoice<CtKernelChoice>? value) => TechniqueEdited();

    private void TechniqueEdited()
    {
        if (!_applying) RefreshPlan();
    }

    /// <summary>Puts the loaded protocol's technique back.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ResetTechnique()
    {
        if (Protocol is { } p) OnProtocolChanged(p);
    }

    /// <summary>The technique card's live values (called with the plan's).</summary>
    private void RefreshTechnique()
    {
        var c = CultureInfo.CurrentCulture;
        var t = Technique;
        var d = EffectiveDiameterCm;
        PhantomText = t.HeadPhantom ? "16 cm head phantom" : "32 cm body phantom";
        MeanMaText = $"{t.MeanMa(d).ToString("0", c)} mA" + (t.Modulation ? " (mean, modulated)" : "");
        var noise = t.NoiseRelativeTo(ProtocolTechnique, d);
        NoiseText = $"{noise.ToString("0.00", c)} × the protocol's";
        IsNoisy = noise > 1.3;
        TechniqueWarning = t.Problem()
            ?? (t.AtTubeLimit(d) ? $"The tube is at its limit ({CtTechnique.TubeMaxMa:0} mA) for this patient: lower the pitch or slow the rotation, or the images will be noisier than asked." : null)
            ?? (IsNoisy ? "Noisier than the protocol: thin slices, a sharp kernel or less mAs. Check that this is what the study needs." : null);
        OnPropertyChanged(nameof(TechniqueChanged));
        StartScanCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The technique as the image engine takes it: kV, the effective mAs against Sim Rad's own protocol, and the kernel.</summary>
    public SimRadScanTechnique EngineTechnique()
    {
        var t = Technique;
        var d = EffectiveDiameterCm;
        var reference = CtTechnique.For(Exam.Region);
        var factor = t.EffectiveMas(d) / Math.Max(1e-6, reference.EffectiveMas(d));
        FbpKernel kernel = t.Kernel switch
        {
            CtKernelChoice.Head => FbpKernel.HeadStandard,
            CtKernelChoice.Lung or CtKernelChoice.Bone => FbpKernel.Bone,
            _ => FbpKernel.Standard,
        };
        return new SimRadScanTechnique(t.Kv, factor, kernel);
    }
}
