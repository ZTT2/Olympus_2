using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels.SimMed;

/// <summary>One session recording of a saved run in Plan › Review (SMD.17): its video, when, how long, and its event marks.</summary>
public sealed class SimRecordingRow
{
    private SimRecordingRow(string path, SimRecordingInfo info, IReadOnlyList<RecordingMark> marks)
    {
        Path = path;
        Info = info;
        Marks = marks;
        MarkRows = marks.Where(m => m.Kind != SimEventKind.Note || m.Lane == SimEventLane.Phase).Select(m => new RecordingMarkRow(this, m)).ToList();
    }

    public static SimRecordingRow Of(string path, SimRecordingInfo info, IReadOnlyList<RecordingMark> marks) => new(path, info, marks);

    public string Path { get; }
    public SimRecordingInfo Info { get; }

    /// <summary>Every event of the run inside the recording (the captions).</summary>
    public IReadOnlyList<RecordingMark> Marks { get; }

    /// <summary>The marks a debrief jumps to: phases, warnings, dangers, assessments and decisions.</summary>
    public IReadOnlyList<RecordingMarkRow> MarkRows { get; }

    public string Title => System.IO.Path.GetFileNameWithoutExtension(Info.FileName);

    /// <summary>"14:02 · 12:30 long · with sound · 8 marks".</summary>
    public string Detail => string.Join(" · ", new[]
    {
        Info.StartedUtc.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture),
        SimRunReview.Clock(Info.LengthSeconds) + " long",
        Info.Microphone ? "with sound" : "no sound",
        MarkRows.Count == 1 ? "1 mark" : $"{MarkRows.Count} marks"
    });
}

/// <summary>One event mark of a recording: where it is (m:ss) and what happened; a click plays the video from there.</summary>
public sealed record RecordingMarkRow(SimRecordingRow Recording, RecordingMark Mark)
{
    public string Time => Mark.Time;
    public string Text => Mark.Text;
}
