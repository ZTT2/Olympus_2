using System;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services;

/// <summary>
/// The Sim Med monitor's alarm tones (SMD.01), after the IEC 60601-1-8 pattern: a crisis is two bursts of five fast, high pulses;
/// a warning is three slower, lower pulses. Made on this computer and played through <see cref="WavPlayer"/>; a failure is logged
/// once and the alarm stays on screen only.
/// </summary>
public static class SimMedAlarmSound
{
    public const int SampleRate = 22050;

    private static int _playing;
    private static bool _failed;

    /// <summary>The tone of a tier as mono samples in −1…1 (empty for none).</summary>
    public static float[] Samples(AlarmTier tier)
    {
        if (tier == AlarmTier.None) return [];
        var crisis = tier == AlarmTier.Crisis;
        double frequency = crisis ? 960 : 660, pulse = crisis ? 0.12 : 0.2, gap = crisis ? 0.08 : 0.15;
        int[] bursts = crisis ? [5, 5] : [3];
        const double BurstGap = 0.35;
        var total = 0.0;
        foreach (var n in bursts) total += n * (pulse + gap) + BurstGap;
        var samples = new float[(int)(total * SampleRate)];
        var t = 0.0;
        foreach (var n in bursts)
        {
            for (var i = 0; i < n; i++)
            {
                var start = (int)(t * SampleRate);
                var length = (int)(pulse * SampleRate);
                for (var s = 0; s < length && start + s < samples.Length; s++)
                {
                    // A short fade in and out stops the pulses clicking.
                    var edge = Math.Min(1, Math.Min(s, length - s) / (0.01 * SampleRate));
                    samples[start + s] = (float)(0.35 * edge * Math.Sin(2 * Math.PI * frequency * s / SampleRate));
                }
                t += pulse + gap;
            }
            t += BurstGap;
        }
        return samples;
    }

    /// <summary>Plays a tier's tone in the background unless one is still playing; never throws.</summary>
    public static void Play(AlarmTier tier)
    {
        if (_failed || tier == AlarmTier.None || Interlocked.Exchange(ref _playing, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await WavPlayer.PlayAsync(Samples(tier), SampleRate, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _failed = true;
                LogService.Warn("Sim Med alarm tone failed; alarms show on screen only", e);
            }
            finally
            {
                Interlocked.Exchange(ref _playing, 0);
            }
        });
    }
}
