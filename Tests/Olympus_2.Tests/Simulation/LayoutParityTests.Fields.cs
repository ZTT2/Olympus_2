using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Panels;
using Olympus_2.Views.Simulation.Workspaces;
using Olympus_2.Views.Simulation.Workspaces.Notebook;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Field-level and panel parity in every state (review finding 6 of 6B): the kernel fields and the method and strength are reachable in
/// every workspace in all nine states (the five states, the Complete conditions and the queued job) — the editable field in Draft, its
/// read-only text otherwise — and every §3.4 panel is shown or one named click away.
/// </summary>
public partial class LayoutParityTests
{
    /// <summary>The method fields' read-only texts (outside Draft), in the order of <see cref="MethodFields"/>.</summary>
    public static IReadOnlyList<string> MethodReadOnlyFields { get; } = ["MethodReadOnly", "StrengthReadOnly"];

    /// <summary>The generic family's field: its box in Draft, its read-only text otherwise.</summary>
    private static string GenericField(bool editable) => editable ? "GenericBox" : "GenericReadOnly";

    /// <summary>
    /// The §3.4 panels the workspace must show (or have one named click away) for the study as it stands: Set-up (the Pipeline splits it
    /// across its node inspectors, so each part counts), Reconstructions, Ground truth, Details, the image (the shared preview until a
    /// reconstruction exists, then the hosted viewer), the job strip while a job runs, and the study browser in the Ribbon and Instrument.
    /// </summary>
    private static IEnumerable<string> ExpectedPanels(SimulationLayout layout, StudyScreenViewModel study)
    {
        if (layout == SimulationLayout.Pipeline)
            foreach (var part in PipelineSetupPartNames) yield return part;
        else yield return "Set-up";
        yield return "Reconstructions";
        yield return "Ground truth";
        yield return "Details";
        yield return study.ShowsPreviewPane ? "Preview" : "Viewer";
        if (study.ShowsJobStrip) yield return "Job strip";
        if (layout is SimulationLayout.Ribbon or SimulationLayout.Instrument) yield return "Study browser";
    }

    /// <summary>The Pipeline's Set-up parts, one per node inspector.</summary>
    private static readonly string[] PipelineSetupPartNames =
        ["Set-up › Placement", "Set-up › Technique", "Set-up › Geometry", "Set-up › Detector", "Set-up › Default reconstruction", "Set-up › Physics"];

    /// <summary>The §3.4 panels effectively visible in the workspace now.</summary>
    private static IEnumerable<string> PanelsShown(StudyScreenView view) =>
        view.WorkspaceView!.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).Select(c => c switch
        {
            SetupPanel or InstrumentConsole or NotebookSetupCells => "Set-up",
            PlacementSection => "Set-up › Placement",
            TechniqueSection => "Set-up › Technique",
            GeometrySection => "Set-up › Geometry",
            DetectorSection => "Set-up › Detector",
            ReconstructionSection => "Set-up › Default reconstruction",
            PhysicsSection or PipelineSetupParts => "Set-up › Physics",
            ReconstructionsPanel or ReconstructionFilmstrip => "Reconstructions",
            GroundTruthPanel => "Ground truth",
            DetailsPanel => "Details",
            PreviewImageView => "Preview",
            DicomViewerView => "Viewer",
            JobStrip => "Job strip",
            StudyBrowser => "Study browser",
            _ => null,
        }).OfType<string>();

    public static TheoryData<SimulationLayout, SimulatedStudyState, string> CasesOf(int part, int parts)
    {
        var data = new TheoryData<SimulationLayout, SimulatedStudyState, string>();
        foreach (var row in TestParts.Of(Cases(), part, parts)) data.Add(row);
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(CasesOf), 1, 3)]
    public Task Kernel_method_and_strength_fields_are_reachable_in_every_state_of_every_workspace_part_1_of_3(SimulationLayout layout, SimulatedStudyState state, string condition) => KernelAndMethodAreReachable(layout, state, condition);

    [AvaloniaTheory]
    [MemberData(nameof(CasesOf), 2, 3)]
    public Task Kernel_method_and_strength_fields_are_reachable_in_every_state_of_every_workspace_part_2_of_3(SimulationLayout layout, SimulatedStudyState state, string condition) => KernelAndMethodAreReachable(layout, state, condition);

    [AvaloniaTheory]
    [MemberData(nameof(CasesOf), 3, 3)]
    public Task Kernel_method_and_strength_fields_are_reachable_in_every_state_of_every_workspace_part_3_of_3(SimulationLayout layout, SimulatedStudyState state, string condition) => KernelAndMethodAreReachable(layout, state, condition);

    private static async Task KernelAndMethodAreReachable(SimulationLayout layout, SimulatedStudyState state, string condition)
    {
        using var db = TestDatabase.Create();
        var id = condition is "" or Queued ? SimulationPageTests.StudyIn(state)
            : ReconstructionsTests.CompleteStudy(condition == ReconstructionJob ? ReconstructionsTests.FilesHere : condition);
        using var study = new StudyScreenViewModel(id, settings: UserSimulationSettings.Default with { Layout = layout, AutoPreview = false, LayoutHintSeen = true });
        study.GroundTruth.ReadVolume = (_, token) =>
        {
            token.WaitHandle.WaitOne();
            throw new OperationCanceledException(token);
        };
        if (JobFor(condition, "pending") is not null)
        {
            await StudyPreviewTests.PumpUntil(() => study.StudyUid is not null, "the study did not load");
            study.Job = JobFor(condition, study.StudyUid!);
        }
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        Flyout? flyout = null;
        try
        {
            await StudyPreviewTests.PumpUntil(() => study.HasSetup, "the set-up did not load");
            var editable = state == SimulatedStudyState.Draft;
            Assert.Equal(editable, study.Setup.IsEditable);
            // SAFIRE-style, so the Strength field shows too (a load, not a user change)
            study.Setup.MethodPicker.Load(ReconstructionMethod.SafireStyle, 3);
            Dispatcher.UIThread.RunJobs();
            var where = $"{layout} in {state} {condition}";
            (var pickers, flyout) = LockedPickerKeyboardTests.ShowPickers(view, study);
            var method = pickers.OfType<MethodPicker>().First();
            var kernel = pickers.OfType<KernelPicker>().First();
            Assert.Same(study.Setup.MethodPicker, method.DataContext);
            Assert.Same(study.Setup.KernelPicker, kernel.DataContext);

            void AssertFields(Control picker, IEnumerable<string> shown, IEnumerable<string> hidden)
            {
                var controls = picker.GetVisualDescendants().OfType<Control>().ToList();
                Assert.All(shown, name => Assert.True(controls.Any(c => c.Name == name && c.IsEffectivelyVisible), $"{where}: {name} is not visible"));
                Assert.All(hidden, name => Assert.False(controls.Any(c => c.Name == name && c.IsEffectivelyVisible), $"{where}: {name} shows"));
            }
            AssertFields(method, editable ? MethodFields : MethodReadOnlyFields, editable ? MethodReadOnlyFields : MethodFields);
            AssertFields(kernel, KernelFields(editable), KernelFields(!editable));

            // the generic family: its one field (shown, as Set-up shows a stored generic kernel; no change is reported)
            study.Setup.KernelPicker!.Select("Standard");
            Dispatcher.UIThread.RunJobs();
            AssertFields(kernel, [GenericField(editable), editable ? "KernelNameBox" : "KernelNameReadOnly"], [GenericField(!editable), "TypeBox", "TypeReadOnly"]);
        }
        finally
        {
            flyout?.Hide();
            window.Close();
        }
    }
}
