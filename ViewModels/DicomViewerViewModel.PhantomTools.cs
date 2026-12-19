using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus.PhantomQa;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

/// <summary>A phantom analysis on the ribbon's Analysis tab: one tile per analyzer, with a short label and the modality it reads.</summary>
public sealed record PhantomToolOption(IPhantomAnalyzer Analyzer, string Label, LucideIconKind Icon)
{
    public string ToolTipText => $"{Analyzer.Name}: finds the phantom in a {Analyzer.Modality} series and measures it (the QA tab shows the results)";
}

public partial class DicomViewerViewModel
{
    /// <summary>The ribbon's Analysis tab: a tile per phantom analysis, in the order <see cref="PhantomAnalyzers.All"/> lists them.</summary>
    public IReadOnlyList<PhantomToolOption> PhantomTools { get; } = PhantomAnalyzers.All.Select(ToolFor).ToList();

    private static PhantomToolOption ToolFor(IPhantomAnalyzer analyzer) => analyzer.Id switch
    {
        Olympus.PhantomQa.Ct.AcrCt464Analyzer.AnalyzerId => new(analyzer, "ACR CT", LucideIconKind.ScanLine),
        Olympus.PhantomQa.Ct.WaterCtAnalyzer.AnalyzerId => new(analyzer, "Water CT", LucideIconKind.Droplet),
        Olympus.PhantomQa.Mr.AcrMriLargeAnalyzer.AnalyzerId => new(analyzer, "ACR MRI", LucideIconKind.Magnet),
        Olympus.PhantomQa.Xray.AcrMammoAnalyzer.AnalyzerId => new(analyzer, "ACR mammo", LucideIconKind.ScanSearch),
        Olympus.PhantomQa.Xray.FlatFieldAnalyzer.AnalyzerId => new(analyzer, "Flat field", LucideIconKind.Square),
        Olympus.PhantomQa.Xray.LightFieldAnalyzer.AnalyzerId => new(analyzer, "Light field", LucideIconKind.Crop),
        Olympus.PhantomQa.Xray.DetectorDqeAnalyzer.AnalyzerId => new(analyzer, "Field DQE", LucideIconKind.ChartSpline),
        Olympus.PhantomQa.Xray.BadPixelAnalyzer.AnalyzerId => new(analyzer, "Bad pixels", LucideIconKind.Grid3x3),
        Olympus.PhantomQa.Xray.LagGhostAnalyzer.AnalyzerId => new(analyzer, "Lag and ghost", LucideIconKind.Ghost),
        Olympus.PhantomQa.Xray.GridAnalyzer.AnalyzerId => new(analyzer, "Grid", LucideIconKind.Grid2x2),
        Olympus.PhantomQa.Fluoro.FluoroAnalyzer.AnalyzerId => new(analyzer, $"Fluoro {analyzer.Modality}", LucideIconKind.Radiation),
        Olympus.PhantomQa.Us.UltrasoundAnalyzer.AnalyzerId => new(analyzer, "Ultrasound", LucideIconKind.AudioWaveform),
        Olympus.PhantomQa.Nm.GammaFloodAnalyzer.AnalyzerId => new(analyzer, "Gamma flood", LucideIconKind.Square),
        Olympus.PhantomQa.Nm.AcrPetAnalyzer.AnalyzerId => new(analyzer, "ACR PET", LucideIconKind.Target),
        Olympus.PhantomQa.Nm.NemaIqPetAnalyzer.AnalyzerId => new(analyzer, "NEMA PET IQ", LucideIconKind.Circle),
        Olympus.PhantomQa.Nm.RegistrationAnalyzer.AnalyzerId => new(analyzer, "PET/CT reg.", LucideIconKind.Layers),
        Olympus.PhantomQa.Ct.CatphanAnalyzer.AnalyzerId => new(analyzer, "Catphan", LucideIconKind.Disc3),
        Olympus.PhantomQa.Mr.CoilElementAnalyzer.AnalyzerId => new(analyzer, "Coil elements", LucideIconKind.Antenna),
        Olympus.PhantomQa.Mr.RfInterferenceAnalyzer.AnalyzerId => new(analyzer, "RF screen", LucideIconKind.Radio),
        Olympus.PhantomQa.Mr.FbirnAnalyzer.AnalyzerId => new(analyzer, "fMRI stability", LucideIconKind.Brain),
        _ => new(analyzer, analyzer.Name, LucideIconKind.Crosshair),
    };

    /// <summary>
    /// A phantom analysis tile (or the Show QA tab tile, with no tool): opens the side panel's QA tab, which analyses the active pane's
    /// series, as the tile's phantom when it reads that series. A tile for another modality says which series it needs.
    /// </summary>
    [RelayCommand]
    private void RunPhantomAnalysis(PhantomToolOption? tool)
    {
        SelectedSideTab = SidePanelTab.PhantomAnalysis;
        if (tool is null) return;

        var modality = ActivePane?.Series?.Modality;
        if (ActivePane?.Series is null)
        {
            NotifyUser("Phantom analysis", $"Open a {tool.Analyzer.Modality} series of the phantom first.", success: false);
            return;
        }

        if (!tool.Analyzer.Reads(modality))
        {
            NotifyUser("Phantom analysis", $"{tool.Label} reads {tool.Analyzer.Modality} series; this one is {modality ?? "of no modality"}.", success: false);
            return;
        }

        if (PhantomAnalysis.Analyzers.FirstOrDefault(a => a.Id == tool.Analyzer.Id) is { } analyzer
            && !ReferenceEquals(PhantomAnalysis.SelectedAnalyzer, analyzer))
            PhantomAnalysis.SelectedAnalyzer = analyzer;
    }
}
