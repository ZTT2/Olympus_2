using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models.Cbt;
using Olympus_2.Services;

namespace Olympus_2.Models.SimMed;

/// <summary>A point that ties the recording's time to the patient engine's clock (both in seconds).</summary>
public sealed record RecordingClockPoint(double RecordingSeconds, double EngineSeconds);

/// <summary>A run that was going on during a recording: when it started (UTC) and the engine's seconds then.</summary>
public sealed record RecordingRunStart(DateTime StartedUtc, double EngineSeconds);

/// <summary>
/// A session recording's details (SMD.17), kept beside the video as <c>{name}.json</c>: when it started and ended, whether it has
/// sound, how its time maps to the engine's clock (time outs freeze the clock, not the video) and the runs that were going on.
/// </summary>
public sealed class SimRecordingInfo
{
    public string FileName { get; set; } = string.Empty;
    public DateTime StartedUtc { get; set; }
    public DateTime EndedUtc { get; set; }
    public bool Microphone { get; set; }
    public List<RecordingClockPoint> Clock { get; set; } = [];
    public List<RecordingRunStart> Runs { get; set; } = [];

    /// <summary>The recording's length in seconds.</summary>
    public double LengthSeconds => Math.Max(0, (EndedUtc - StartedUtc).TotalSeconds);

    /// <summary>
    /// Adds a clock point when the engine moved again after the video went on without it (a time out), so engine times map to
    /// the right place in the video. The first sample always adds one.
    /// </summary>
    public void Sample(double recordingSeconds, double engineSeconds)
    {
        if (Clock.Count == 0)
        {
            Clock.Add(new RecordingClockPoint(recordingSeconds, engineSeconds));
            _lastEngine = engineSeconds;
            return;
        }
        if (engineSeconds <= _lastEngine) return;   // frozen (time out) or not moved since the last sample
        _lastEngine = engineSeconds;
        var last = Clock[^1];
        var expected = last.RecordingSeconds + (engineSeconds - last.EngineSeconds);
        if (Math.Abs(recordingSeconds - expected) > SimSessionRecordings.ClockTolerance)
            Clock.Add(new RecordingClockPoint(recordingSeconds, engineSeconds));
    }

    private double _lastEngine = double.NegativeInfinity;

    /// <summary>Where an engine time falls in the recording (seconds), or null when there is no clock point yet.</summary>
    public double? RecordingTimeOf(double engineSeconds)
    {
        if (Clock.Count == 0) return null;
        var point = Clock.LastOrDefault(p => p.EngineSeconds <= engineSeconds) ?? Clock[0];
        return point.RecordingSeconds + (engineSeconds - point.EngineSeconds);
    }

    /// <summary>Notes a run going on during the recording (once per start time).</summary>
    public void AddRun(DateTime startedUtc, double engineSeconds)
    {
        var utc = SimSessionRecordings.AsUtc(startedUtc);
        if (Runs.Any(r => Math.Abs((r.StartedUtc - utc).TotalSeconds) < 1)) return;
        Runs.Add(new RecordingRunStart(utc, engineSeconds));
    }
}

/// <summary>One event mark: where it is in the recording, and its text.</summary>
public sealed record RecordingMark(double Seconds, string Text, SimEventKind Kind, SimEventLane Lane)
{
    public string Time => SimRunReview.Clock(Seconds);
}

/// <summary>
/// Session recordings of Sim Med (SMD.17, D-NEW-W6DEV): videos of the patient monitor window (with the room's sound on Windows)
/// in the <c>SimRecordings</c> folder of this computer's data folder, never synced or uploaded. A saved run finds its recordings
/// by time, and its event log becomes marks on the recording's timeline: chapters to jump to and captions under the picture.
/// </summary>
public sealed class SimSessionRecordings(string folder)
{
    public const string FolderName = "SimRecordings";
    public const string VideoExtension = ".mp4";
    public const string InfoExtension = ".json";

    /// <summary>Seconds the video and the engine may drift apart before a new clock point is kept.</summary>
    public const double ClockTolerance = 0.5;

    /// <summary>How long an event's caption shows under the picture.</summary>
    public const double CaptionSeconds = 4;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>The recordings of this computer's data folder.</summary>
    public static SimSessionRecordings Default => new(Path.Combine(GlobalConfig.appFolder, FolderName));

    public string Folder { get; } = folder;

