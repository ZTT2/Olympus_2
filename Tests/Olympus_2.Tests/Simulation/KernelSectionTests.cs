using Avalonia.Headless.XUnit;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Steps 6.7 amended and 6.7f: the Reconstruct… dialog's kernel section and Set-up's Default reconstruction are the shared KernelPicker;
/// Details shows the kernel rows of the fingerprint; a limited kernel's sentence is in the recipe line, the reconstruction row and Details.
/// </summary>
public class KernelSectionTests
{
    private const string SiemensFingerprint = """
        {"recipe":"Realistic","seed":1,"reconKernel":{"name":"Br69f-style","family":"siemens-style","keyText":"k","nominalRho50LpPerCm":12.3,
        "targetRho50LpPerCm":8.68,"peakGain":3.0,"reachedRho50LpPerCm":7.52,"reachedRho10LpPerCm":11.9,"limited":true}}
        """;

    [Fact]
    public void Details_shows_the_kernel_rows_of_the_fingerprint()
    {
        var rows = KernelDetails.Rows(SiemensFingerprint).ToDictionary(r => r.Label, r => r.Value);

        Assert.Equal("Br69f-style (Siemens-style)", rows["Kernel"]);
        Assert.StartsWith("Br69f · body, regular, index 69 / 50 % MTF ", rows["Decode line"]);
        Assert.Equal("nominal 12.3 (Siemens table) · target 8.7 · reached 7.5 lp/cm at the isocentre", rows["50 % MTF"].Replace(',', '.'));
        Assert.Matches(@"^target \d+[.,]\d · reached 11[.,]9 lp/cm at the isocentre$", rows["10 % MTF"]);
        Assert.Equal("3.00", rows["Filter peak gain"].Replace(',', '.'));
        Assert.Equal("Br69: this unit reaches 50 % MTF at 7.5 lp/cm (Br69 aims at 8.7)", rows["Limited kernel"].Replace(',', '.'));
        Assert.Equal(rows["Limited kernel"], KernelDetails.LimitedSentenceIn(SiemensFingerprint));
        // Details lists them with the rest of the fingerprint
        Assert.Contains(StudyDetails.Fingerprint(SiemensFingerprint), r => r.Label == "Filter peak gain");

        var generic = KernelDetails.Rows("""{"reconKernel":{"name":"Standard","family":"generic","reachedRho50LpPerCm":3.3,"reachedRho10LpPerCm":5.6}}""");
        Assert.Equal(["Kernel", "50 % MTF", "10 % MTF"], generic.Select(r => r.Label));
        Assert.Null(KernelDetails.LimitedSentenceIn("""{"reconKernel":{"name":"Standard","family":"generic"}}"""));
        Assert.Empty(KernelDetails.Rows("""{"recipe":"Realistic"}"""));   // OS-SART: no kernel
    }

    [AvaloniaFact]
    public void The_Default_reconstruction_section_edits_the_kernel_with_the_KernelPicker_and_a_preset_sets_SAFIRE_style_at_its_strength()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        var setup = study.Setup;
        var picker = Assert.IsType<KernelPickerViewModel>(setup.KernelPicker);
        Assert.Equal(StudySettings.DefaultKernel, picker.KernelName);
        Assert.Equal("FBP", setup.MethodText);   // a new study reconstructs with FBP until a preset or the user picks a method
        Assert.Equal("Adult Abdomen 120 kV", setup.SelectedPreset?.Label);
        Assert.Equal("Protocol: SAFIRE-style, strength 3. " + ScanPreset.AssumedMethodNote, setup.ProtocolMethodText);

        picker.NameText = "Hr56f";
        Assert.Equal("Hr56f", setup.Kernel);
        Assert.Equal("Hr56f", setup.Current()!.Kernel);
        Assert.Equal(ScanPresetChoice.CustomLabel, setup.SelectedPreset?.Label);

        // a preset moves the picker
        setup.SelectedPreset = setup.PresetChoices.Single(c => c.Label == "High-Resolution Chest 140 kV");
        Assert.Equal("Bl60f", picker.KernelName);
        Assert.Equal(60, picker.Index);
        Assert.Contains(ScanPreset.AssumedMethodNote, setup.PresetTip);
        Assert.Equal("SAFIRE-style 3", setup.MethodText);
        Assert.Equal(Olympus.Simulation.Physics.Ct.ReconstructionMethod.SafireStyle, setup.Current()!.Method);
        setup.SelectedPreset = setup.PresetChoices.Single(c => c.Label == "Adult Head 120 kV");
        Assert.Equal("SAFIRE-style 2", setup.MethodText);
        Assert.Equal(2, setup.Current()!.IrStrength);
    }

    [AvaloniaFact]
    public void A_limited_kernel_says_so_in_the_recipe_line()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        Assert.DoesNotContain(study.RecipeParts, p => p.Section == StudyStates.ReconstructionSection);

        study.Setup.KernelPicker!.NameText = "Br69f";

        var part = Assert.Single(study.RecipeParts, p => p.Section == StudyStates.ReconstructionSection);
        Assert.Matches(@"^Br69: this unit reaches 50 % MTF at \d+[.,]\d lp/cm \(Br69 aims at 8[.,]7\)$", part.Text);
        Assert.Equal("ReconstructionSection", StudyScreenViewModel.SetupSectionControlName(part.Section));
    }

    [AvaloniaFact]
    public void The_Reconstruct_dialog_kernel_section_is_the_KernelPicker()
    {
        using var db = TestDatabase.Create();
        var id = ReconstructionsTests.CompleteStudy(ReconstructionsTests.FilesHere);
        using var study = new StudyScreenViewModel(id) { OpenInViewer = _ => Task.CompletedTask };
        ReconstructViewModel? dialog = null;
        study.AnswerReconstructDialog = d =>
        {
            dialog = d;
            d.KernelPicker!.NameText = "Hr60f";
            return null;
        };

        study.ReconstructCommand.Execute(null);

        Assert.NotNull(dialog);
        Assert.True(dialog!.HasKernelPicker);
        Assert.Equal("Hr60f", dialog.Kernel);
        Assert.Equal("Hr60f", dialog.Current?.Kernel);
        Assert.StartsWith("FBP Hr60f", dialog.NamePreview);
        Assert.Equal("Hr60f", SimulationRequestMapper.StoredName(SimulationRequestMapper.KernelOf(dialog.Kernel,
            SimulationRequestMapper.Unit(SimulationManager.Get(id)!))));
    }
}
