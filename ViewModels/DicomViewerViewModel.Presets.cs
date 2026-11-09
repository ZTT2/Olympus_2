using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

/// <summary>
/// A row of the ribbon's preset dropdown: a window/level preset, its key ("1"–"6" for built-in presets, none for a
/// custom window/level preset) and whether it is the active pane's window.
/// </summary>
public sealed record PresetChoice(WindowPreset Preset, string Key, bool IsCurrent);

// The ribbon's Window group: preset dropdown with custom window/level presets, and W / L fine-tuning.
public sealed partial class DicomViewerViewModel
{
    private IReadOnlyList<PresetChoice> _builtInPresets = Array.Empty<PresetChoice>();
    private IReadOnlyList<PresetChoice> _customPresets = Array.Empty<PresetChoice>();
    private (IReadOnlyList<WindowPreset> Presets, WindowPreset? Current)? _presetRowsFor;

    /// <summary>The name typed for a new custom window/level preset.</summary>
    [ObservableProperty] private string _newPresetName = string.Empty;

    /// <summary>Why the last Save was refused; null when it was not.</summary>
    [ObservableProperty] private string? _presetError;

    /// <summary>
    /// The preset whose value is the active pane's window, else null. Computed, never stored, so sync, keys 1–6,
    /// right-drag and typing can never leave it out of step.
    /// </summary>
    public WindowPreset? CurrentPreset
    {
        get
        {
            var pane = ActivePane;
            return pane.HasSeries ? pane.Presets.FirstOrDefault(p => p.Value == pane.Window) : null;
        }
    }

    /// <summary>The preset dropdown's text: the current preset, "Custom" for a window that matches none, "Presets" with no series.</summary>
    public string PresetButtonText => !ActivePane.HasSeries ? "Presets" : CurrentPreset?.Name ?? "Custom";

    /// <summary>The built-in presets of the active pane's modality, with their keys.</summary>
    public IReadOnlyList<PresetChoice> BuiltInPresets => _builtInPresets;

    /// <summary>The signed-in account's custom window/level presets for the active pane's modality.</summary>
    public IReadOnlyList<PresetChoice> CustomPresets => _customPresets;

    public bool HasBuiltInPresets => _builtInPresets.Count > 0;
    public bool HasCustomPresets => _customPresets.Count > 0;

    /// <summary>True when the modality has neither built-in nor custom presets (the dropdown shows a hint).</summary>
    public bool HasNoPresets => ActivePane.HasSeries && _builtInPresets.Count == 0 && _customPresets.Count == 0;

    /// <summary>
    /// Raises the current preset and rebuilds the dropdown rows when the presets or the current one changed (not on
    /// every window change of a right-drag).
    /// </summary>
    private void RefreshCurrentPreset()
    {
        var presets = ActivePane.Presets;
        var current = CurrentPreset;
        OnPropertyChanged(nameof(CurrentPreset));
        OnPropertyChanged(nameof(PresetButtonText));
        if (_presetRowsFor is { } last && last.Current == current && last.Presets.SequenceEqual(presets)) return;
        _presetRowsFor = (presets, current);
        var builtIn = presets.Where(p => !p.IsCustom).ToList();
        _builtInPresets = builtIn.Select((p, i) => new PresetChoice(p, (i + 1).ToString(CultureInfo.InvariantCulture), p == current)).ToList();
        _customPresets = presets.Where(p => p.IsCustom).Select(p => new PresetChoice(p, string.Empty, p == current)).ToList();
        OnPropertyChanged(nameof(BuiltInPresets));
        OnPropertyChanged(nameof(CustomPresets));
        OnPropertyChanged(nameof(HasBuiltInPresets));
        OnPropertyChanged(nameof(HasCustomPresets));
        OnPropertyChanged(nameof(HasNoPresets));
    }

    private bool ActivePaneHasSeries() => ActivePane.HasSeries;

    /// <summary>"W-", "W+", "L-" or "L+": one fine-tuning step (1 % of the width) on the active pane.</summary>
    [RelayCommand]
    private void NudgeWindow(string? which)
    {
        switch (which)
        {
            case "W-": ActivePane.NudgeWindow(-1, 0); break;
            case "W+": ActivePane.NudgeWindow(1, 0); break;
            case "L-": ActivePane.NudgeWindow(0, -1); break;
            case "L+": ActivePane.NudgeWindow(0, 1); break;
        }
    }

    /// <summary>
    /// Saves the active pane's window as a custom window/level preset of the signed-in account. Allowed whenever a
    /// series is shown, also for a client in a read-only viewer window: a preset is the account's own preference.
    /// </summary>
    [RelayCommand(CanExecute = nameof(ActivePaneHasSeries))]
    private void SavePreset()
    {
        if (ActivePane.Series is not { } series) return;
        PresetError = null;
        PresetError = WindowPresetManager.Save(series.Modality, NewPresetName, ActivePane.Window);
        if (PresetError is null) NewPresetName = string.Empty;
    }

    /// <summary>Deletes one of the signed-in account's custom window/level presets (built-in presets are ignored).</summary>
    [RelayCommand]
    private void DeletePreset(WindowPreset? preset)
    {
        if (preset is not { IsCustom: true } || ActivePane.Series is not { } series) return;
        WindowPresetManager.Delete(series.Modality, preset.Name);
    }
}
