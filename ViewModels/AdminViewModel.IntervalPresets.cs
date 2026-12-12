using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// Administration › Practice › Test Intervals › Interval preset (ADM.08): pick a regulator's or accreditor's preset, see what it
// changes, apply it in one step with Undo. Modalities the preset doesn't name and units with their own interval stay as they are.
public partial class AdminViewModel
{
    /// <summary>The built-in interval presets.</summary>
    public IReadOnlyList<IntervalPreset> IntervalPresetChoices { get; } = IntervalPresets.BuiltIn;

    /// <summary>The preset picked in the list; null until one is picked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIntervalPreset), nameof(IntervalPresetSource), nameof(IntervalPresetChanges), nameof(IntervalPresetSummary))]
    [NotifyCanExecuteChangedFor(nameof(ApplyIntervalPresetCommand))]
    private IntervalPreset? _selectedIntervalPreset;

    public bool HasIntervalPreset => SelectedIntervalPreset is not null;

    /// <summary>Where the picked preset's rule comes from.</summary>
    public string? IntervalPresetSource => SelectedIntervalPreset?.Source;

    /// <summary>The standard intervals the picked preset changes, against the rows shown now.</summary>
    public IReadOnlyList<IntervalPresetChange> IntervalPresetChanges =>
        SelectedIntervalPreset is { } preset
            ? IntervalPresets.ChangesFor(preset, Intervals.ToDictionary(r => r.Modality, r => r.Months))
            : new List<IntervalPresetChange>();

    /// <summary>"Changes 3 intervals:" / "Your intervals already match this preset."</summary>
    public string IntervalPresetSummary => IntervalPresetChanges.Count switch
    {
        0 => "Your intervals already match this preset.",
        1 => "Changes 1 interval. Other modalities and units with their own interval stay as they are:",
        var n => $"Changes {n} intervals. Other modalities and units with their own interval stay as they are:"
    };

    private bool CanApplyIntervalPreset() => SelectedIntervalPreset is not null && IntervalPresetChanges.Count > 0;

    /// <summary>Applies the picked preset in one step, with Undo ("Applied MQSA (federal): 1 interval changed · Undo").</summary>
    [RelayCommand(CanExecute = nameof(CanApplyIntervalPreset))]
    private void ApplyIntervalPreset()
    {
        if (SelectedIntervalPreset is not { } preset) return;
        List<IntervalPresetChange> changed = new();
        DoWithUndo("Test intervals", $"Applied {preset.Name}: {IntervalPresetChanges.Count switch { 1 => "1 interval", var n => $"{n} intervals" }} changed",
            () => changed = IntervalPresets.Apply(preset),
            () => IntervalPresets.Restore(changed),
            () => _ = PracticeContent.ReloadAsync(), "Could not apply the preset.");
    }

    /// <summary>The rows were read again: the picked preset's changes are counted against them.</summary>
    private void RefreshIntervalPreset()
    {
        OnPropertyChanged(nameof(IntervalPresetChanges));
        OnPropertyChanged(nameof(IntervalPresetSummary));
        ApplyIntervalPresetCommand.NotifyCanExecuteChanged();
    }
}