    /// <summary>A new recording's video file: "Sim session 2026-12-12 101500.mp4" (a number is added when it exists); makes the folder.</summary>
    public string NewVideoPath(DateTime startedUtc)
    {
        Directory.CreateDirectory(Folder);
        var name = "Sim session " + startedUtc.ToLocalTime().ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture);
        var path = Path.Combine(Folder, name + VideoExtension);
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(Folder, $"{name} ({n}){VideoExtension}");
        return path;
    }

    /// <summary>Writes the recording's details beside its video; false (logged) when the file can't be written.</summary>
    public bool Save(SimRecordingInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(InfoPath(info.FileName), JsonSerializer.Serialize(info, Options));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("The session recording's details could not be saved.", e);
            return false;
        }
    }

    /// <summary>Every recording whose video is still there, newest first; a details file that can't be read is skipped.</summary>
    public IReadOnlyList<SimRecordingInfo> All()
    {
        if (!Directory.Exists(Folder)) return [];
        var list = new List<SimRecordingInfo>();
        foreach (var file in Directory.EnumerateFiles(Folder, "*" + InfoExtension))
        {
            try
            {
                if (JsonSerializer.Deserialize<SimRecordingInfo>(File.ReadAllText(file)) is { } info && File.Exists(VideoPath(info)))
                    list.Add(info);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                LogService.Warn($"Skipped the session recording details '{file}'.", e);
            }
        }
        return list.OrderByDescending(i => i.StartedUtc).ToList();
    }

    /// <summary>The recordings that overlap the saved run's time.</summary>
    public IReadOnlyList<SimRecordingInfo> ForRun(SimRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var start = AsUtc(run.StartedAt);
        var end = run.EndedAt > run.StartedAt ? AsUtc(run.EndedAt) : start.AddSeconds(run.DurationSeconds);
        return All().Where(i => i.StartedUtc <= end && i.EndedUtc >= start).ToList();
    }

    public string VideoPath(SimRecordingInfo info) => Path.Combine(Folder, Path.GetFileName(info.FileName));

    private string InfoPath(string videoFile) => Path.Combine(Folder, Path.GetFileNameWithoutExtension(videoFile) + InfoExtension);

    /// <summary>A stored time as UTC (the database gives it back without a kind).</summary>
    public static DateTime AsUtc(DateTime t) => t.Kind switch
    {
        DateTimeKind.Utc => t,
        DateTimeKind.Local => t.ToUniversalTime(),
        _ => DateTime.SpecifyKind(t, DateTimeKind.Utc)
    };

    /// <summary>
    /// The run's events as marks on the recording's timeline, in time order, inside the recording only. Through the engine clock
    /// when the recording noted the run (time outs kept apart); else by wall time from the run's start.
    /// </summary>
    public static IReadOnlyList<RecordingMark> Marks(SimRunRecord run, SimRecordingInfo info)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(info);
        var start = AsUtc(run.StartedAt);
        var noted = info.Runs.FirstOrDefault(r => Math.Abs((r.StartedUtc - start).TotalSeconds) < 1);
        var length = info.LengthSeconds;
        var offset = (start - info.StartedUtc).TotalSeconds;
        var marks = new List<RecordingMark>();
        foreach (var e in run.Events)
        {
            var at = noted is not null && info.RecordingTimeOf(noted.EngineSeconds + e.Seconds) is { } mapped ? mapped : offset + e.Seconds;
            if (at < 0 || at > length) continue;
            marks.Add(new RecordingMark(at, e.Text, e.Kind, e.Lane));
        }
        return marks.OrderBy(m => m.Seconds).ToList();
    }

    /// <summary>The marks a debrief jumps to (phases, warnings, dangers, assessments and decisions) as the player's chapters.</summary>
    public static IReadOnlyList<CbtChapter> Chapters(IReadOnlyList<RecordingMark> marks) =>
        marks.Where(m => m.Kind != SimEventKind.Note || m.Lane == SimEventLane.Phase)
            .Select(m => new CbtChapter((int)Math.Floor(m.Seconds), m.Text))
            .ToList();

    /// <summary>Every mark as a caption under the picture, for <see cref="CaptionSeconds"/>.</summary>
    public static IReadOnlyList<CaptionCue> Captions(IReadOnlyList<RecordingMark> marks) =>
        marks.Select(m => new CaptionCue((long)(m.Seconds * 1000), (long)((m.Seconds + CaptionSeconds) * 1000), m.Text)).ToList();
}
