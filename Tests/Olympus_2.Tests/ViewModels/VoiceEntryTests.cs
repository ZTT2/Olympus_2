using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Voice entry in the testing dialog: hold to talk into the reading or notes box that had focus.</summary>
public class VoiceEntryTests
{
    private sealed class FakeRecorder(int samples) : IVoiceRecorder
    {
        public int Starts { get; private set; }
        public void Start() => Starts++;
        public float[] Stop() => new float[samples];
        public void Dispose() { }
    }

    private sealed class FakeSpeech(string text) : ISpeechToText
    {
        public Task<string> TranscribeAsync(float[] samples, CancellationToken cancellationToken = default) => Task.FromResult(text);
        public void Dispose() { }
    }

    private sealed class Editor(IDisposable db, TestSessionEditorViewModel vm, string model) : IDisposable
    {
        public TestSessionEditorViewModel Vm { get; } = vm;
        public string Model { get; } = model;

        public void Dispose()
        {
            if (File.Exists(Model)) File.Delete(Model);
            db.Dispose();
        }
    }

    private static Editor Open(string heard, bool withModel = true, FakeRecorder? recorder = null)
    {
        var test = new SuiteTest
        {
            Id = "dose", Name = "Test dose", Section = "Section", Formula = "{x}", ResultUnit = "mGy", Decimals = 2,
            Kind = SuiteTest.Numeric, Limits = new SuiteLimits { Min = "0", Max = "10" },
            Inputs = { new SuiteInput { Id = "x", Label = "Dose", Unit = "mGy", Readings = "1" } }
        };
        var definition = new SuiteDefinition { Tests = { test } };
        var assignment = new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
        var (db, site, unit) = Setup();
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2025, 9, 1), "Physicist", assignment);
        var model = Path.Combine(Path.GetTempPath(), "olympus-voice-entry-" + Guid.NewGuid().ToString("N") + ".bin");
        if (withModel) File.WriteAllText(model, "model");
        recorder ??= new FakeRecorder(SimMedVoice.SampleRate * 2);
        var vm = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!, session)
        {
            VoiceSupported = true,
            VoiceModelPath = model,
            RecorderFactory = () => recorder,
            RecognizerFactory = _ => new FakeSpeech(heard),
        };
        return new Editor(db, vm, model);
    }

    private static async Task Say(TestSessionEditorViewModel vm)
    {
        vm.StartVoiceCommand.Execute(null);
        Assert.True(vm.IsListening);
        await vm.StopVoiceCommand.ExecuteAsync(null);
        Assert.False(vm.IsListening);
    }

    [AvaloniaFact]
    public async Task A_spoken_reading_fills_the_focused_box_and_is_evaluated()
    {
        using var e = Open("One point two five.");
        var reading = e.Vm.Tests.Single().Inputs.Single().Readings[0];
        e.Vm.SetVoiceField(VoiceField.ForReading(reading));
        await Say(e.Vm);
        Assert.Equal("1.25", reading.Value);
        Assert.Equal(TestStatus.Pass, e.Vm.Tests.Single().Status);
        Assert.StartsWith("Dose: 1.25", e.Vm.VoiceStatus);
    }

    [AvaloniaFact]
    public async Task Words_without_one_number_leave_the_reading_alone()
    {
        using var e = Open("Thank you.");
        var reading = e.Vm.Tests.Single().Inputs.Single().Readings[0];
        reading.Value = "3";
        e.Vm.SetVoiceField(VoiceField.ForReading(reading));
        await Say(e.Vm);
        Assert.Equal("3", reading.Value);
        Assert.Contains("no single number", e.Vm.VoiceStatus);
    }

    [AvaloniaFact]
    public async Task Spoken_notes_are_added_to_the_notes()
    {
        using var e = Open(" Collimator light slightly dim.");
        var entry = e.Vm.Tests.Single();
        entry.Notes = "Checked.";
        e.Vm.SetVoiceField(VoiceField.ForNotes("the notes", () => entry.Notes, v => entry.Notes = v));
        await Say(e.Vm);
        Assert.Equal("Checked. Collimator light slightly dim.", entry.Notes);
    }

    [AvaloniaFact]
    public void Without_a_box_nothing_is_recorded()
    {
        var recorder = new FakeRecorder(SimMedVoice.SampleRate);
        using var e = Open("12", recorder: recorder);
        e.Vm.StartVoiceCommand.Execute(null);
        Assert.False(e.Vm.IsListening);
        Assert.Equal(0, recorder.Starts);
        Assert.Contains("Click in a reading or notes box", e.Vm.VoiceStatus);
    }

    [AvaloniaFact]
    public async Task Without_the_model_it_asks_before_downloading()
    {
        using var e = Open("12", withModel: false);
        var downloads = 0;
        e.Vm.DownloadVoice = (_, _, target) =>
        {
            downloads++;
            File.WriteAllText(target, "model");
            return Task.FromResult<string?>(null);
        };
        e.Vm.SetVoiceField(VoiceField.ForReading(e.Vm.Tests.Single().Inputs.Single().Readings[0]));
        e.Vm.StartVoiceCommand.Execute(null);
        Assert.True(e.Vm.IsAskingVoiceDownload);
        Assert.False(e.Vm.IsListening);
        Assert.Equal(0, downloads);

        await e.Vm.DownloadVoiceModel();
        Assert.Equal(1, downloads);
        Assert.True(e.Vm.HasVoiceModel);
        Assert.StartsWith("Voice model ready", e.Vm.VoiceStatus);
    }

    [AvaloniaFact]
    public async Task Closing_the_dialog_stops_listening()
    {
        using var e = Open("12");
        e.Vm.SetVoiceField(VoiceField.ForReading(e.Vm.Tests.Single().Inputs.Single().Readings[0]));
        e.Vm.StartVoiceCommand.Execute(null);
        e.Vm.RequestClose();
        Assert.False(e.Vm.IsListening);
        await e.Vm.StopVoiceCommand.ExecuteAsync(null);
        Assert.Null(e.Vm.Tests.Single().Inputs.Single().Readings[0].Value);
    }
}
