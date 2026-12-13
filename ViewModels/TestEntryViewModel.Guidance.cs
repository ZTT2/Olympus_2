using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.ViewModels;

/// <summary>
/// TST.17: the trainee guidance on the test card, an expandable hint made from the test's walkthrough in its test suite: the set-up
/// (equipment and steps), what to watch out for (the walkthrough notes and this unit's manufacturer notes) and the first step image.
/// Shown while the dialog's Guidance switch is on (on by default for a trainee account).
/// </summary>
public partial class TestEntryViewModel
{
    /// <summary>This test's walkthrough entry; null before the dialog has made it.</summary>
    private WalkthroughEntryViewModel? Guidance => _owner.Walkthrough.FirstOrDefault(w => w.CanGoBack && ReferenceEquals(w.Test, this));

    /// <summary>The walkthrough has something to guide with: equipment, steps or notes.</summary>
    public bool HasGuidanceContent => Guidance is { } g && (g.HasEquipment || g.HasSteps || g.HasNotes || g.HasUnitNotes);

    /// <summary>The card shows its Guidance hint.</summary>
    public bool ShowGuidance => _owner.ShowTraineeGuidance && HasGuidanceContent;

    /// <summary>"You need: Dose meter · Lead apron".</summary>
    public string GuidanceEquipment => Guidance is { HasEquipment: true } g ? $"You need: {g.EquipmentText}" : string.Empty;

    public bool HasGuidanceEquipment => GuidanceEquipment.Length > 0;

    /// <summary>The set-up steps, numbered ("1. Put the chamber at 100 cm").</summary>
    public IReadOnlyList<string> GuidanceSteps =>
        Guidance?.Steps.Where(s => s.HasText).Select(s => $"{s.Number}. {s.Text}").ToList() ?? new List<string>();

    public bool HasGuidanceSteps => GuidanceSteps.Count > 0;

    /// <summary>What to watch out for: the walkthrough notes, then the notes for this unit's make and model.</summary>
    public IReadOnlyList<string> GuidanceWatchOut => Guidance is { } g ? g.Notes.Concat(g.UnitNotes).ToList() : new List<string>();

    public bool HasGuidanceWatchOut => GuidanceWatchOut.Count > 0;

    /// <summary>The first step with a step image: its Show Image button opens the picture full size.</summary>
    public WalkthroughStepDisplay? GuidanceImageStep => Guidance?.Steps.FirstOrDefault(s => s.HasImage);

    public bool HasGuidanceImage => GuidanceImageStep is not null;

    internal void RefreshGuidance() => OnPropertyChanged(nameof(ShowGuidance));
}
