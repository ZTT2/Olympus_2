using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One value a calculator asks for: a number, a choice, a day, or two numbers side by side (a filter and its reading).</summary>
public sealed partial class CalculatorField : ObservableObject
{
    public CalculatorField(string label, string? unit = null, string? text = null)
    {
        Label = label;
        Unit = unit;
        _text = text;
    }

    public string Label { get; }

    /// <summary>The measurement unit shown after the label; null for none.</summary>
    public string? Unit { get; }

    public string Caption => Unit is null ? Label : $"{Label} ({Unit})";

    public string? Hint { get; init; }

    /// <summary>What can be chosen; null for a typed field.</summary>
    public IReadOnlyList<string>? Options { get; init; }

    /// <summary>A day is asked for (<see cref="Date"/>).</summary>
    public bool IsDate { get; init; }

    /// <summary>The caption of the second number of a pair; null for a single field.</summary>
    public string? SecondCaption { get; init; }

    public bool IsChoice => Options is not null;
    public bool IsPair => SecondCaption is not null;
    public bool IsText => !IsChoice && !IsDate;

    [ObservableProperty] private string? _text;
    [ObservableProperty] private string? _secondText;
    [ObservableProperty] private DateTime? _date;

    /// <summary>The typed number; null when empty or not a number.</summary>
    public double? Number => Parse(Text);

    public double? SecondNumber => Parse(SecondText);

    public bool IsEmpty => string.IsNullOrWhiteSpace(Text) && string.IsNullOrWhiteSpace(SecondText) && Date is null;

    /// <summary>Something is typed that does not read as a number.</summary>
    public bool IsWrong => IsText && (Wrong(Text) || Wrong(SecondText)) && !AllowsText;

    /// <summary>The text is not a number (a time of day).</summary>
    public bool AllowsText { get; init; }

    private static bool Wrong(string? text) => !string.IsNullOrWhiteSpace(text) && Parse(text) is null;
    private static double? Parse(string? text) => TestFormat.TryParse(text, out var value) && double.IsFinite(value) ? value : null;
}

/// <summary>One answer of a calculator; <see cref="Value"/> is rounded as shown, and that number is what goes into the reading.</summary>
public sealed record CalculatorResult(string Label, double Value, string? Unit)
{
    public string ValueText => $"{Value.ToString(CultureInfo.CurrentCulture)} {Unit}".Trim();

    /// <summary>An answer rounded to five significant figures.</summary>
    public static CalculatorResult Of(string label, double value, string? unit) => new(label, Round(value), unit);

    internal static double Round(double value)
    {
        if (value == 0 || !double.IsFinite(value)) return value;
        var decimals = 4 - (int)Math.Floor(Math.Log10(Math.Abs(value)));
        return decimals is < 0 or > 15 ? double.Parse(value.ToString("G5", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) : Math.Round(value, decimals);
    }
}

/// <summary>What a calculator worked out: its answers, or why there is none yet.</summary>
public sealed record CalculatorAnswer(IReadOnlyList<CalculatorResult> Results, string? Problem = null)
{
    public static CalculatorAnswer Waiting(string problem) => new(Array.Empty<CalculatorResult>(), problem);
}

/// <summary>One calculator of the drawer: its fields, the formula in words and its live answers.</summary>
public sealed partial class CalculatorViewModel : ObservableObject
{
    private readonly Func<IReadOnlyList<CalculatorField>, CalculatorAnswer> _solve;
    private readonly Func<CalculatorField>? _nextRow;
    private readonly int _maxFields;

    /// <param name="nextRow">Makes one more pair row when the last one is filled (attenuation readings); null for a fixed set of fields.</param>
    public CalculatorViewModel(string name, string formula, IEnumerable<CalculatorField> fields,
        Func<IReadOnlyList<CalculatorField>, CalculatorAnswer> solve, Func<CalculatorField>? nextRow = null, int maxFields = 12)
    {
        (Name, Formula, _solve, _nextRow, _maxFields) = (name, formula, solve, nextRow, maxFields);
        foreach (var field in fields) Add(field);
        Refresh();
    }

    public string Name { get; }

    /// <summary>The formula, shown under the name.</summary>
    public string Formula { get; }

