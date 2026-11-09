using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>An entry in the "adjacent area" drop-down of a wall (Id null = detect automatically).</summary>
public sealed record ZoneChoice(string? Id, string Name);

/// <summary>A symbol in the Symbols menu.</summary>
public sealed record SymbolMenuItem(string Kind, string Name, Lucide.Avalonia.LucideIconKind Icon);

/// <summary>A section of the Symbols menu (X-ray, CT, Fluoroscopy, Nuclear medicine…).</summary>
public sealed record SymbolMenuGroup(string Title, IReadOnlyList<SymbolMenuItem> Items);

/// <summary>One source in the selected barrier's "Sources" checklist.</summary>
public sealed partial class SourceChoice : ObservableObject
{
    private readonly Action<SourceChoice> _toggled;

    public SourceChoice(string id, string label, bool included, Action<SourceChoice> toggled)
    {
        Id = id;
        Label = label;
        _isIncluded = included;
        _toggled = toggled;
    }

    public string Id { get; }
    public string Label { get; }

    [ObservableProperty] private bool _isIncluded;

    partial void OnIsIncludedChanged(bool value) => _toggled(this);
}
