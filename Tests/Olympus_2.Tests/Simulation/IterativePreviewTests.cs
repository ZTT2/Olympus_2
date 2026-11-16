using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Plan step 8.7b: the set-up estimate adds the iterative methods' backprojections (SAFIRE-style ≈ 8 per slice, ADMIRE-style that × 0.93 ×
/// its sub-slices, measured on this PC) and ADMIRE-style's projected sub-slices; the preview pane says "IR preview (2D)" and, with
/// ADMIRE-style, that its edge gains appear after Acquire (no streak claim).
/// </summary>
public class IterativePreviewTests
{
    private static CtAcquisitionRequest Request(ReconstructionMethod method, double sliceMm = 5, bool in2D = false) => JobFixtures.Request() with
    {
        Recipe = SimulationRecipe.Realistic with { Method = method, IterativeIn2D = in2D },
        SliceThicknessMm = sliceMm,
    };

    [Fact]
    public void The_estimate_adds_8_backprojections_per_slice_for_SAFIRE_style_and_that_times_its_sub_slices_for_ADMIRE_style()
    {
        var fbp = Request(ReconstructionMethod.Fbp);
        var views = fbp.Recipe.Views;
        double slices = fbp.ReconstructedSlicesZMm.Count, pixels = (double)fbp.Recipe.Matrix * fbp.Recipe.Matrix;
        var backprojection = views * slices * pixels;
        Assert.Equal(0.0, SimulationEstimates.IterativeBackprojectionsOf(fbp));
        Assert.Equal(8.0, SimulationEstimates.IterativeBackprojectionsOf(Request(ReconstructionMethod.SafireStyle)));
        Assert.Equal(8 * backprojection, SimulationEstimates.Work(Request(ReconstructionMethod.SafireStyle)) - SimulationEstimates.Work(fbp), 6);

        // ADMIRE-style at 5 mm: 4 sub-slices, so 4 projected rows and 8 × 0.93 × 4 ≈ 30 backprojections (3.7× SAFIRE-style's: inside "4–13×" give or take)
        var admire = Request(ReconstructionMethod.AdmireStyle);
        Assert.Equal(4, SimulationEstimates.SubSlicesOf(admire));
        Assert.Equal(8 * 0.93 * 4, SimulationEstimates.IterativeBackprojectionsOf(admire), 9);
        Assert.Equal(8 * 0.93 * 8, SimulationEstimates.IterativeBackprojectionsOf(Request(ReconstructionMethod.AdmireStyle, 10)), 9);
        Assert.Equal(4 * SimulationEstimates.RawBytes(fbp), SimulationEstimates.RawBytes(admire));
        Assert.True(SimulationEstimates.Work(admire) > 3 * SimulationEstimates.Work(Request(ReconstructionMethod.SafireStyle)) / 2);
        // Preview runs ADMIRE-style on SAFIRE-style's 2D path
        var preview = Request(ReconstructionMethod.AdmireStyle, in2D: true);
        Assert.Equal((1, 8.0), (SimulationEstimates.SubSlicesOf(preview), SimulationEstimates.IterativeBackprojectionsOf(preview)));
    }

    [Fact]
    public void The_preview_says_IR_preview_2D_and_ADMIRE_styles_note_without_a_streak_claim()
    {
        var picker = new ReconstructionMethodViewModel(includeOsSart: false, ReconstructionMethod.Fbp, 3);
        Assert.False(picker.HasPreviewLabel);
        Assert.False(picker.HasPreviewNote);
        picker.SelectedMethod = picker.Methods.Single(m => m.Method == ReconstructionMethod.SafireStyle);
        Assert.Equal("IR preview (2D)", picker.PreviewLabel);
        Assert.False(picker.HasPreviewNote);
        picker.SelectedMethod = picker.Methods.Single(m => m.Method == ReconstructionMethod.AdmireStyle);
        Assert.Equal("IR preview (2D)", picker.PreviewLabel);
        Assert.Equal("Preview shows ADMIRE-style in 2D. Its edge gains appear after Acquire.", picker.PreviewNote);
        Assert.DoesNotContain("streak", picker.PreviewNote, StringComparison.OrdinalIgnoreCase);
    }

    [AvaloniaFact]
    public void The_preview_pane_shows_the_IR_label_and_the_ADMIRE_style_note_under_the_image()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        var view = new StudyScreenView { DataContext = study };
        var window = new Window { Width = 1920, Height = 1080, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            TextBlock Named(string name) => view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == name);
            Assert.False(Named("PreviewMethodLabel").IsEffectivelyVisible);
            var methods = study.Setup.MethodPicker;
            methods.SelectedMethod = methods.Methods.Single(m => m.Method == ReconstructionMethod.AdmireStyle);
            Dispatcher.UIThread.RunJobs();
            Assert.True(Named("PreviewMethodLabel").IsEffectivelyVisible);
            Assert.Equal("IR preview (2D)", Named("PreviewMethodLabel").Text);
            Assert.True(Named("PreviewMethodNote").IsEffectivelyVisible);
            Assert.Equal(ReconstructionMethodViewModel.AdmirePreviewNote, Named("PreviewMethodNote").Text);
        }
        finally { window.Close(); }
    }
}
