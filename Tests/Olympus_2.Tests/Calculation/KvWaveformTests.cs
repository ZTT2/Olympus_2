using System.Globalization;
using System.Text;
using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Calculation;

/// <summary>The kV waveform viewer's reader and measures (B3.26) on synthetic curves whose answers are known by construction.</summary>
public class KvWaveformTests
{
    /// <summary>
    /// 0–150 ms every 0.1 ms: kV rises linearly from 0 to 80 between 20 and 22 ms, holds 80 ± 2 kV (a 300 Hz sine ripple), falls to 0
    /// between 120 and 121 ms; the dose rate follows the kV squared (shape only). Optional spike: +20 kV for one sample at 70 ms.
    /// </summary>
    internal static string Csv(bool doseRate = true, bool spike = false, string timeHeader = "Time (ms)", double timeScale = 1)
    {
        var text = new StringBuilder();
        text.AppendLine("Meter: Simulated");
        text.AppendLine("Mode: Waveform");
        text.AppendLine(doseRate ? $"{timeHeader},kV,Dose rate (uGy/s)" : $"{timeHeader},kV");
        for (var i = 0; i <= 1500; i++)
        {
            var t = i * 0.1;
            double kv = t < 20 ? 0 : t < 22 ? 40 * (t - 20) : t < 120 ? 80 + 2 * Math.Sin(2 * Math.PI * 0.3 * t) : t < 121 ? 80 * (121 - t) : 0;
            if (spike && i == 700) kv += 20;
            var line = (t * timeScale).ToString("0.######", CultureInfo.InvariantCulture) + "," + kv.ToString("0.###", CultureInfo.InvariantCulture);
            if (doseRate) line += "," + (kv * kv / 10).ToString("0.###", CultureInfo.InvariantCulture);
            text.AppendLine(line);
        }
        return text.ToString();
    }

    [Fact]
    public void Reads_the_header_below_the_settings_lines()
    {
        var wave = KvWaveforms.Parse(Csv());

        Assert.Equal(1501, wave.Count);
        Assert.True(wave.HasDoseRate);
        Assert.Equal("ugy/s", wave.DoseRateUnit);
        Assert.Equal(150, wave.TimeMs[^1], precision: 6);
    }

    [Fact]
    public void Time_in_seconds_is_read_as_milliseconds()
    {
        var wave = KvWaveforms.Parse(Csv(timeHeader: "Time (s)", timeScale: 0.001));

        Assert.Equal(150, wave.TimeMs[^1], precision: 3);
    }

