using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.Recording;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.SimMed;

/// <summary>
/// Record the session (SMD.17): the LibVLC options of a screen recording, the clock that keeps time outs apart, the run's events as
/// marks on the recording's timeline, the recordings kept beside their details, and the console's opt-in Record / Stop with a
/// fake recorder (no screen or microphone needed).
/// </summary>
public class SimMedSessionRecordingTests : IDisposable
{
    private readonly string _folder = Path.Combine(TestEnvironment.Root, "sim-recordings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private sealed class FakeRecorder : IScreenRecorder
    {
        public ScreenRecordingRequest? Request { get; private set; }
        public bool IsRecording { get; set; }
        public bool SupportsMicrophone { get; init; } = true;
        public string? Problem { get; set; }
        public string? Refuse { get; init; }
        public int Stops { get; private set; }

        public string? Start(ScreenRecordingRequest request)
        {
            if (Refuse is not null) return Refuse;
            Request = request;
            File.WriteAllText(request.OutputPath, "video");
            IsRecording = true;
            return null;
        }

        public Task StopAsync()
        {
            Stops++;
            IsRecording = false;
            return Task.CompletedTask;
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void The_plan_records_the_region_with_even_sides_and_the_microphone_only_on_windows(bool windows, bool sound)
    {
        var options = ScreenRecordingPlan.Options(new ScreenRecordingRequest(new ScreenRegion(-1920, 40, 1281, 721), true, @"C:\Data\Sim ""A"".mp4"), windows);

        Assert.Contains(":screen-left=-1920", options);
        Assert.Contains(":screen-top=40", options);
        Assert.Contains(":screen-width=1280", options);
        Assert.Contains(":screen-height=720", options);
        Assert.Equal(sound, options.Contains(":input-slave=dshow://"));
        var sout = Assert.Single(options, o => o.StartsWith(":sout=", StringComparison.Ordinal));
        Assert.Equal(sound, sout.Contains("acodec=mp4a", StringComparison.Ordinal));
        Assert.Contains(@"dst=""C:\\Data\\Sim \""A\"".mp4""", sout);
    }

    [Fact]
    public void The_clock_keeps_a_time_out_apart_so_later_events_land_where_they_happened_in_the_video()
    {
        var info = new SimRecordingInfo();
        info.Sample(0, 100);
        info.Sample(5, 105);          // in step: no new point
        info.Sample(20, 105);         // a 15 s time out: the engine stood still
        info.Sample(21, 106);         // moving again, 15 s behind the video
        Assert.Equal(2, info.Clock.Count);
        Assert.Equal(3, info.RecordingTimeOf(103));
        Assert.Equal(24, info.RecordingTimeOf(109));
    }

    [Fact]
    public void A_runs_events_become_marks_inside_the_recording_through_the_engine_clock_or_by_wall_time()
    {
        var start = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        var vitals = new VitalsSnapshot(80, 120, 80, 98, 14);
        var run = new SimRunRecord
        {
            StartedAt = DateTime.SpecifyKind(start, DateTimeKind.Unspecified),   // as the database gives it back
            EndedAt = start.AddMinutes(5),
            Events =
            [
                new SimEvent(2, "Before the recording", SimEventKind.Note, SimEventLane.Other, vitals),
                new SimEvent(30, "Phase: Primary survey", SimEventKind.Note, SimEventLane.Phase, vitals),
                new SimEvent(40, "Decision: tourniquet", SimEventKind.TeamDecision, SimEventLane.Decisions, vitals),
                new SimEvent(50, "SpO2 note", SimEventKind.Note, SimEventLane.Other, vitals),
            ]
        };
        var info = new SimRecordingInfo { StartedUtc = start.AddSeconds(10), EndedUtc = start.AddSeconds(100) };

        var byWallTime = SimSessionRecordings.Marks(run, info);
        Assert.Equal([20d, 30, 40], byWallTime.Select(m => m.Seconds));     // the event before the recording is left out

        info.AddRun(start, 500);                                             // the run started at engine 500 s
        info.Sample(0, 510);
        info.Sample(30, 510);                                                // a 30 s time out at the start
        info.Sample(31, 511);
        var byClock = SimSessionRecordings.Marks(run, info);
        Assert.Equal([50d, 60, 70], byClock.Select(m => m.Seconds));

        var chapters = SimSessionRecordings.Chapters(byClock);
        Assert.Equal(["Phase: Primary survey", "Decision: tourniquet"], chapters.Select(c => c.Title));   // plain notes are captions only
        var captions = SimSessionRecordings.Captions(byClock);
        Assert.Equal((60_000L, 64_000L), (captions[1].StartMs, captions[1].EndMs));
    }

    [Fact]
    public void Recordings_are_kept_beside_their_details_and_found_by_the_runs_time()
    {
        var store = new SimSessionRecordings(_folder);
        var start = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        var path = store.NewVideoPath(start);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(path, "video");
        Assert.NotEqual(path, store.NewVideoPath(start));                    // a second one gets a number
        Assert.True(store.Save(new SimRecordingInfo { FileName = Path.GetFileName(path), StartedUtc = start, EndedUtc = start.AddMinutes(10) }));
        store.Save(new SimRecordingInfo { FileName = "gone.mp4", StartedUtc = start, EndedUtc = start.AddMinutes(10) });   // its video was deleted

        Assert.Equal(Path.GetFileName(path), Assert.Single(store.All()).FileName);
        Assert.Single(store.ForRun(new SimRunRecord { StartedAt = start.AddMinutes(5), EndedAt = start.AddMinutes(20) }));
        Assert.Empty(store.ForRun(new SimRunRecord { StartedAt = start.AddMinutes(11), EndedAt = start.AddMinutes(20) }));
    }

    [Fact]
    public async Task Recording_is_opt_in_needs_the_monitor_and_its_marks_show_in_the_review_of_the_saved_run()
    {
        using var db = TestDatabase.Create();
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var time = new DateTime(2026, 12, 2, 12, 0, 0);
            using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
            var now = DateTime.UtcNow;
            var recorder = new FakeRecorder();
            vm.ScreenRecorder = recorder;
            vm.Recordings = new SimSessionRecordings(_folder);
            vm.RecordingClock = () => now;
            vm.MonitorRegion = () => new ScreenRegion(0, 0, 1024, 768);
            Assert.False(vm.IsRecording);                                    // off until the instructor starts it

            vm.IsMonitorOpen = false;
            await vm.ToggleRecordingCommand.ExecuteAsync(null);
            Assert.False(vm.IsRecording);
            Assert.Contains("Open the patient monitor", vm.RecordingMessage);

            vm.IsMonitorOpen = true;
            await vm.ToggleRecordingCommand.ExecuteAsync(null);
            Assert.True(vm.IsRecording);
            Assert.True(recorder.Request!.Microphone);
            Assert.StartsWith(_folder, recorder.Request.OutputPath);
            for (var i = 0; i < 8; i++)
            {
                now = now.AddSeconds(0.25);
                vm.Monitor.Advance(0.25);
                vm.Tick();
            }
            Assert.Equal("Recording 00:02", vm.RecordingText);
            vm.Physiology.RecordDecision("call the surgeon");
            vm.SaveRunCommand.Execute(null);
            now = now.AddSeconds(3);

            await vm.ToggleRecordingCommand.ExecuteAsync(null);
            Assert.False(vm.IsRecording);
            Assert.Equal(1, recorder.Stops);
            Assert.Contains("on this computer", vm.RecordingMessage);

            vm.ReviewRunCommand.Execute(vm.SavedRuns.First());
            var recording = Assert.Single(vm.ReviewRecordings);
            var mark = Assert.Single(recording.MarkRows, m => m.Text.Contains("call the surgeon", StringComparison.Ordinal));
            Assert.InRange(mark.Mark.Seconds, 1.5, 2.5);
            Assert.Contains("with sound", recording.Detail);
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    [Fact]
    public async Task Closing_the_monitor_or_an_engine_error_stops_the_recording_and_keeps_the_video()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
        var recorder = new FakeRecorder();
        vm.ScreenRecorder = recorder;
        vm.Recordings = new SimSessionRecordings(_folder);
        vm.MonitorRegion = () => new ScreenRegion(0, 0, 640, 480);
        vm.IsMonitorOpen = true;

        Assert.True(vm.StartRecording());
        vm.IsMonitorOpen = false;
        Assert.False(vm.IsRecording);
        Assert.Contains("monitor closed", vm.RecordingMessage);

        vm.IsMonitorOpen = true;
        Assert.True(vm.StartRecording());
        recorder.IsRecording = false;
        recorder.Problem = "The recording stopped: the video engine reported an error.";
        vm.Tick();
        Assert.False(vm.IsRecording);
        Assert.Contains("video engine reported an error", vm.RecordingMessage);
        await Task.Yield();
        Assert.Equal(2, new SimSessionRecordings(_folder).All().Count);

        var refusing = new FakeRecorder { Refuse = "Recording needs the video engine, which could not start on this computer." };
        vm.ScreenRecorder = refusing;
        Assert.False(vm.StartRecording());
        Assert.StartsWith("Recording needs the video engine", vm.RecordingMessage);
    }
}
