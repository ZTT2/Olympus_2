using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using Olympus_2.Views.Simulation;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// The Pipeline canvas's Primary, Scatter and Noise node values (lead check W2): a Complete study's nodes say what its recipe actually
/// ran (from the fingerprint: "Off in Preview" for a Preview study's scatter, "Off" for noise that was off), a Draft's what its set-up
/// will run.
/// </summary>
public class PipelineNodeValuesTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    /// <summary>The fingerprint's recipe as the acquisition writes it (camel case, enums by name; <see cref="SimulationFingerprint.ToJson"/>).</summary>
    private static string FingerprintOf(SimulationRecipe recipe) => JsonSerializer.Serialize(new { recipe = recipe.Name, recipeSettings = recipe },
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() } });

    private static int StudyAt(SimulationQuality quality, string? fingerprint)
    {
        GlobalConfig.currentUser = Pat;
        try
        {
            var study = SimulationDefinitionManagerTests.Study("ACR CT 120 kV");
            study.Quality = quality;
            var id = SimulationManager.CreateStudy(study);
            if (fingerprint is null) return id;
            SimulationManager.Acquire(id, by: GlobalConfig.currentUser);
            SimulationManager.Complete(id, rawBytes: 10, fingerprintJson: fingerprint, durationSeconds: 1, by: GlobalConfig.currentUser);
            return id;
        }
        finally { GlobalConfig.currentUser = null; }
    }

    private static async Task<(StudyScreenViewModel Study, PipelineWorkspaceViewModel Pipeline, Window Window)> Show(int id)
    {
        var study = new StudyScreenViewModel(id, settings: UserSimulationSettings.Default with
        {
            Layout = SimulationLayout.Pipeline, AutoPreview = false, LayoutHintSeen = true,
        });
        var view = new StudyScreenView { DataContext = study };
        var window = TestWindows.Show(view, 1920, 1080);
        await StudyPreviewTests.PumpUntil(() => study.HasSetup, "the set-up did not load");
        return (study, Assert.IsType<PipelineWorkspaceViewModel>(view.WorkspaceView!.DataContext), window);
    }

    [Fact]
    public void The_values_read_the_fingerprint_recipe_and_fall_back_to_the_set_up_rule()
    {
        var preview = PipelineRunValues.FromFingerprint(FingerprintOf(SimulationRecipe.Preview with { QuantumNoise = false }))!;
        Assert.Equal(new PipelineRunValues(true, ScatterModel.Off, false, false), preview);
        Assert.Equal("Off in Preview", preview.ScatterText(m => m.ToString()));
        Assert.Equal("Off", preview.NoiseText);
        Assert.Equal("Preview quality", preview.PrimaryText);

        var realistic = PipelineRunValues.FromFingerprint(FingerprintOf(SimulationRecipe.Realistic))!;
        Assert.Equal(new PipelineRunValues(false, ScatterModel.MonteCarlo, true, true), realistic);
        Assert.Equal("MonteCarlo · corrected", realistic.ScatterText(m => m.ToString()));

        Assert.Null(PipelineRunValues.FromFingerprint("{}"));
        Assert.Null(PipelineRunValues.FromFingerprint("not json"));
        Assert.Null(PipelineRunValues.FromFingerprint(null));

        // the set-up's rule is the request mapper's: Preview drops scatter whatever the model; Realistic keeps the model and correction
        var physics = new StudyPhysics(ScatterModel.MonteCarlo, ScatterCorrection: true, BoneCorrection: true, Noise: true, AntiScatterGrid: false);
        Assert.Equal(new PipelineRunValues(true, ScatterModel.Off, false, true), PipelineRunValues.FromSetup(SimulationQuality.Preview, physics));
        Assert.Equal(new PipelineRunValues(false, ScatterModel.MonteCarlo, true, true), PipelineRunValues.FromSetup(SimulationQuality.Realistic, physics));
        Assert.Equal(new PipelineRunValues(false, ScatterModel.Off, false, false),
            PipelineRunValues.FromSetup(SimulationQuality.Realistic, physics with { Scatter = ScatterModel.Off, Noise = false }));
    }

    [AvaloniaFact]
    public async Task A_Draft_node_says_what_its_set_up_will_run()
    {
        using var db = TestDatabase.Create();
        var (study, pipeline, window) = await Show(StudyAt(SimulationQuality.Realistic, fingerprint: null));
        using (study)
        try
        {
            string Value(PipelineStage stage) => pipeline.Node(stage).KeyValue;
            var setup = study.Setup;
            setup.Scatter = setup.ScatterChoices.Single(c => c.Model == ScatterModel.MonteCarlo);
            setup.ScatterCorrection = true;
            setup.Noise = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Realistic quality", Value(PipelineStage.Primary));
            Assert.Equal("Monte Carlo · corrected", Value(PipelineStage.Scatter));
            Assert.Equal("Quantum and electronic", Value(PipelineStage.Noise));

            setup.IsPreviewQuality = true;
            setup.Noise = false;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Preview quality", Value(PipelineStage.Primary));
            Assert.Equal("Off in Preview", Value(PipelineStage.Scatter));
            Assert.Equal("Off", Value(PipelineStage.Noise));
            Assert.Contains("Scatter: ", pipeline.Node(PipelineStage.Scatter).AccessibleName);
            Assert.EndsWith(", Off in Preview", pipeline.Node(PipelineStage.Scatter).AccessibleName);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(SimulationQuality.Preview)]
    [InlineData(SimulationQuality.Realistic)]
    public async Task A_Complete_node_says_what_the_recipe_actually_ran(SimulationQuality quality)
    {
        using var db = TestDatabase.Create();
        // Preview: no scatter, noise on; Realistic: the kernel model without its correction and no noise, unlike the unit's defaults
        var ran = quality == SimulationQuality.Preview
            ? SimulationRecipe.Preview
            : SimulationRecipe.Realistic with
            {
                Scatter = Olympus.Simulation.Compute.ScatterModel.Kernel, QuantumNoise = false,
                ScatterCorrection = SimulationRecipe.Realistic.ScatterCorrection with { Enabled = false },
            };
        var (study, pipeline, window) = await Show(StudyAt(quality, FingerprintOf(ran)));
        using (study)
        try
        {
            Assert.Equal(SimulatedStudyState.Complete, study.State);
            string Value(PipelineStage stage) => pipeline.Node(stage).KeyValue;
            if (quality == SimulationQuality.Preview)
            {
                Assert.Equal("Preview quality", Value(PipelineStage.Primary));
                Assert.Equal("Off in Preview", Value(PipelineStage.Scatter));
                Assert.Equal("Quantum and electronic", Value(PipelineStage.Noise));
            }
            else
            {
                Assert.Equal("Realistic quality", Value(PipelineStage.Primary));
                Assert.Equal("Kernel", Value(PipelineStage.Scatter));
                Assert.Equal("Off", Value(PipelineStage.Noise));
            }
        }
        finally { window.Close(); }
    }

    /// <summary>Review finding 7 of 6B: the Reconstruct node's key value and accessible name carry the kernel, the method and the strength.</summary>
    [AvaloniaFact]
    public async Task The_Reconstruct_node_says_the_kernel_method_and_strength()
    {
        using var db = TestDatabase.Create();
        var (study, pipeline, window) = await Show(StudyAt(SimulationQuality.Realistic, fingerprint: null));
        using (study)
        try
        {
            var node = pipeline.Node(PipelineStage.Reconstruct);
            Assert.Equal(study.Setup.Kernel + " · FBP", node.KeyValue);
            var methods = study.Setup.MethodPicker;
            methods.SelectedMethod = methods.Methods.Single(m => m.Method == Olympus.Simulation.Physics.Ct.ReconstructionMethod.SafireStyle);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(study.Setup.Kernel + " · SAFIRE-style 3", node.KeyValue);
            methods.SelectedStrength = methods.Strengths.Single(s => s.Strength == 4);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Br40f · SAFIRE-style 4", node.KeyValue);
            Assert.StartsWith("Reconstruct: ", node.AccessibleName);
            Assert.EndsWith(", Br40f · SAFIRE-style 4", node.AccessibleName);
        }
        finally { window.Close(); }
    }
}