    [Fact]
    public void A_file_without_a_kV_column_says_what_it_needs()
    {
        var e = Assert.Throws<FormatException>(() => KvWaveforms.Parse("Time,Dose\n1,2\n2,3"));
        Assert.Contains("kV column", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Measures_the_plateau_ripple_rise_and_exposure()
    {
        var m = KvWaveforms.Measure(KvWaveforms.Parse(Csv()));

        Assert.Equal(80, m.MeanKv!.Value, tolerance: 0.3);
        Assert.Equal(82, m.PeakKv, tolerance: 0.01);
        // (82 − 78) ÷ 82 = 4.88 %
        Assert.Equal(4.88, m.RipplePercent!.Value, tolerance: 0.1);
        // 10 % (8 kV) at 20.2 ms, 90 % (72 kV) at 21.8 ms
        Assert.Equal(1.6, m.RiseTimeMs!.Value, tolerance: 0.1);
        // dose rate ∝ kV²: half the peak rate at kV = 82/√2 = 58.0 → 21.45 ms on the rise, 120.27 ms on the fall
        Assert.Equal(98.8, m.ExposureTimeMs!.Value, tolerance: 0.2);
        Assert.StartsWith("50 % of the peak dose rate", m.ExposureBasis, StringComparison.Ordinal);
        Assert.Empty(m.Events);
    }

    [Fact]
    public void Without_a_dose_rate_the_exposure_is_timed_on_the_kV_and_says_so()
    {
        var m = KvWaveforms.Measure(KvWaveforms.Parse(Csv(doseRate: false)));

        // 75 % of 82 kV = 61.5 kV: 21.54 ms on the rise, 120.23 ms on the fall
        Assert.Equal(98.7, m.ExposureTimeMs!.Value, tolerance: 0.2);
        Assert.Contains("kV", m.ExposureBasis, StringComparison.Ordinal);
    }

    [Fact]
    public void A_spike_is_found_and_left_out_of_the_ripple()
    {
        var m = KvWaveforms.Measure(KvWaveforms.Parse(Csv(spike: true)));

        var spike = Assert.Single(m.Events);
        Assert.True(spike.IsSpike);
        Assert.Equal(70, spike.TimeMs, tolerance: 0.01);
        Assert.Equal(4.88, m.RipplePercent!.Value, tolerance: 0.1);
        Assert.Contains("Spike at 70 ms", KvWaveforms.Summary(m), StringComparison.Ordinal);
    }

    [Fact]
    public void A_dropout_is_found()
    {
        var lines = Csv(doseRate: false).Split('\n').ToList();
        var at = lines.FindIndex(l => l.StartsWith("90,", StringComparison.Ordinal));
        lines[at] = "90,20";
        var m = KvWaveforms.Measure(KvWaveforms.Parse(string.Join('\n', lines)));

        var dropout = Assert.Single(m.Events);
        Assert.False(dropout.IsSpike);
        Assert.Equal(90, dropout.TimeMs, tolerance: 0.01);
    }

    [Fact]
    public void A_plain_dose_column_is_not_a_dose_rate_and_an_unsaid_time_unit_is_assumed()
    {
        var wave = KvWaveforms.Parse(Csv(timeHeader: "Time").Replace("Dose rate (uGy/s)", "Dose (mGy)", StringComparison.Ordinal));

        Assert.False(wave.HasDoseRate);
        Assert.True(wave.TimeUnitAssumed);
        Assert.Equal("ms", wave.TimeUnit);
        var seconds = wave.WithTimeUnit("s");
        Assert.Equal(150_000, seconds.TimeMs[^1], precision: 6);
        Assert.False(seconds.TimeUnitAssumed);
    }

    [Theory]
    [InlineData("Time (seconds)", 0.001)]
    [InlineData("Seconds", 0.001)]
    [InlineData("Time (ms)", 1)]
    public void The_time_unit_in_the_header_is_read(string header, double scale)
    {
        var wave = KvWaveforms.Parse(Csv(timeHeader: header, timeScale: scale));

        Assert.Equal(150, wave.TimeMs[^1], precision: 3);
        Assert.False(wave.TimeUnitAssumed);
    }

    [Fact]
    public void No_rise_time_when_the_record_starts_after_the_rise()
    {
        var lines = Csv().Split('\n').ToList();
        var header = lines.FindIndex(l => l.StartsWith("Time", StringComparison.Ordinal));
        var kept = lines.Take(header + 1).Concat(lines.Skip(header + 1).Where(l => l.Length > 0 && double.Parse(l.Split(',')[0], CultureInfo.InvariantCulture) >= 30));
        var m = KvWaveforms.Measure(KvWaveforms.Parse(string.Join('\n', kept)));

        Assert.Null(m.RiseTimeMs);
        Assert.NotNull(m.MeanKv);
    }

    [Fact]
    public void One_arc_does_not_move_the_levels_the_exposure_is_timed_at()
    {
        var clean = KvWaveforms.Measure(KvWaveforms.Parse(Csv(doseRate: false)));
        var arced = KvWaveforms.Measure(KvWaveforms.Parse(Csv(doseRate: false, spike: true)));

        Assert.Equal(clean.ExposureTimeMs!.Value, arced.ExposureTimeMs!.Value, precision: 6);
        Assert.Equal(82, arced.PeakKv, tolerance: 0.01);   // the spike to 100 kV is not the peak
    }
}
