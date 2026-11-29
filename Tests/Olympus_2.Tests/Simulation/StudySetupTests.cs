using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Panels;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;
using Olympus_2.Data;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 6.5a: the Set-up sections of the study screen. Editable only in Draft, autosaved (not audited) and read back; read-only with
/// "Cancel to change settings" while Running and Duplicate to Change… once acquired; the scan presets and the recipe line follow.
/// </summary>
public class StudySetupTests
{
    private static Window Show(Control content)
    {
        var window = TestWindows.Show(content, 1920, 1080);
        return window;
    }

    [AvaloniaFact]
    public void A_Draft_shows_its_unit_defaults_and_an_edit_is_autosaved_and_read_back()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        using (var study = new StudyScreenViewModel(id))
        {
            Assert.True(study.HasSetup);
            Assert.True(study.Setup.IsEditable);
            Assert.False(study.IsSetupLocked);
            Assert.Equal("120", study.Setup.Kv.Text);
            Assert.Equal("Adult Abdomen 120 kV", study.Setup.SelectedPreset?.Label);   // the unit's defaults are that preset's values

            study.Setup.Kv.Text = "100";
            study.Setup.MAs.Text = "150";
            study.Setup.Scatter = study.Setup.ScatterChoices.Single(c => c.Model == ScatterModel.Kernel);
            study.Setup.IsFeetFirst = true;
            Assert.Contains(study.RecipeParts, p => p.Text == "100 kV");
            Assert.Equal(ScanPresetChoice.CustomLabel, study.Setup.SelectedPreset?.Label);
            Assert.True(study.FlushSetup());
        }

