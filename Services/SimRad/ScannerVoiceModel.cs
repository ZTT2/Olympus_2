using System;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ICSharpCode.SharpZipLib.BZip2;
using NAudio.Wave;
using Olympus_2.Data;
using SherpaOnnx;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// The scanner room's neural voice (D280): Kokoro (82M parameters, int8, English, Apache-2.0) through sherpa-onnx, downloaded once
/// when the instructor asks (103 MB, SHA-256 checked) into the data folder's Voice folder and unpacked there. Speech is made on this
/// computer; nothing leaves it after the download.
/// </summary>
public static class ScannerVoiceModel
{
    public const string ModelName = "kokoro-int8-en-v0_19";
    public const string ArchiveSha256 = "c9f0dd393615805b0bab050c340834d5e684e732aec91c0e860cd30e982c08bd";
    public const long ArchiveBytes = 103_248_205;
    public static readonly Uri ArchiveUrl = new($"https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/{ModelName}.tar.bz2");

    /// <summary>The Kokoro voices used: a calm British voice for the scanner, American voices for the patient.</summary>
    public const int ScannerSpeakerId = 7;      // bf_emma
    public const int FemalePatientSpeakerId = 3; // af_sarah
    public const int MalePatientSpeakerId = 6;   // am_michael

    /// <summary>Where the unpacked model is kept (per installation, not synced).</summary>
    public static string ModelFolder => Path.Combine(GlobalConfig.appFolder, "Voice", ModelName);

    public static bool HasModel => IsComplete(ModelFolder);

    /// <summary>A folder holds a usable model: the network, the voices, the tokens and the espeak-ng data.</summary>
    public static bool IsComplete(string folder) =>
        Directory.Exists(folder)
        && Directory.EnumerateFiles(folder, "*.onnx").Any()
        && File.Exists(Path.Combine(folder, "voices.bin"))
        && File.Exists(Path.Combine(folder, "tokens.txt"))
        && Directory.Exists(Path.Combine(folder, "espeak-ng-data"));

