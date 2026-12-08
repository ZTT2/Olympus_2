using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using Olympus_2.Data;
using Whisper.net;

namespace Olympus_2.Services;

/// <summary>Push-to-talk audio: 16 kHz mono samples between <see cref="Start"/> and <see cref="Stop"/>.</summary>
public interface IVoiceRecorder : IDisposable
{
    void Start();

    /// <summary>Stops and returns what was heard (at most <see cref="SimMedVoice.MaxSeconds"/>).</summary>
    float[] Stop();
}

/// <summary>Speech to text, offline.</summary>
public interface ISpeechToText : IDisposable
{
    Task<string> TranscribeAsync(float[] samples, CancellationToken cancellationToken = default);
}

/// <summary>
/// Voice orders (D158): push-to-talk on the console's microphone, recognised offline by Whisper (whisper.cpp through
/// Whisper.net) with the base English model, which is downloaded once (142 MB, SHA-1 checked) when the instructor asks.
/// Nothing leaves the computer after that. Windows only for now (the microphone goes through WinMM).
/// </summary>
public static class SimMedVoice
{
    public const int SampleRate = 16000;
    public const int MaxSeconds = 20;
    public const string ModelFile = "ggml-base.en.bin";
    public const string ModelSha1 = "137c40403d78fd54d454da0f9bd998f78703390c";
    public const long ModelBytesApprox = 148_000_000;
    public static readonly Uri ModelUrl = new("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.en.bin");

    /// <summary>Words Whisper should expect: the drugs, so "rocuronium" isn't heard as "rock your onium".</summary>
    public const string Prompt =
        "Orders: push 5 mg ketamine, give 1 mg adrenaline, ketamine 1.5 mg/kg, rocuronium, propofol, epinephrine 1 mg, norepinephrine 0.1 mcg/kg/min, amiodarone 300 mg, " +
        "atropine, adenosine, naloxone, midazolam, fentanyl, tranexamic acid, alteplase, tenecteplase, intubate, oxygen, " +
        "defibrillate, CPR, hr 140, bp 90/50 over 2 minutes, VT, VF, AF.";

    public static bool IsSupported => OperatingSystem.IsWindows();

    /// <summary>Where the model is kept: the data folder's Voice folder (per installation, not synced).</summary>
    public static string ModelPath => Path.Combine(GlobalConfig.appFolder, "Voice", ModelFile);

    public static bool HasModel => File.Exists(ModelPath);

    /// <summary>
    /// Downloads the model to <see cref="ModelPath"/>, checking its SHA-1; reports progress 0 to 1. Returns null when done,
    /// else what went wrong (nothing is left half-written).
    /// </summary>
    public static async Task<string?> DownloadModelAsync(IProgress<double>? progress, CancellationToken ct, HttpMessageHandler? handler = null,
        Uri? url = null, string? expectedSha1 = null, string? target = null)
    {
        target ??= ModelPath;
        var part = target + ".part";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            http.Timeout = TimeSpan.FromMinutes(30);
            using var response = await http.GetAsync(url ?? ModelUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? ModelBytesApprox;
            using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var file = File.Create(part))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    sha1.AppendData(buffer, 0, read);
                    done += read;
                    progress?.Report(Math.Min(1, (double)done / total));
                }
            }
            if (!Convert.ToHexString(sha1.GetHashAndReset()).Equals(expectedSha1 ?? ModelSha1, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(part);
                return "The download didn't match the expected model, so it wasn't kept. Try again.";
            }
            File.Move(part, target, overwrite: true);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryDelete(part);
            return "Download stopped.";
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException)
        {
            LogService.Warn("Voice model download failed", e);
            TryDelete(part);
            return "Couldn't download the voice model: " + e.Message;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The console's default microphone, or null where voice isn't supported.</summary>
    public static IVoiceRecorder? CreateRecorder() => OperatingSystem.IsWindows() ? new WinMmVoiceRecorder() : null;

    /// <summary>Whisper over the downloaded model, prompted with the drug names.</summary>
    public static ISpeechToText CreateRecognizer(string modelPath) => new WhisperSpeechToText(modelPath);

    /// <summary>Whisper over the downloaded model with a prompt of the caller's (the testing dialog's voice entry: readings).</summary>
    public static ISpeechToText CreateRecognizer(string modelPath, string prompt) => new WhisperSpeechToText(modelPath, prompt);

    /// <summary>Whisper's encoder frames per second of audio (1500 for its 30 s window).</summary>
    public const int ContextFramesPerSecond = 50;

    /// <summary>The smallest audio context used: below this the base model starts to make words up.</summary>
    public const int MinAudioContext = 512;

    /// <summary>
    /// How much of Whisper's 30 s window to encode for a clip: the clip plus a margin, in steps of 64, at least
    /// <see cref="MinAudioContext"/>. A 2 s order encodes about a third of the window instead of all of it, which is
    /// most of the wait.
    /// </summary>
    public static int AudioContextFor(int sampleCount)
    {
        var frames = (int)Math.Ceiling(sampleCount * (double)ContextFramesPerSecond / SampleRate) + 128;
        var stepped = (frames + 63) / 64 * 64;
        return Math.Clamp(stepped, MinAudioContext, 1500);
    }

    /// <summary>
    /// Cuts the quiet before and after the speech (20 ms frames quieter than a tenth of the loudest), keeping 250 ms
    /// either side. Returns an empty array when nothing louder than room noise was heard.
    /// </summary>
    public static float[] TrimSilence(float[] samples)
    {
        const int frame = SampleRate / 50;
        const int pad = SampleRate / 4;
        var frames = samples.Length / frame;
        if (frames == 0) return [];
        var rms = new double[frames];
        double peak = 0;
        for (var f = 0; f < frames; f++)
        {
            double sum = 0;
            for (var i = f * frame; i < (f + 1) * frame; i++) sum += samples[i] * (double)samples[i];
            rms[f] = Math.Sqrt(sum / frame);
            peak = Math.Max(peak, rms[f]);
        }
        if (peak < 0.002) return [];
        var threshold = Math.Max(0.002, peak * 0.1);
        var first = Array.FindIndex(rms, r => r >= threshold);
        var last = Array.FindLastIndex(rms, r => r >= threshold);
        var start = Math.Max(0, first * frame - pad);
        var end = Math.Min(samples.Length, (last + 1) * frame + pad);
        return samples[start..end];
    }
}