    public ObservableCollection<CalculatorField> Fields { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasResults))]
    private IReadOnlyList<CalculatorResult> _results = Array.Empty<CalculatorResult>();

    public bool HasResults => Results.Count > 0;

    /// <summary>What is still missing or wrong; null with an answer.</summary>
    [ObservableProperty] private string? _problem;

    public override string ToString() => Name;

    private void Add(CalculatorField field)
    {
        Fields.Add(field);
        field.PropertyChanged += OnFieldChanged;
    }

    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_nextRow is not null && Fields[^1] is { Number: not null, SecondNumber: not null } && Fields.Count < _maxFields) Add(_nextRow());
        Refresh();
    }

    private void Refresh()
    {
        var wrong = Fields.FirstOrDefault(f => f.IsWrong);
        var answer = wrong is not null ? CalculatorAnswer.Waiting($"{wrong.Label}: enter a number.") : _solve(Fields);
        Results = answer.Results.Any(r => !double.IsFinite(r.Value)) ? Array.Empty<CalculatorResult>() : answer.Results;
        Problem = Results.Count > 0 ? answer.Problem : answer.Problem ?? "These values give no answer.";
    }
}

/// <summary>
/// The physics calculators drawer of the testing dialog (Q12, glossary "Physics calculators"): the calculators, the one shown, and
/// "Put in focused reading", which enters an answer in the focused reading as Send to reading does.
/// </summary>
public sealed partial class CalculatorsViewModel : ObservableObject
{
    private readonly Func<FocusedReadingService> _readings;

    public CalculatorsViewModel(Func<FocusedReadingService> readings)
    {
        _readings = readings;
        Calculators = PhysicsCalculators.Create();
        _selected = Calculators[0];
    }

    public IReadOnlyList<CalculatorViewModel> Calculators { get; }

    [ObservableProperty] private CalculatorViewModel _selected;

    partial void OnSelectedChanged(CalculatorViewModel value) => Message = null;

    /// <summary>Where an answer goes: "Goes into Output › Dose, reading 2", or how to choose a reading.</summary>
    public string TargetText => _readings().Current is { CanFill: true } target ? $"Goes into {target.Description}" : "Click a reading in the test, then put the answer there.";

    /// <summary>What the last Put did, or why it could not.</summary>
    [ObservableProperty] private string? _message;

    public bool CanPut => _readings().CanSend;

    /// <summary>The drawer is shown: it follows the focused reading until <see cref="Detach"/>.</summary>
    public void Attach()
    {
        Detach();
        _attached = _readings();
        _attached.Changed += OnReadingChanged;
        OnReadingChanged();
    }

    public void Detach()
    {
        if (_attached is not null) _attached.Changed -= OnReadingChanged;
        _attached = null;
    }

    private FocusedReadingService? _attached;

    private void OnReadingChanged()
    {
        OnPropertyChanged(nameof(TargetText));
        OnPropertyChanged(nameof(CanPut));
        PutInReadingCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Enters the answer in the focused reading, in that reading's measurement unit (mGy into a µGy box moves the decimal point). An answer of
    /// another quantity (kV into a dose box) is refused with the reason.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPut))]
    private void PutInReading(CalculatorResult? result)
    {
        if (result is null || _readings().Current is not { CanFill: true } target) return;
        var value = result.Value;
        if (!string.IsNullOrWhiteSpace(result.Unit) && !string.IsNullOrWhiteSpace(target.Unit))
        {
            var check = MeasurementUnits.Compare(result.Unit, target.Unit);
            var known = MeasurementUnits.IsKnown(result.Unit) || MeasurementUnits.IsKnown(target.Unit);
            if (check.Fit == UnitFit.Refuse && known)
            {
                Message = $"Not entered: the answer is in {result.Unit} and the reading is in {target.Unit}.";
                return;
            }

            if (check.Fit == UnitFit.Convert)
            {
                if (!MeasurementUnits.TryShift(value, check.Shift, out var shifted)) return;
                value = (double)shifted;
            }
        }

        if (_readings().Send(value, $"{Selected.Name}, {result.Label}", "From the calculator") is { } sent)
            Message = $"Entered {sent.Text} in {sent.Filled.Description}.";
    }
}
