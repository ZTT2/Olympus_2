using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// One input of a test: a reading (or several, for a multi-reading input) or a checklist item. A single-reading input has
/// one <see cref="ReadingViewModel"/>; a fixed-count input has that many; an "n" input has one box more than it has
/// filled, up to <see cref="ReadingKeys.MaxOpenReadings"/>.
/// </summary>
public partial class TestInputViewModel : ObservableObject, IReadingEntrySource
{
    private readonly TestEntryViewModel _entry;

    public TestInputViewModel(TestEntryViewModel entry, TestDefinition test, TestInput input,
        IReadOnlyDictionary<string, string?> stored, bool isFirst = false, bool? hasTarget = null, SuiteInput? suiteInput = null)
    {
        _entry = entry;
        IsFirst = isFirst;
        Input = input;
        IsChecklist = test.IsChecklist;
        HasTarget = hasTarget ?? test.HasTargets;
        // A checklist item is always a single answer.
        SuiteInput = IsChecklist ? null : suiteInput;
        _target = stored.TryGetValue(TestEvaluator.TargetKey(input.Id), out var t) && !string.IsNullOrWhiteSpace(t)
            ? t
            : input.Nominal?.ToString(CultureInfo.CurrentCulture);

        if (SuiteInput is { IsMultiReading: true } multi)
        {
            var slots = ReadingKeys.ReadList(multi, stored);
            for (var i = 0; i < slots.Count; i++) Readings.Add(new ReadingViewModel(this, i + 1, slots[i]));
            if (Readings.Count == 0) Readings.Add(new ReadingViewModel(this, 1, null));
            if (IsOpenEnded && !IsReadOnly) KeepOneEmptyReading();
        }
        else
        {
            Readings.Add(new ReadingViewModel(this, 1, stored.TryGetValue(input.Id, out var v) ? v : null));
        }
    }

    public TestInput Input { get; }

    /// <summary>The suite input behind this one, with its reading rule; null on the protocol path and for a checklist item.</summary>
    public SuiteInput? SuiteInput { get; }

    /// <summary>One reading box per slot, in order. A single-reading input has exactly one.</summary>
    public ObservableCollection<ReadingViewModel> Readings { get; } = new();

    /// <summary>True when the input takes more than one reading (a fixed count or "n").</summary>
    public bool IsMultiReading => SuiteInput?.IsMultiReading == true;

    /// <summary>True for an "n" input: as many readings as are entered, up to 50.</summary>
    public bool IsOpenEnded => SuiteInput?.IsOpenEnded == true;

    /// <summary>The test this reading belongs to (its live result and limits are shown beside the first reading).</summary>
    public TestEntryViewModel Entry => _entry;

    /// <summary>The first reading of its test: the result, limits and previous value are shown on this row.</summary>
    public bool IsFirst { get; }

    public string Label => Input.Label;
    public string? Unit => Input.Unit;

    /// <summary>"Mean CT number (HU)": the label of the reading box on a one-row test card.</summary>
    public string LabelWithUnit => string.IsNullOrWhiteSpace(Unit) ? Label : $"{Label} ({Unit})";
    public bool IsChecklist { get; }
    public bool IsNumeric => !IsChecklist;

    /// <summary>A numeric input with a single reading: shown as the one box beside its label.</summary>
    public bool IsSingleNumeric => IsNumeric && !IsMultiReading;

    public bool HasTarget { get; }
    public bool CanEdit => _entry.CanEdit;
    public bool IsReadOnly => _entry.IsReadOnly;
    public IReadOnlyList<string> Choices => TestStatus.ItemChoices;

    public string ValuePlaceholder => Input.Nominal is { } n && !HasTarget
        ? $"e.g. {n.ToString(CultureInfo.CurrentCulture)}"
        : "Reading";

    /// <summary>The reading (numeric tests) or Pass / Fail / N/A (checklists) of a single-reading input; the first reading of a multi-reading one.</summary>
    public string? Value
    {
        get => Readings[0].Value;
        set => Readings[0].Value = value;
    }

    /// <summary>The target to compare with (pre-filled from the protocol; can be changed).</summary>
    [ObservableProperty] private string? _target;

    /// <summary>True when something that isn't a number was typed in any reading.</summary>
    public bool IsInvalid => IsNumeric && Readings.Any(r => r.IsInvalid);

    /// <summary>True while the input still needs a reading: a reading is empty, or (for "n") none has a value yet.</summary>
    public bool NeedsReading => IsOpenEnded ? Readings.All(r => r.IsEmpty) || HasHole() : Readings.Any(r => r.IsEmpty);

    // An "n" input with an empty box before its last reading is incomplete (a hole), as the evaluator treats it.
    private bool HasHole()
    {
        var last = Readings.Count - 1;
        while (last >= 0 && Readings[last].IsEmpty) last--;
        for (var i = 0; i < last; i++)
            if (Readings[i].IsEmpty) return true;
        return false;
    }

