using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace Olympus_2.Services.Recording;

/// <summary>A part of the screen to record, in the screen's own pixels (left, top, width, height).</summary>
public sealed record ScreenRegion(int X, int Y, int Width, int Height)
{
    /// <summary>The region with an even width and height (the video encoder needs them) and at least 2 × 2 pixels.</summary>
    public ScreenRegion Even => this with { Width = Math.Max(2, Width & ~1), Height = Math.Max(2, Height & ~1) };
}

/// <summary>What to record: a screen region, the default microphone or not, the file and the frames a second.</summary>
public sealed record ScreenRecordingRequest(ScreenRegion Region, bool Microphone, string OutputPath, int FramesPerSecond = ScreenRecordingPlan.DefaultFramesPerSecond);

/// <summary>
/// Records a part of the screen (and the microphone, where the computer allows it) to a video file on this computer. Nothing is
/// sent anywhere. <see cref="LibVlcScreenRecorder"/> is the real one; tests use a fake.
/// </summary>
public interface IScreenRecorder
{
    /// <summary>True from a successful <see cref="Start"/> until <see cref="StopAsync"/> or a recording error.</summary>
    bool IsRecording { get; }

    /// <summary>Whether this computer can add the microphone to a recording.</summary>
    bool SupportsMicrophone { get; }

    /// <summary>What went wrong while recording (the engine reported an error), or null.</summary>
    string? Problem { get; }

    /// <summary>Starts recording; null when it started, else one sentence saying why it did not.</summary>
    string? Start(ScreenRecordingRequest request);

    /// <summary>Stops recording and closes the file (safe to call when not recording).</summary>
    Task StopAsync();
}

/// <summary>
/// The LibVLC input and options for a screen recording (pure, so they are tested without a screen): the <c>screen://</c> input
/// cut to the region, the default microphone as a second input on Windows (DirectShow), and an H.264 MP4 file.
/// </summary>
public static class ScreenRecordingPlan
{
    public const int DefaultFramesPerSecond = 15;

    /// <summary>The input LibVLC records from.</summary>
    public const string Input = "screen://";

    /// <summary>True where the microphone is added (Windows, through DirectShow); elsewhere the recording has no sound.</summary>
    public static bool MicrophoneSupported(bool isWindows) => isWindows;

    /// <summary>The media options of a recording, in order.</summary>
    public static IReadOnlyList<string> Options(ScreenRecordingRequest request, bool isWindows)
    {
        ArgumentNullException.ThrowIfNull(request);
        var r = request.Region.Even;
        var fps = Math.Clamp(request.FramesPerSecond, 1, 60).ToString(CultureInfo.InvariantCulture);
        var options = new List<string>
        {
            $":screen-fps={fps}",
            $":screen-left={r.X.ToString(CultureInfo.InvariantCulture)}",
            $":screen-top={r.Y.ToString(CultureInfo.InvariantCulture)}",
            $":screen-width={r.Width.ToString(CultureInfo.InvariantCulture)}",
            $":screen-height={r.Height.ToString(CultureInfo.InvariantCulture)}",
            ":live-caching=300",
        };
        var sound = request.Microphone && MicrophoneSupported(isWindows);
        if (sound)
        {
            // The default microphone as a second input, without a camera.
            options.Add(":input-slave=dshow://");
            options.Add(":dshow-vdev=none");
            options.Add(":dshow-adev=");
        }
        var audio = sound ? ",acodec=mp4a,ab=96,channels=1,samplerate=44100" : string.Empty;
        options.Add($":sout=#transcode{{vcodec=h264,vb=1500,fps={fps}{audio}}}:std{{access=file,mux=mp4,dst={Quoted(request.OutputPath)}}}");
        options.Add(":sout-keep");
        return options;
    }

    /// <summary>A value in double quotes for a LibVLC option chain: backslashes and quotes escaped.</summary>
    public static string Quoted(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}
