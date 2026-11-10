using System;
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
