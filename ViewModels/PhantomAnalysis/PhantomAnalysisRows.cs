using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.PhantomQa;
using Olympus.Simulation.Criteria;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.ViewModels.PhantomAnalysis;

/// <summary>A line read by eye: the app's suggestion and the value the user confirms.</summary>
public sealed partial class ManualRow(string test, string label, string unit, double? suggested, PhantomAnalysisViewModel owner) : ObservableObject
{
    public string Test { get; } = test;
    public string Label { get; } = label;
    public string Unit { get; } = unit;

    [ObservableProperty] private decimal? _value = suggested is { } s ? Math.Round((decimal)s, 2) : null;

    /// <summary>The step of the value box: whole spokes and meshes, 0.1 mm hole sizes, half-millimetre wire counts.</summary>
    public decimal Increment => IsCount ? 1m : Test == "high-contrast" ? 0.1m : 0.5m;
    /// <summary>Spokes and meshes are counted whole; other confirmed values keep up to two decimals.</summary>
    public string FormatString => IsCount ? "0" : "0.0#";
    private bool IsCount => Unit is "spokes" or "lines/in";
    [ObservableProperty] private bool _isConfirmed;

    [RelayCommand]
    private void Confirm()
    {
        if (Value is not { } v) return;
        IsConfirmed = true;
        owner.Confirm(Test, (double)v);
    }
}

/// <summary>A number the user types for an analysis (an air kerma, a delay, a threshold); applying it runs the analysis again.</summary>
public sealed partial class ParameterRow(AnalysisParameter parameter, double? value, bool isTyped, PhantomAnalysisViewModel owner) : ObservableObject
{
    public AnalysisParameter Parameter { get; } = parameter;
    public string Label => Parameter.Label + (Parameter.Unit.Length > 0 ? " (" + Parameter.Unit + ")" : string.Empty);
    public string Tip => Parameter.Tip;
    public decimal Minimum => (decimal)Parameter.Min;
    public decimal Maximum => (decimal)Parameter.Max;
    public decimal Increment => (decimal)Parameter.Step;

    /// <summary>The value in the box: what was typed, else the parameter's default, else empty (not set).</summary>
    [ObservableProperty] private decimal? _value = value is { } v ? (decimal)v : null;

    /// <summary>True once the user applied a number (a default alone is not "typed").</summary>
    [ObservableProperty] private bool _isApplied = isTyped;

    [RelayCommand]
    private void Apply()
    {
        IsApplied = Value is not null;
        owner.SetParameter(Parameter.Id, Value is { } v ? (double)v : null);
    }
}

