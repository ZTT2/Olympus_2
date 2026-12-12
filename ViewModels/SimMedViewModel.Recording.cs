using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.Services.Recording;
using Olympus_2.ViewModels.SimMed;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Record the session (SMD.17, D-NEW-W6DEV): an opt-in video of the patient monitor window, with the room's sound from the default
/// microphone on Windows, saved on this computer only (<see cref="SimSessionRecordings"/>). A red Recording pill shows on the
/// console and on the monitor while it runs. Plan › Review of a saved run lists the recordings made during it; the run's events
/// are marks on the recording's timeline (chapters to jump to, captions under the picture).
/// </summary>
public sealed partial class SimMedViewModel
{
    private IScreenRecorder? _screenRecorder;
    private SimSessionRecordings? _recordings;
    private SimRecordingInfo? _recording;
    private DialogManager? _dialog;

    /// <summary>The recorder (LibVLC unless a test sets a fake).</summary>
    public IScreenRecorder ScreenRecorder
    {
        get => _screenRecorder ??= new LibVlcScreenRecorder();
        set => _screenRecorder = value;
    }

    /// <summary>Where recordings are kept (this computer's data folder unless a test sets another).</summary>
    public SimSessionRecordings Recordings
    {
        get => _recordings ??= SimSessionRecordings.Default;
        set => _recordings = value;
    }

    /// <summary>The patient monitor window's place on the screen, in screen pixels (set by the view); null while it is closed.</summary>
    public Func<ScreenRegion?>? MonitorRegion { get; set; }

    /// <summary>The time now (UTC); tests set it.</summary>
    public Func<DateTime> RecordingClock { get; set; } = () => DateTime.UtcNow;

    /// <summary>The page's dialogs (the video player for a recording).</summary>
    public DialogManager Dialog => _dialog ??= NewRecordingDialog();

    private static DialogManager NewRecordingDialog()
    {
        var dialog = new DialogManager();
        dialog.Register<VideoPlayerView, VideoPlayerViewModel>();
        return dialog;
    }

    /// <summary>Add the room's sound from the default microphone (Windows only).</summary>
    [ObservableProperty] private bool _recordMicrophone = true;

    /// <summary>What the last start or stop did, under the Record button.</summary>
    [ObservableProperty] private string _recordingMessage = string.Empty;

    public bool IsRecording => _recording is not null;

    public bool CanRecordMicrophone => ScreenRecorder.SupportsMicrophone;

    /// <summary>"Recording 03:12": the pill on the console and the monitor while a recording runs.</summary>
    public string RecordingText => _recording is { } r ? $"Recording {SimRunReview.Clock((RecordingClock() - r.StartedUtc).TotalSeconds)}" : string.Empty;

    public string RecordButtonText => IsRecording ? "Stop Recording" : "Record Session";

    public string RecordButtonTip => IsRecording
        ? "Stop recording and keep the video on this computer"
        : "Record the patient monitor window" + (CanRecordMicrophone ? " and the room's sound" : string.Empty) +
          " to a video on this computer; the run's events become marks on its timeline";

    /// <summary>Record Session / Stop Recording.</summary>
    [RelayCommand]
    private Task ToggleRecording() => IsRecording ? StopRecordingAsync() : Task.FromResult(StartRecording());

    /// <summary>Starts recording the monitor window; false (with <see cref="RecordingMessage"/>) when it can't.</summary>
    internal bool StartRecording()
    {
        if (IsDisposed || IsRecording) return false;
        if (!IsMonitorOpen || MonitorRegion?.Invoke() is not { Width: > 0, Height: > 0 } region)
        {
            RecordingMessage = "Open the patient monitor first: the recording shows the monitor window.";
            return false;
        }

        var started = RecordingClock();
        var path = Recordings.NewVideoPath(started);
        var microphone = RecordMicrophone && CanRecordMicrophone;
        if (ScreenRecorder.Start(new ScreenRecordingRequest(region, microphone, path)) is { } problem)
        {
            RecordingMessage = problem;
            return false;
        }

        _recording = new SimRecordingInfo { FileName = Path.GetFileName(path), StartedUtc = started, EndedUtc = started, Microphone = microphone };
        _recording.Sample(0, Physiology.Seconds);
        _recording.AddRun(_recorder.StartedAt, _recorder.StartSeconds);
        RecordingMessage = "Recording. The video stays on this computer.";
        RefreshRecording();
        return true;
    }

