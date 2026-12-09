using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A parameter the series can sweep, with its limits on this study's unit.</summary>
public sealed record SeriesParameterChoice(SeriesParameter Parameter, double Min, double Max)
{
    public string Name => AcquisitionSeries.Name(Parameter);

    public override string ToString() => Name;
}

/// <summary>The answer of Acquire a Series…: the parameter and its values.</summary>
public sealed record SeriesAnswer(SeriesParameter Parameter, IReadOnlyList<double> Values);

/// <summary>
/// Acquire a Series… (SRD-09): a short one-question dialog from a Draft's ⋯: the parameter (kV, mAs, IR strength) and its values; Acquire
/// Series makes one Draft per value and queues them one after another. Nothing else of the set-up is edited here.
/// </summary>
public sealed partial class AcquireSeriesViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly StudySettings _settings;

    /// <param name="settings">The source Draft's set-up (each study is it with one value changed).</param>
    /// <param name="kvMin">The unit's lowest tube voltage, kV.</param>
    /// <param name="kvMax">The unit's highest tube voltage, kV.</param>
    public AcquireSeriesViewModel(StudySettings settings, double kvMin, double kvMax, DialogManager? dialog = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _dialog = dialog;
        Parameters =
        [
            new(SeriesParameter.Kv, kvMin, kvMax),
            new(SeriesParameter.MAs, StudySetupViewModel.MinMAs, StudySetupViewModel.MaxMAs),
            new(SeriesParameter.IrStrength, 1, 5),
        ];
        _selectedParameter = Parameters[0];
        _valuesText = ExampleValues(Parameters[0]);
        Validate();
    }

    public string DialogTitle => "Acquire a Series";

    public string Subtitle => "Makes one Draft per value, with the rest of the set-up as this study's, and queues them one after another.";

    public IReadOnlyList<SeriesParameterChoice> Parameters { get; }

    [ObservableProperty] private SeriesParameterChoice _selectedParameter;

    [ObservableProperty] private string _valuesText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcquireSeriesCommand))]
    private string? _validationMessage;

    /// <summary>"Makes 4 Drafts: 80 kV, 100 kV, 120 kV, 140 kV." for valid values; empty otherwise.</summary>
    [ObservableProperty] private string _previewText = string.Empty;

    /// <summary>The chosen parameter and values once Acquire Series was pressed; null otherwise.</summary>
    public SeriesAnswer? Result { get; private set; }

    /// <summary>"Values, separated by commas (80 to 140)".</summary>
    public string ValuesLabel => string.Create(CultureInfo.CurrentCulture, $"Values, separated by commas ({SelectedParameter.Min:0.#} to {SelectedParameter.Max:0.#})");

    partial void OnSelectedParameterChanged(SeriesParameterChoice value)
    {
        ValuesText = ExampleValues(value);
        OnPropertyChanged(nameof(ValuesLabel));
        Validate();
    }

    partial void OnValuesTextChanged(string value) => Validate();

    /// <summary>A starting list: kV 80, 100, 120, 140 within the unit's limits; mAs half, once and twice the study's; strength 1 to 5.</summary>
    internal string ExampleValues(SeriesParameterChoice choice)
    {
        IEnumerable<double> values = choice.Parameter switch
        {
            SeriesParameter.Kv => new double[] { 80, 100, 120, 140 }.Where(v => v >= choice.Min && v <= choice.Max),
            SeriesParameter.MAs => new[] { _settings.MAs / 2, _settings.MAs, _settings.MAs * 2 }.Select(v => Math.Round(v)).Where(v => v >= choice.Min && v <= choice.Max),
            _ => [1, 2, 3, 4, 5],
        };
        return string.Join(", ", values.Distinct().Select(v => v.ToString("0.#", CultureInfo.CurrentCulture)));
    }

    private IReadOnlyList<double>? Validate()
    {
        var choice = SelectedParameter;
        if (AcquisitionSeries.Problem(choice.Parameter, _settings) is { } problem)
        {
            ValidationMessage = problem;
            PreviewText = string.Empty;
            return null;
        }
        var values = AcquisitionSeries.Parse(ValuesText, choice.Parameter, choice.Min, choice.Max, out var parseProblem);
        ValidationMessage = parseProblem;
        PreviewText = values is null ? string.Empty : AcquisitionSeries.PreviewText(choice.Parameter, values);
        return values;
    }

    private bool CanAcquireSeries() => ValidationMessage is null;

    /// <summary>Acquire Series (the dialog's Primary): keeps <see cref="Result"/> and closes.</summary>
    [RelayCommand(CanExecute = nameof(CanAcquireSeries))]
    private void AcquireSeries()
    {
        if (Validate() is not { } values) return;
        Result = new SeriesAnswer(SelectedParameter.Parameter, values);
        _dialog?.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        _dialog?.Close(this);
    }
}
