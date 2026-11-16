using Avalonia.Headless.XUnit;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using static Olympus_2.Tests.Simulation.StudyPreviewTests;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Plan step 8.7, the iterative methods on the page: the method and strength picker (its methods, hints and the strength table's noise
/// ratios), the two rules (a Siemens-style kernel; ADMIRE-style's 1.25 mm sub-slices), the set-up's method and strength stored and mapped to
/// the request, Reconstruct… with SAFIRE-style and ADMIRE-style, the Details rows, "loop n of N" and "Check strength" in the job strip, and
/// the failed reconstruction's row with Copy Details and Retry.
/// </summary>
public class IterativeMethodTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static T As<T>(Func<T> action)
    {
        GlobalConfig.currentUser = Pat;
        try { return action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    private static ReconstructionSettings Fbp(string kernel = "Standard") => new()
    {
        Method = ReconstructionMethod.Fbp, Kernel = kernel, Matrix = 512, FieldOfViewMm = 250, SliceThicknessMm = 5, SliceIncrementMm = 5,
    };

    [Fact]
    public void Strength_items_give_the_strength_tables_noise_ratio_on_water()
    {
        Assert.Equal("3 · ≈ 67 % of FBP noise (water)", IterativeMethods.StrengthLabel(ReconstructionMethod.SafireStyle, 3));
        Assert.Equal("3 · ≈ 70 % of FBP noise (water)", IterativeMethods.StrengthLabel(ReconstructionMethod.AdmireStyle, 3));
        Assert.Equal("1 · ≈ 89 % of FBP noise (water)", IterativeMethods.StrengthLabel(ReconstructionMethod.SafireStyle, 1));
        Assert.Equal("5 · ≈ 47 % of FBP noise (water)", IterativeMethods.StrengthLabel(ReconstructionMethod.AdmireStyle, 5));
        Assert.Equal("SAFIRE-style 2", IterativeMethods.Summary(ReconstructionMethod.SafireStyle, 2));
        Assert.Equal("FBP", IterativeMethods.Summary(ReconstructionMethod.Fbp, 2));
        Assert.Equal(ReconstructionMethod.AdmireStyle, IterativeMethods.Parse("ADMIRE-style"));
        Assert.Equal(ReconstructionMethod.OsSart, IterativeMethods.Parse("OS-SART"));
        Assert.Null(IterativeMethods.Parse("MBIR"));
    }

    [Fact]
    public void Set_up_offers_FBP_SAFIRE_style_and_ADMIRE_style_and_Reconstruct_adds_OS_SART_with_the_hints()
    {
        var setup = new ReconstructionMethodViewModel(includeOsSart: false, ReconstructionMethod.Fbp, 3);
        Assert.Equal(["FBP", "SAFIRE-style", "ADMIRE-style"], setup.Methods.Select(m => m.Label));
        Assert.False(setup.IsIterative);
        Assert.Empty(setup.Strengths);
        var dialog = new ReconstructionMethodViewModel(includeOsSart: true, ReconstructionMethod.AdmireStyle, 2);
        Assert.Equal(["FBP", "OS-SART", "SAFIRE-style", "ADMIRE-style"], dialog.Methods.Select(m => m.Label));
        Assert.Equal("ADMIRE-style 2", dialog.Summary);
        Assert.Equal(5, dialog.Strengths.Count);
        Assert.Equal("2 · ≈ 80 % of FBP noise (water)", dialog.SelectedStrength?.Label);

        Assert.Equal("SAFIRE-style (2D): less noise, coarser grain, softer faint edges. HU and sharp edges kept.",
            setup.Methods.Single(m => m.Method == ReconstructionMethod.SafireStyle).Hint);
        var admire = setup.Methods.Single(m => m.Method == ReconstructionMethod.AdmireStyle).Hint;
        Assert.Equal("ADMIRE-style (3D, count-weighted): finer grain than SAFIRE-style, less noise at edges. A looser match to ADMIRE.", admire);
        Assert.DoesNotContain("streak", admire, StringComparison.OrdinalIgnoreCase);   // lead's decision: the claim was dropped
        Assert.Equal("Strength changes noise and texture, not time. Most protocols use 3 (adult head 2).", setup.StrengthHintText);
        Assert.Equal("Pick the method your scanner's protocol uses. Not sure? Reconstruct both.", setup.PickHintText);   // L6: no Compare in 2.6.0

        // switching profile keeps the strength and relabels the items; FBP keeps it for later
        var changes = 0;
        setup.Changed += (_, _) => changes++;
        setup.SelectedMethod = setup.Methods.Single(m => m.Method == ReconstructionMethod.SafireStyle);
        setup.SelectedStrength = setup.Strengths.Single(s => s.Strength == 4);
        setup.SelectedMethod = setup.Methods.Single(m => m.Method == ReconstructionMethod.AdmireStyle);
        Assert.Equal("4 · ≈ 58 % of FBP noise (water)", setup.SelectedStrength?.Label);
        setup.SelectedMethod = setup.Methods[0];
        Assert.Equal(4, setup.Strength);
        Assert.Equal(4, changes);
    }

    [Fact]
    public void The_rules_refuse_a_generic_kernel_and_an_ADMIRE_style_slice_that_is_not_whole_sub_slices()
    {
        Assert.Null(IterativeMethods.Problem(ReconstructionMethod.Fbp, "Standard", 3));
        Assert.Equal("SAFIRE-style needs a Siemens-style kernel (for example Br40f); Standard is a generic kernel.",
            IterativeMethods.Problem(ReconstructionMethod.SafireStyle, "Standard", 5));
        Assert.Null(IterativeMethods.Problem(ReconstructionMethod.SafireStyle, "Br40f", 3));
        Assert.Equal("ADMIRE-style needs a slice thickness that is a multiple of 1.25 mm (1.25, 2.5, 3.75, 5 mm …); 3 mm is not.",
            IterativeMethods.Problem(ReconstructionMethod.AdmireStyle, "Br40f", 3));
        Assert.All([1.25, 2.5, 3.75, 5.0, 10.0], mm => Assert.Null(IterativeMethods.Problem(ReconstructionMethod.AdmireStyle, "Hr40f", mm)));
        Assert.False(IterativeMethods.IsWholeSubSlices(0.625));
    }

    [AvaloniaFact]
    public void The_set_up_stores_the_method_and_strength_and_the_request_reconstructs_with_them()
    {
        using var db = TestDatabase.Create();
        var study = SimulationManager.Get(SimulationPageTests.StudyIn(SimulatedStudyState.Draft))!;
        var fbp = SimulationRequestMapper.Settings(study);
        Assert.Equal(ReconstructionMethod.Fbp, fbp.Method);
        Assert.DoesNotContain("method", fbp.ParametersJson());   // FBP stores nothing: older studies and FBP studies read the same

        var safire = fbp with { Method = ReconstructionMethod.SafireStyle, IrStrength = 2 };
        SimulationRequestMapper.Apply(safire, study);
        var read = SimulationRequestMapper.Settings(study);
        Assert.Equal((ReconstructionMethod.SafireStyle, 2), (read.Method, read.IrStrength));
        var request = SimulationRequestMapper.Request(study, read);
        Assert.Equal((ReconstructionMethod.SafireStyle, 2, false), (request.Recipe.Method, request.Recipe.IrStrength, request.Recipe.IterativeIn2D));
        var preview = SimulationRequestMapper.Request(study, read, preview: true);
        Assert.True(preview.Recipe.IterativeIn2D);   // "IR preview (2D)"
        Assert.Equal((ReconstructionMethod.SafireStyle, 2), (SimulationRequestMapper.FromRequest(request, read.Quality).Method, SimulationRequestMapper.FromRequest(request, read.Quality).IrStrength));

        var refused = Assert.Throws<InvalidOperationException>(() => SimulationRequestMapper.Request(study, read with { Kernel = "Bone" }));
        Assert.Contains("needs a Siemens-style kernel", refused.Message);
    }

    [AvaloniaFact]
    public void Set_up_says_why_an_ADMIRE_style_slice_or_a_generic_kernel_cannot_be_acquired_and_Acquire_refuses()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        var enqueued = 0;
        study.EnqueueAcquisition = (_, _, _) => ++enqueued;
        var methods = study.Setup.MethodPicker;
        methods.SelectedMethod = methods.Methods.Single(m => m.Method == ReconstructionMethod.AdmireStyle);
        Assert.Null(methods.Problem);   // Br40f at 5 mm
        study.Setup.SliceThickness.Text = "3";
        Assert.Contains("multiple of 1.25 mm", methods.Problem);
        As(() => { study.AcquireCommand.Execute(null); return 0; });
        Assert.Equal(0, enqueued);
        study.Setup.SliceThickness.Text = "3.75";
        Assert.Null(methods.Problem);
        study.Setup.KernelPicker!.NameText = "Standard";
        Assert.Contains("needs a Siemens-style kernel", methods.Problem);
        Assert.Equal(ReconstructionMethod.AdmireStyle, study.Setup.Current()!.Method);   // stored as chosen; the rule stops Acquire, not the autosave
    }

    [Fact]
    public void Reconstruct_offers_the_iterative_methods_with_a_Siemens_style_kernel_and_names_the_result()
    {
        var dialog = new ReconstructViewModel(Fbp(), Fbp());
        dialog.MethodPicker.SelectedMethod = dialog.MethodPicker.Methods.Single(m => m.Method == ReconstructionMethod.SafireStyle);
        Assert.True(dialog.IsFbp);   // the kernel section stays: the iterative methods use the kernel
        Assert.False(dialog.ReconstructCommand.CanExecute(null));
        Assert.Contains("needs a Siemens-style kernel", dialog.ValidationMessage);
        dialog.Kernel = "Br40f";
        Assert.True(dialog.ReconstructCommand.CanExecute(null));
        Assert.Equal("SAFIRE-style 3 Br40f", dialog.NamePreview);
        dialog.MethodPicker.SelectedStrength = dialog.MethodPicker.Strengths.Single(s => s.Strength == 5);
        Assert.Equal((ReconstructionMethod.SafireStyle, 5), (dialog.Current!.Method, dialog.Current.IrStrength));

        dialog.MethodPicker.SelectedMethod = dialog.MethodPicker.Methods.Single(m => m.Method == ReconstructionMethod.AdmireStyle);
        dialog.SliceThickness = "2";
        Assert.Contains("multiple of 1.25 mm", dialog.ValidationMessage);
        dialog.SliceThickness = "2.5";
        Assert.Equal("ADMIRE-style 5 Br40f · 2.5 mm", dialog.NamePreview);

        // stored and read back with the strength
        var json = dialog.Current!.ParametersJson();
        var read = ReconstructionSettings.Read(json, Fbp());
        Assert.Equal((ReconstructionMethod.AdmireStyle, 5, "Br40f"), (read.Method, read.IrStrength, read.Kernel));
        // the acquisition's own default reconstruction stores the profile's name and "strength"
        var stored = ReconstructionSettings.Read("""{"method":"SAFIRE-style","kernel":"Br40f-style","profile":"SAFIRE-style","strength":2}""", Fbp());
        Assert.Equal("SAFIRE-style 2 Br40f-style", stored.MethodText);
    }

    [Fact]
    public void Details_name_the_method_profile_strength_loops_basis_and_notes()
    {
        const string json = """
            {"recipe":"Realistic","iterative":{"method":"Siemens-style iterative","profile":"ADMIRE-style","strength":3,"rawLoops":2,"imageLoops":8,
             "subSlicesPerSlice":4,"noiseRatioBasis":"FBP with Br40 on 0.49 mm pixels","strengthNote":"Strength set by a water check for this pixel size",
             "limitedNote":"Br64 limited to 0.4 mm pixels","strengthTable":"ir-strength@1","preview2D":false}}
            """;
        var rows = IterativeDetails.Rows(json);
        Assert.Equal(["Method", "Profile", "Strength", "Loops", "Sub-slices", "Noise ratio against", "Strength note", "Limited (iterative)", "Strength table"],
            rows.Select(r => r.Label));
        string Value(string label) => rows.Single(r => r.Label == label).Value;
        Assert.Equal("Siemens-style iterative", Value("Method"));
        Assert.Equal("3 · ≈ 70 % of FBP noise (water)", Value("Strength"));
        Assert.Equal("2 raw-data, 8 image", Value("Loops"));
        Assert.Equal("4 × 1.25 mm per slice", Value("Sub-slices"));
        Assert.Contains(rows, r => r.Label == "Strength note" && r.Value.StartsWith("Strength set by a water check", StringComparison.Ordinal));
        Assert.Equal("SAFIRE-style · IR preview (2D)",
            IterativeDetails.Rows("""{"iterative":{"profile":"SAFIRE-style","preview2D":true}}""").Single(r => r.Label == "Profile").Value);
        Assert.Empty(IterativeDetails.Rows("""{"recipe":"Realistic"}"""));
        Assert.Contains(StudyDetails.Fingerprint(json), r => r.Label == "Loops");
    }

    [Fact]
    public void The_job_strip_says_the_loop_of_n_and_shows_Check_strength_as_a_step()
    {
        var acquisition = new SimulationJobInfo(1, "u", "Study", SimulationJobKind.Acquisition, SimulationJobState.Running, SimulationStageNames.Reconstruct, 0.42,
            DateTime.UtcNow, null, null, 3, 10);
        Assert.Equal("Reconstruct · loop 3 of 10 · 42 %", StudyScreenViewModel.StageText(acquisition));
        Assert.Equal("Reconstructing · loop 3 of 10 · 42 %",
            StudyScreenViewModel.StageText(acquisition with { Kind = SimulationJobKind.Reconstruction, ReconstructionName = "SAFIRE-style 3 Br40f" }));
        Assert.Equal("Reconstruct · 42 %", StudyScreenViewModel.StageText(acquisition with { Loop = 0, Loops = 0 }));

        var steps = StudyScreenViewModel.StepsFor(CtAcquisitionPipeline.StrengthCheckStage, 0.8);
        var labels = steps.Select(s => s.Name).ToList();
        Assert.Equal(labels.IndexOf("Reconstruct") - 1, labels.IndexOf("Check strength"));
        Assert.Equal(Olympus_2.Controls.StageStepState.Running, steps.Single(s => s.Name == "Check strength").State);
        Assert.DoesNotContain("Check strength", StudyScreenViewModel.StepsFor(SimulationStageNames.Reconstruct, 0.8).Select(s => s.Name));
    }

    [AvaloniaFact]
    public async Task A_failed_reconstruction_leaves_a_row_with_its_message_Copy_Details_and_Retry()
    {
        using var db = TestDatabase.Create();
        var refused = new IrKernelRefusedException("Br40f", 6.0, "its loop transfer reaches 2.4.");
        var refusal = refused.Message;
        var runner = new GatedRunner
        {
            Throw = refused,
            DuringRun = p => p?.Report(new PipelineProgress(SimulationStageNames.Reconstruct, 5, 6, 0.5, 2, 10)),
        };
        using var jobs = new JobsScope(acquisitions: runner);
        var id = ReconstructionsTests.CompleteStudy(ReconstructionsTests.FilesHere);
        using var study = new StudyScreenViewModel(id) { OpenInViewer = _ => Task.CompletedTask };
        string? copied = null;
        study.CopyToClipboard = t => { copied = t; return Task.CompletedTask; };
        study.AnswerReconstructDialog = d =>
        {
            d.Kernel = "Br40f";
            d.MethodPicker.SelectedMethod = d.MethodPicker.Methods.Single(m => m.Method == ReconstructionMethod.SafireStyle);
            return d.Current;
        };
        Assert.False(study.HasFailedReconstruction);

        As(() => { study.ReconstructCommand.Execute(null); return 0; });
        Assert.True(await runner.StartedWithin());
        await PumpUntil(() => study.JobStageText.Contains("loop 2 of 10", StringComparison.Ordinal), "the job strip did not say the loop");
        runner.Release.Release();
        await PumpUntil(() => study.HasFailedReconstruction, "the failed row did not show");
        Assert.Equal("SAFIRE-style 3 Br40f failed", study.FailedReconstructionTitle);
        Assert.Equal(refusal, study.FailedReconstructionMessage);
        Assert.Contains(study.RetryReconstructionCommand, study.Commands.ShownIn(SimulatedStudyState.Complete));

        await study.CopyReconstructionDetailsCommand.ExecuteAsync(null);
        Assert.Contains("Reconstruction: SAFIRE-style 3 Br40f", copied);
        Assert.Contains("Error: " + refusal, copied);

        // Retry queues the same reconstruction again; the row goes
        runner.Throw = null;
        Assert.True(study.RetryReconstructionCommand.CanExecute(null));
        As(() => { study.RetryReconstructionCommand.Execute(null); return 0; });
        Assert.True(await runner.StartedWithin());
        Assert.False(study.HasFailedReconstruction);
        Assert.Equal(ReconstructionMethod.SafireStyle, runner.LastRequest?.Recipe.Method);
        runner.Release.Release();
        await PumpUntil(() => study.Reconstructions.Count == 2, "the retried reconstruction did not appear");
        Assert.Equal("SAFIRE-style 3 Br40f", study.Reconstructions[1].Name);
    }
}
