using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace Olympus_2.Services;

/// <summary>
/// Plays short sounds on the default output: NAudio on Windows, <c>afplay</c> on macOS, <c>aplay</c> on Linux (D280). Used by the
/// scanner room's voice (Sim Rad) and the Sim Med monitor's alarm tones (SMD.01). Callers catch and log what fails.
/// </summary>
public static class WavPlayer
{
    /// <summary>Plays mono samples in −1…1 at <paramref name="rate"/> and returns when they have played (or on cancel).</summary>
    public static Task PlayAsync(float[] samples, int rate, CancellationToken ct) => PlayAsync(ToWav(samples, rate), ct);

    /// <summary>Plays WAV bytes and returns when they have played (or on cancel).</summary>
    public static async Task PlayAsync(byte[] wav, CancellationToken ct)
    {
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
        var temp = Path.Combine(Path.GetTempPath(), $"olympus-sound-{Guid.NewGuid():N}.wav");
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
}