    /// <summary>The first empty reading, or null when every box has a value.</summary>
    public ReadingViewModel? FirstEmptyReading() => Readings.FirstOrDefault(r => r.IsEmpty);

    /// <summary>
    /// Reading <paramref name="index"/> (1-based). An "n" input grows to hold it (up to 50); null when the input has no such reading.
    /// </summary>
    internal ReadingViewModel? ReadingAt(int index)
    {
        if (index < 1) return null;
        if (IsOpenEnded)
            while (Readings.Count < index && Readings.Count < ReadingKeys.MaxOpenReadings)
                Readings.Add(new ReadingViewModel(this, Readings.Count + 1, null));
        return index <= Readings.Count ? Readings[index - 1] : null;
    }

    string? IReadingEntrySource.EntryUnit => Unit;

    double? IReadingEntrySource.EntryPrevious => EarlierValue(1);

    /// <summary>Reading <paramref name="index"/> of the previous test as a number (Q7: what a typed value is compared with), or null.</summary>
    internal double? EarlierValue(int index) =>
        _entry.PreviousResult is { } earlier ? ReadingKeys.ParseNumber(EarlierReading(earlier, index)) : null;

    /// <summary>The stored text of reading <paramref name="index"/> in an earlier result (a single reading is the plain id, others <c>id#n</c>), or null.</summary>
    internal string? EarlierReading(TestResult earlier, int index)
    {
        var plain = earlier.Inputs.TryGetValue(Input.Id, out var p) ? p : null;
        if (!IsMultiReading) return plain ?? (earlier.Inputs.TryGetValue(ReadingKeys.Key(Input.Id, 1), out var first) && index == 1 ? first : null);
        if (earlier.Inputs.TryGetValue(ReadingKeys.Key(Input.Id, index), out var value) && !string.IsNullOrWhiteSpace(value)) return value;
        return index == 1 ? plain : null;
    }

    /// <summary>A reading box changed: an "n" input adds or drops its trailing empty box, then the test is evaluated again.</summary>
    internal void ReadingChanged(ReadingViewModel reading)
    {
        if (IsOpenEnded) KeepOneEmptyReading();
        if (reading.Index == 1) OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(IsInvalid));
        OnPropertyChanged(nameof(NeedsReading));
        _entry.Evaluate();
        // TST.07: a kVp reading changes k_Q of the test's other readings.
        foreach (var input in _entry.Inputs) input.RefreshCorrection();
    }

    /// <summary>An "n" input shows exactly one empty box after its last reading, up to the maximum.</summary>
    private void KeepOneEmptyReading()
    {
        while (Readings.Count > 1 && Readings[^1].IsEmpty && Readings[^2].IsEmpty) Readings.RemoveAt(Readings.Count - 1);
        if (!Readings[^1].IsEmpty && Readings.Count < ReadingKeys.MaxOpenReadings)
            Readings.Add(new ReadingViewModel(this, Readings.Count + 1, null));
    }

    partial void OnTargetChanged(string? value) => _entry.Evaluate();

    /// <summary>
    /// Writes the readings under their flat keys: <c>id</c> for a single reading, <c>id#n</c> for a multi-reading input
    /// (empty boxes are left out, so an "n" input stores nothing above its highest reading). A number is written with a
    /// '.' decimal point whatever culture it was typed in.
    /// </summary>
    internal void WriteTo(Dictionary<string, string?> values)
    {
        for (var i = 0; i < Readings.Count; i++)
        {
            var text = Readings[i].Value;
            if (string.IsNullOrWhiteSpace(text)) continue;
            var key = IsMultiReading ? ReadingKeys.Key(Input.Id, i + 1) : Input.Id;
            values[key] = IsNumeric ? NormalizeNumber(text) : text.Trim();
        }

        if (!HasTarget || string.IsNullOrWhiteSpace(Target)) return;
        // Only store a target that differs from the protocol's, so protocol corrections still apply.
        if (Input.Nominal is { } nominal && TestFormat.TryParse(Target, out var t) && Math.Abs(t - nominal) < 1e-12) return;
        values[TestEvaluator.TargetKey(Input.Id)] = NormalizeNumber(Target);
    }

    /// <summary>
    /// A typed number as it is stored and evaluated: the text itself when it already reads the same with a '.' decimal
    /// point, else the number the current culture read (de-DE "1,5" becomes "1.5"). Text that is not a number is kept as
    /// typed, and never reads as a number later (en-US "1,5" is not 15).
    /// </summary>
    internal static string NormalizeNumber(string text)
    {
        var trimmed = text.Trim();
        if (!TestFormat.TryParse(trimmed, out var number)) return trimmed;
        if (ReadingKeys.ParseNumber(trimmed) is { } invariant && invariant == number) return trimmed;
        return number.ToString("R", CultureInfo.InvariantCulture);
    }
}