/// <summary>The default Windows microphone through WinMM, 16 kHz mono.</summary>
[SupportedOSPlatform("windows")]
public sealed class WinMmVoiceRecorder : IVoiceRecorder
{
    private readonly object _gate = new();
    private readonly List<float> _samples = [];
    private WaveIn? _wave;

    public void Start()
    {
        Stop();
        lock (_gate) _samples.Clear();
        _wave = new WaveIn { WaveFormat = new WaveFormat(SimMedVoice.SampleRate, 16, 1), BufferMilliseconds = 100 };
        _wave.DataAvailable += (_, e) =>
        {
            lock (_gate)
            {
                for (var i = 0; i + 1 < e.BytesRecorded && _samples.Count < SimMedVoice.SampleRate * SimMedVoice.MaxSeconds; i += 2)
                    _samples.Add(BitConverter.ToInt16(e.Buffer, i) / 32768f);
            }
        };
        _wave.StartRecording();
    }

    public float[] Stop()
    {
        if (_wave is { } w)
        {
            _wave = null;
            w.StopRecording();
            w.Dispose();
        }
        lock (_gate) return [.. _samples];
    }

    public void Dispose() => Stop();
}

/// <summary>
/// Whisper (whisper.cpp) with the English base model, prompted with the drug names. Built for short orders: silence is
/// trimmed, only as much of the 30 s window as the clip needs is encoded (one processor per context size, kept), and
/// decoding is greedy, single segment, without the slow retry at higher temperatures.
/// </summary>
public sealed class WhisperSpeechToText : ISpeechToText
{
    private readonly WhisperFactory _factory;
    private readonly Dictionary<int, WhisperProcessor> _processors = [];
    private readonly object _gate = new();
    private readonly string _prompt;

    /// <param name="prompt">Words Whisper should expect; Sim Med's drug names when not given.</param>
    public WhisperSpeechToText(string modelPath, string? prompt = null)
    {
        _prompt = prompt ?? SimMedVoice.Prompt;
        _factory = WhisperFactory.FromPath(modelPath);
        Processor(SimMedVoice.MinAudioContext);
    }

    private WhisperProcessor Processor(int audioContext)
    {
        lock (_gate)
        {
            if (_processors.TryGetValue(audioContext, out var p)) return p;
            p = _factory.CreateBuilder()
                .WithLanguage("en")
                .WithPrompt(_prompt)
                .WithAudioContextSize(audioContext)
                .WithThreads(Math.Clamp(Environment.ProcessorCount / 2, 2, 8))
                .WithSingleSegment()
                .WithNoContext()
                .WithTemperatureInc(0)
                .Build();
            _processors[audioContext] = p;
            return p;
        }
    }

    public async Task<string> TranscribeAsync(float[] samples, CancellationToken cancellationToken = default)
    {
        var speech = SimMedVoice.TrimSilence(samples);
        if (speech.Length == 0) return string.Empty;
        var text = new StringBuilder();
        await foreach (var segment in Processor(SimMedVoice.AudioContextFor(speech.Length)).ProcessAsync(speech, cancellationToken).ConfigureAwait(false))
            text.Append(segment.Text);
        return text.ToString();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var p in _processors.Values) p.Dispose();
            _processors.Clear();
        }
        _factory.Dispose();
    }
}
