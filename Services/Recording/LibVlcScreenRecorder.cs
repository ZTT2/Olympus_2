using System;
using System.IO;
using System.Threading.Tasks;
using LibVLCSharp.Shared;

namespace Olympus_2.Services.Recording;

/// <summary>
/// Records a screen region to an MP4 file with the shared LibVLC engine (<see cref="VideoEngine"/>, already used for CBT videos):
/// the <c>screen://</c> input plus, on Windows, the default microphone (<see cref="ScreenRecordingPlan"/>). The file stays on this
/// computer. Stopping runs off the UI thread (LibVLC's stop waits for the file to close).
/// </summary>
public sealed class LibVlcScreenRecorder : IScreenRecorder, IDisposable
{
    private readonly object _gate = new();
    private MediaPlayer? _player;
    private Media? _media;
    private volatile bool _recording;
    private volatile string? _problem;

    public bool IsRecording => _recording;

    public bool SupportsMicrophone => ScreenRecordingPlan.MicrophoneSupported(OperatingSystem.IsWindows());

    public string? Problem => _problem;

    public string? Start(ScreenRecordingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_recording) return "A recording is already running.";
        if (VideoEngine.TryGet() is not { } engine) return "Recording needs the video engine, which could not start on this computer.";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(request.OutputPath)!);
            lock (_gate)
            {
                _problem = null;
                _media = new Media(engine, ScreenRecordingPlan.Input, FromType.FromLocation);
                foreach (var option in ScreenRecordingPlan.Options(request, OperatingSystem.IsWindows())) _media.AddOption(option);
                _player = new MediaPlayer(engine);
                _player.EncounteredError += (_, _) =>
                {
                    _problem = "The recording stopped: the video engine reported an error.";
                    _recording = false;
                    LogService.Warn($"Screen recording to '{request.OutputPath}' failed.");
                };
                if (!_player.Play(_media))
                {
                    Release();
                    return "The recording could not start.";
                }
                _recording = true;
            }
            LogService.Info($"Screen recording started: {request.OutputPath}");
            return null;
        }
        catch (Exception e) when (e is VLCException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            LogService.Warn("Screen recording could not start.", e);
            Release();
            return "The recording could not start: " + e.Message;
        }
    }

    public Task StopAsync()
    {
        MediaPlayer? player;
        lock (_gate)
        {
            player = _player;
            _recording = false;
        }
        if (player is null) return Task.CompletedTask;
        return Task.Run(() =>
        {
            try
            {
                player.Stop();
            }
            catch (Exception e) when (e is VLCException or InvalidOperationException)
            {
                LogService.Warn("Stopping the screen recording failed.", e);
            }
            lock (_gate) Release();
        });
    }

    private void Release()
    {
        _player?.Dispose();
        _player = null;
        _media?.Dispose();
        _media = null;
        _recording = false;
    }

    public void Dispose()
    {
        lock (_gate) Release();
    }
}
