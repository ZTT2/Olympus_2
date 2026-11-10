using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>One row of the inputs grid in the test form: an editable view of a <see cref="SuiteInput"/>.</summary>
public sealed class InputRowViewModel : ObservableObject
{
    private readonly Action _changed;

    /// <summary>The suite input this row edits.</summary>
    public SuiteInput Input { get; }

    /// <summary>Creates a row; <paramref name="changed"/> runs after every edit.</summary>
    public InputRowViewModel(SuiteInput input, Action changed)
    {
        Input = input;
        _changed = changed;
    }

    /// <summary>The input id, the name a formula variable uses.</summary>
    public string Id
    {
        get => Input.Id;
        set { if (Input.Id == value) return; Input.Id = value ?? string.Empty; OnPropertyChanged(); _changed(); }
    }

    /// <summary>The label shown to the tester.</summary>
    public string Label
    {
        get => Input.Label;
        set { if (Input.Label == value) return; Input.Label = value ?? string.Empty; OnPropertyChanged(); _changed(); }
    }

    /// <summary>The unit, or empty.</summary>
    public string Unit
    {
        get => Input.Unit ?? string.Empty;
        set
        {
            var v = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (Input.Unit == v) return;
            Input.Unit = v;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>
    /// The readings rule: "1" (stored as null), a fixed count "2" to "20", or "n" for as many as entered. Anything else is
    /// stored as typed so the validator can report it.
    /// </summary>
    public string Readings
    {
        get => Input.ReadingRule;
        set
        {
            var text = (value ?? string.Empty).Trim();
            var v = text.Length == 0 || text == "1" ? null : string.Equals(text, "n", StringComparison.OrdinalIgnoreCase) ? "n" : text;
            if (Input.Readings == v) return;
            Input.Readings = v;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ReadingsProblem));
            _changed();
        }
    }

    /// <summary>The readings rules offered in the grid's drop-down; a fixed count may also be typed.</summary>
    public static IReadOnlyList<string> ReadingsChoices { get; } = new[] { "1", "2", "3", "5", "10", "n" };

    /// <summary>Why the readings rule is not usable ("1", "2" to "20" or "n"); empty when it is.</summary>
    public string ReadingsProblem =>
        Input.IsOpenEnded || (Input.FixedReadingCount is >= 1 and <= 20)
            ? string.Empty
            : $"Readings must be 1, a count from 2 to 20, or n (not '{Input.ReadingRule}').";

    /// <summary>The symbol the typeset formula shows for this input (Typst math); empty means the id.</summary>
    public string Symbol
    {
        get => Input.Symbol ?? string.Empty;
        set
        {
            var v = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (Input.Symbol == v) return;
            Input.Symbol = v;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>The target as text (invariant culture); empty means no target.</summary>
    public string Nominal
    {
        get => Input.Nominal?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        set
        {
            double? v = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
            if (Input.Nominal == v) return;
            Input.Nominal = v;
            OnPropertyChanged();
            _changed();
        }
    }
}
