using Avalonia.Headless.XUnit;
using Lucide.Avalonia;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>UI/UX wave 6, Sim Rad study screen: the Primary shows its key (SRD-06), the Ground truth tab counts its checks and failures (SRD-07).</summary>
public class SimRadStudyHeaderTests
{
    [Fact]
    public void The_Primary_shows_the_key_the_study_screen_binds_for_it()
    {
        Assert.Equal("Ctrl+Enter", StudyStates.KeyFor(StudyPrimary.Acquire));
        Assert.Equal("Ctrl+R", StudyStates.KeyFor(StudyPrimary.Reconstruct));
        Assert.Null(StudyStates.KeyFor(StudyPrimary.ExportDicom));
        Assert.Null(StudyStates.KeyFor(StudyPrimary.None));
    }

    [AvaloniaFact]
    public void The_Ground_truth_tab_counts_its_checks_and_its_failures()
    {
        using var tab = new GroundTruthTabViewModel();
        var raised = new List<string?>();
        tab.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var window = tab.Windows[0];
        GroundTruthLine Line(string label, StudyStateChip? verdict) => new(label, "1", "1", "0", "", "", null, window, verdict);

        tab.Lines.ReplaceAll(
        [
            Line("Water", new StudyStateChip("Pass", LucideIconKind.Check, StudyStates.Pass)),
            Line("Bone", new StudyStateChip("Fail", LucideIconKind.X, StudyStates.Fail)),
            Line("ROI 1", null),
        ]);

        Assert.Equal(2, tab.CheckCount);
        Assert.Equal(1, tab.FailedCount);
        Assert.True(tab.HasFailures);
        Assert.Equal("1 failed", tab.FailedText);
        Assert.Contains(nameof(GroundTruthTabViewModel.FailedCount), raised);
    }
}