        var stored = SimulationManager.Get(id)!;
        var settings = SimulationRequestMapper.Settings(stored);
        Assert.Equal(100, settings.Kv);
        Assert.Equal(150, settings.MAs);
        Assert.Equal(ScatterModel.Kernel, settings.Physics.Scatter);
        Assert.Equal(Olympus.Simulation.Phantoms.PatientOrientation.FeetFirst, settings.Placement.Orientation);
        using var again = new StudyScreenViewModel(id);
        Assert.Equal("100", again.Setup.Kv.Text);
        Assert.True(again.Setup.IsFeetFirst);
    }

    [AvaloniaFact]
    public void A_value_out_of_range_is_shown_under_its_field_and_nothing_is_saved()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        using var study = new StudyScreenViewModel(id);

        study.Setup.Kv.Text = "300";
        Assert.True(study.Setup.Kv.HasError);
        Assert.True(study.Setup.HasErrors);
        Assert.Null(study.Setup.Current());
        Assert.True(study.FlushSetup());
        Assert.Equal("{}", SimulationManager.Get(id)!.ParametersJson);
    }

    [AvaloniaFact]
    public void A_scan_preset_sets_kV_mAs_bowtie_kernel_slice_and_field_of_view()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));

        study.Setup.SelectedPreset = study.Setup.PresetChoices.Single(c => c.Label == "Adult Head 120 kV");

        Assert.Equal("300", study.Setup.MAs.Text);
        Assert.Equal("head", study.Setup.Bowtie);
        Assert.Equal("220", study.Setup.FieldOfView.Text);
        Assert.Equal("Adult Head 120 kV", study.Setup.SelectedPreset?.Label);
        Assert.Equal(300, study.Setup.Current()!.MAs);
    }

    [AvaloniaFact]
    public void A_scan_preset_picked_while_a_field_is_invalid_is_applied_and_the_invalid_field_gets_its_saved_value()
    {
        // A24-28: the pick used to do nothing while the picker kept showing it
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        var rotation = study.Setup.RotationTime.Text;
        var mAs = study.Setup.MAs.Text;
        study.Setup.MAs.Text = "3x0";
        study.Setup.RotationTime.Text = "abc";   // a field the preset does not set
        Assert.True(study.Setup.HasErrors);

        study.Setup.SelectedPreset = study.Setup.PresetChoices.Single(c => c.Label == "Adult Head 120 kV");

        Assert.False(study.Setup.HasErrors);
        Assert.Equal("300", study.Setup.MAs.Text);
        Assert.Equal(rotation, study.Setup.RotationTime.Text);
        Assert.Equal("Adult Head 120 kV", study.Setup.SelectedPreset?.Label);
        Assert.Equal(300, study.Setup.Current()!.MAs);
        Assert.Equal($"Tube current-time reset to {mAs} mAs; Rotation time reset to {rotation} s (was out of range).", study.Setup.PresetNotice);

        study.Setup.Kv.Text = "110";   // the next edit: the notice goes
        Assert.False(study.Setup.HasPresetNotice);
    }

    [AvaloniaTheory]
    [InlineData(SimulatedStudyState.Running, StudyScreenViewModel.RunningLockText, false)]
    [InlineData(SimulatedStudyState.Complete, StudyScreenViewModel.AcquiredLockText, true)]
    [InlineData(SimulatedStudyState.Failed, StudyScreenViewModel.AcquiredLockText, true)]
    [InlineData(SimulatedStudyState.Interrupted, StudyScreenViewModel.AcquiredLockText, true)]
    public void Outside_Draft_the_set_up_is_read_only_with_its_note(SimulatedStudyState state, string note, bool duplicateToChange)
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(state);
        using var study = new StudyScreenViewModel(id);

        Assert.True(study.IsSetupLocked);
        Assert.False(study.Setup.IsEditable);
        Assert.Equal(note, study.SetupLockText);
        Assert.Equal(duplicateToChange, study.ShowsDuplicateToChange);

        // A change that reaches a read-only section (a key on a focused toggle) is put back and never saved.
        study.Setup.Noise = !study.Setup.Noise;
        Assert.Equal(SimulatedUnitPhysics.Default.Noise, study.Setup.Noise);
        Assert.True(study.FlushSetup());
        Assert.Equal("{}", SimulationManager.Get(id)!.PhysicsJson);
    }

    [AvaloniaFact]
    public void The_Ribbon_places_the_sections_in_its_side_panel_read_only_with_dashed_outlines_and_full_contrast_text()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Complete));
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            var setup = view.GetVisualDescendants().OfType<SetupPanel>().Single();
            Assert.True(setup.IsEffectivelyVisible);
            foreach (var section in new Control[]
                     {
                         setup.FindControl<TechniqueSection>("TechniqueSection")!, setup.FindControl<GeometrySection>("GeometrySection")!,
                         setup.FindControl<DetectorSection>("DetectorSection")!, setup.FindControl<PhysicsSection>("PhysicsSection")!,
                         setup.FindControl<PlacementSection>("PlacementSection")!,
                     })
            {
                Assert.True(section.GetVisualDescendants().OfType<Rectangle>().Single(r => r.Classes.Contains("SetupLockedDash")).IsEffectivelyVisible);
                Assert.All(section.GetVisualDescendants().OfType<TextBox>(), box =>
                {
                    Assert.True(box.IsReadOnly);
                    Assert.True(box.IsEnabled);   // read-only, not disabled
                });
            }
            // the shared SetupLockNote and SetupPreviewControls have their own name scope: their inner names are found in the visual tree
            Assert.True(setup.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DuplicateToChangeButton").IsEffectivelyVisible);
            Assert.False(setup.FindControl<SetupPreviewControls>("PreviewControls")!.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Duplicate_to_Change_opens_a_new_Draft_with_the_same_set_up()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        using (var draft = new StudyScreenViewModel(id))
        {
            draft.Setup.MAs.Text = "90";
            Assert.True(draft.FlushSetup());
        }
        SimulationManager.Acquire(id, by: GlobalConfig.currentUser);
        using var study = new StudyScreenViewModel(id);
        int? opened = null;
        study.OpenStudyRequested += (_, copy) => opened = copy;

        study.DuplicateCommand.Execute(null);

        Assert.NotNull(opened);
        using var copy = new StudyScreenViewModel(opened.Value);
        Assert.True(copy.Setup.IsEditable);
        Assert.Equal("90", copy.Setup.MAs.Text);
    }

    [AvaloniaFact]
    public void A_recipe_part_opens_the_Set_up_tab()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        study.SelectedSidePanelTab = 3;
        var kv = study.RecipeParts.Single(p => p.Text == "120 kV");
        Assert.Equal(StudyStates.TechniqueSection, kv.Section);

        study.OpenSetupSectionCommand.Execute(kv.Section);

        Assert.Equal(0, study.SelectedSidePanelTab);
        Assert.Equal(StudyStates.TechniqueSection, study.RequestedSetupSection);
    }
}