    /// <summary>
    /// Downloads the archive, checks its SHA-256 and unpacks it to <paramref name="folder"/> (default <see cref="ModelFolder"/>);
    /// reports progress 0 to 1. Returns null when done, else what went wrong (nothing is left half-written).
    /// </summary>
    public static async Task<string?> DownloadAsync(IProgress<double>? progress, CancellationToken ct, HttpMessageHandler? handler = null,
        Uri? url = null, string? expectedSha256 = null, string? folder = null)
    {
        folder ??= ModelFolder;
        var parent = Path.GetDirectoryName(folder)!;
        var part = folder + ".tar.bz2.part";
        var unpacking = folder + ".unpacking";
        try
        {
            Directory.CreateDirectory(parent);
            using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            http.Timeout = TimeSpan.FromMinutes(30);
            using var response = await http.GetAsync(url ?? ArchiveUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? ArchiveBytes;
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var file = File.Create(part))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    sha.AppendData(buffer, 0, read);
                    done += read;
                    progress?.Report(Math.Min(0.95, 0.95 * done / total));
                }
            }
            if (!Convert.ToHexString(sha.GetHashAndReset()).Equals(expectedSha256 ?? ArchiveSha256, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(part);
                return "The download didn't match the expected voice model, so it wasn't kept. Try again.";
            }
            TryDeleteFolder(unpacking);
            await Task.Run(() => Unpack(part, unpacking, ct), ct).ConfigureAwait(false);
            // The archive holds one top folder (the model's name); keep what is inside it.
            var inner = Directory.GetDirectories(unpacking) is [var only] && Directory.GetFiles(unpacking).Length == 0 ? only : unpacking;
            if (!IsComplete(inner))
            {
                TryDeleteFolder(unpacking);
                TryDelete(part);
                return "The voice model archive was not complete, so it wasn't kept. Try again.";
            }
            TryDeleteFolder(folder);
            Directory.Move(inner, folder);
            TryDeleteFolder(unpacking);
            TryDelete(part);
            progress?.Report(1);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryDelete(part);
            TryDeleteFolder(unpacking);
            return "Download stopped.";
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException
                                       or InvalidDataException or ICSharpCode.SharpZipLib.SharpZipBaseException)
        {
            LogService.Warn("Scanner voice model download failed", e);
            TryDelete(part);
            TryDeleteFolder(unpacking);
            return "Couldn't get the voice model: " + e.Message;
        }
    }

    /// <summary>Unpacks a .tar.bz2 into <paramref name="target"/>; refuses an entry that would land outside it.</summary>
    public static void Unpack(string archive, string target, CancellationToken ct)
    {
        var root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);
        using var file = File.OpenRead(archive);
        using var bz = new BZip2InputStream(file);
        using var tar = new TarReader(bz);
        while (tar.GetNextEntry() is { } entry)
        {
            ct.ThrowIfCancellationRequested();
            var path = Path.GetFullPath(Path.Combine(root, entry.Name));
            if (!path.StartsWith(root, StringComparison.Ordinal))
                throw new InvalidDataException("The archive has an entry outside its folder: " + entry.Name);
            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    Directory.CreateDirectory(path);
                    break;
                case TarEntryType.RegularFile or TarEntryType.V7RegularFile:
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    entry.ExtractToFile(path, overwrite: true);
                    break;
            }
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

    private static void TryDeleteFolder(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>
/// Speaks scanner-room lines with the downloaded Kokoro model (D280). The model loads once, on the first line; lines are made one at a
/// time and played on the default sound output (NAudio on Windows, afplay on macOS, aplay on Linux). Failures are logged and the
/// line stays a caption.
/// </summary>
public sealed class KokoroScannerVoice(string modelFolder) : IScannerVoice, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private OfflineTts? _tts;
    private bool _failed;

    public async Task SpeakAsync(string text, ScannerSpeaker speaker, bool female, CancellationToken cancellationToken)
    {
        if (_failed || string.IsNullOrWhiteSpace(text)) return;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var (samples, rate) = await Task.Run(() => Synthesize(text, speaker, female), cancellationToken).ConfigureAwait(false);
            if (samples.Length == 0) return;
            await PlayAsync(samples, rate, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException
                                       or BadImageFormatException or System.ComponentModel.Win32Exception or NAudio.MmException)
        {
            _failed = true;
            LogService.Warn("Scanner voice failed; the room shows captions only", e);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Makes one line's audio (mono samples in −1…1 and their rate), loading the model on the first line.</summary>
    public (float[] Samples, int Rate) Synthesize(string text, ScannerSpeaker speaker, bool female)
    {
        var speakerId = speaker == ScannerSpeaker.Scanner ? ScannerVoiceModel.ScannerSpeakerId
            : female ? ScannerVoiceModel.FemalePatientSpeakerId : ScannerVoiceModel.MalePatientSpeakerId;
        _tts ??= Load(modelFolder);
        var audio = _tts.Generate(text, 1.0f, speakerId);
        return (audio.Samples, audio.SampleRate);
    }

    private static OfflineTts Load(string folder)
    {
        var config = new OfflineTtsConfig();
        config.Model.Kokoro.Model = Directory.EnumerateFiles(folder, "*.onnx").First();
        config.Model.Kokoro.Voices = Path.Combine(folder, "voices.bin");
        config.Model.Kokoro.Tokens = Path.Combine(folder, "tokens.txt");
        config.Model.Kokoro.DataDir = Path.Combine(folder, "espeak-ng-data");
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        config.Model.Provider = "cpu";
        config.Model.Debug = 0;
        config.MaxNumSentences = 1;
        return new OfflineTts(config);
    }

    private static async Task PlayAsync(float[] samples, int rate, CancellationToken ct)
    {
        var wav = ToWav(samples, rate);
        if (OperatingSystem.IsWindows())
        {
            using var stream = new WaveFileReader(new MemoryStream(wav));
            using var output = new WaveOut();
            var done = new TaskCompletionSource();
            output.PlaybackStopped += (_, _) => done.TrySetResult();
            output.Init(stream);
            output.Play();
            using (ct.Register(output.Stop))
                await done.Task.ConfigureAwait(false);
            return;
        }
        var player = OperatingSystem.IsMacOS() ? "afplay" : "aplay";
        var temp = Path.Combine(Path.GetTempPath(), $"olympus-voice-{Guid.NewGuid():N}.wav");
        try
        {
            await File.WriteAllBytesAsync(temp, wav, ct).ConfigureAwait(false);
            using var process = Process.Start(new ProcessStartInfo(player, $"\"{temp}\"") { UseShellExecute = false, CreateNoWindow = true })
                                ?? throw new InvalidOperationException(player + " did not start.");
            try
            {
                await process.WaitForExitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                throw;
            }
        }
        finally
        {
            File.Delete(temp);
        }
    }

    /// <summary>16-bit mono PCM WAV bytes from samples in −1…1.</summary>
    public static byte[] ToWav(float[] samples, int rate)
    {
        ArgumentNullException.ThrowIfNull(samples);
        using var ms = new MemoryStream(44 + samples.Length * 2);
        using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            w.Write("RIFF"u8);
            w.Write(36 + samples.Length * 2);
            w.Write("WAVEfmt "u8);
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write("data"u8);
            w.Write(samples.Length * 2);
            foreach (var s in samples) w.Write((short)Math.Round(Math.Clamp(s, -1f, 1f) * short.MaxValue));
        }
        return ms.ToArray();
    }

    public void Dispose()
    {
        _tts?.Dispose();
        _gate.Dispose();
    }
}