    /// <summary>Stops recording and keeps the video with its details (the runs going on and how its time maps to theirs).</summary>
    internal async Task StopRecordingAsync(string? why = null)
    {
        if (_recording is not { } info) return;
        _recording = null;
        info.EndedUtc = RecordingClock();
        info.AddRun(_recorder.StartedAt, _recorder.StartSeconds);
        RefreshRecording();
        await ScreenRecorder.StopAsync();
        var saved = Recordings.Save(info);
        RecordingMessage = (why is null ? string.Empty : why + " ") + (saved
            ? $"Saved \"{info.FileName}\" ({SimRunReview.Clock(info.LengthSeconds)}) on this computer."
            : $"The video \"{info.FileName}\" was kept, but its marks could not be saved.");
        if (ReviewedRun is { } run) LoadReviewRecordings(run);
    }

    /// <summary>Called by the page's clock: the pill's time, the clock points, and a recording the engine stopped.</summary>
    private void TickRecording()
    {
        if (_recording is not { } info) return;
        if (!ScreenRecorder.IsRecording)
        {
            _ = StopRecordingAsync(ScreenRecorder.Problem ?? "The recording stopped.");
            return;
        }
        info.Sample((RecordingClock() - info.StartedUtc).TotalSeconds, Physiology.Seconds);
        OnPropertyChanged(nameof(RecordingText));
    }

    /// <summary>Notes the run being saved, so its events map onto the video through the engine's clock.</summary>
    private void NoteRunForRecording() => _recording?.AddRun(_recorder.StartedAt, _recorder.StartSeconds);

    private void RefreshRecording()
    {
        foreach (var name in new[] { nameof(IsRecording), nameof(RecordingText), nameof(RecordButtonText), nameof(RecordButtonTip) })
            OnPropertyChanged(name);
    }

    // ------------------------------------------------------------------ review

    /// <summary>The recordings made during the saved run under review, on this computer.</summary>
    public BulkObservableCollection<SimRecordingRow> ReviewRecordings { get; } = new();

    public bool HasReviewRecordings => ReviewRecordings.Count > 0;

    private void LoadReviewRecordings(SimRunRecord? run)
    {
        IReadOnlyList<SimRecordingRow> rows = [];
        if (run is not null)
        {
            try
            {
                rows = Recordings.ForRun(run).Select(info => SimRecordingRow.Of(Recordings.VideoPath(info), info, SimSessionRecordings.Marks(run, info))).ToList();
            }
            catch (IOException e)
            {
                LogService.Warn("The session recordings could not be read.", e);
            }
            catch (UnauthorizedAccessException e)
            {
                LogService.Warn("The session recordings could not be read.", e);
            }
        }
        ReviewRecordings.ReplaceAll(rows);
        OnPropertyChanged(nameof(HasReviewRecordings));
    }

    /// <summary>Plays a recording from its start.</summary>
    [RelayCommand]
    private void PlayRecording(SimRecordingRow? row)
    {
        if (row is not null) Play(row, 0);
    }

    /// <summary>Plays a recording from one of its event marks (the debrief jumps there).</summary>
    [RelayCommand]
    private void PlayRecordingAt(RecordingMarkRow? mark)
    {
        if (mark is not null) Play(mark.Recording, (int)Math.Max(0, Math.Floor(mark.Mark.Seconds) - 2));
    }

    private void Play(SimRecordingRow row, int startAtSeconds)
    {
        if (!File.Exists(row.Path))
        {
            ReviewMessage = "The video is no longer on this computer.";
            return;
        }
        if (VideoEngine.TryGet() is not { } engine)
        {
            ReviewMessage = $"The video engine could not start. The video is {row.Path}.";
            return;
        }
        Dialog.CreateDialog(new VideoPlayerViewModel(Dialog, engine, row.Title, row.Path)
        {
            Chapters = SimSessionRecordings.Chapters(row.Marks),
            Captions = SimSessionRecordings.Captions(row.Marks),
            StartAtSeconds = startAtSeconds
        }).Dismissible().Show();
    }
}
