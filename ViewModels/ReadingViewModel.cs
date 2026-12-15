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

/// <summary>One reading box of an input: the text typed, which is checked and stored with the input's other readings.</summary>
public sealed partial class ReadingViewModel : ObservableObject, IReadingEntrySource
{
    internal ReadingViewModel(TestInputViewModel input, int index, string? value)
    {
        Input = input;
        Index = index;
        _value = value;
    }

    /// <summary>The input this reading belongs to.</summary>
    public TestInputViewModel Input { get; }

    /// <summary>The 1-based position of the reading in its input (the n of the key <c>id#n</c>).</summary>
    public int Index { get; }

    string? IReadingEntrySource.EntryUnit => Input.Unit;

    double? IReadingEntrySource.EntryPrevious => Input.EarlierValue(Index);

    public bool CanEdit => Input.CanEdit;
    public bool IsReadOnly => Input.IsReadOnly;

    /// <summary>The hint in an empty box: "Reading 2" for a multi-reading input, else the input's own hint.</summary>
    public string Placeholder => Input.IsMultiReading ? $"Reading {Index}" : Input.ValuePlaceholder;

    /// <summary>The text typed in this box.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsInvalid), nameof(IsEmpty))]
    private string? _value;

    /// <summary>True when nothing has been typed in this box.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(Value);

    /// <summary>True when something that isn't a number was typed.</summary>
    public bool IsInvalid => Input.IsNumeric && !IsEmpty && !TestFormat.TryParse(Value, out _);

    partial void OnValueChanged(string? value) => Input.ReadingChanged(this);
}
