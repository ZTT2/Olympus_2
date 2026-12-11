using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Calculation;

/// <summary>Shared block 21: correction factors applied to a reading and the calibrated range (TEQ.03, TEQ.09).</summary>
public class InstrumentCorrectionsTests
{
    private static readonly InstrumentCorrectionFactors Chamber = new(4.83e7, "Gy/C", 20, 101.325,
        new[] { new QualityFactor(70, 1.010), new QualityFactor(100, 1.000), new QualityFactor(120, 0.994) });

    [Fact]
    public void The_air_density_factor_follows_temperature_and_pressure()
    {
        Assert.Equal(1.0, InstrumentCorrections.TemperaturePressureFactor(20, 101.325, 20, 101.325), 12);
        // Warmer and lower pressure: fewer air molecules, the reading is corrected up.
        var k = InstrumentCorrections.TemperaturePressureFactor(25, 98.0, 20, 101.325);
        Assert.Equal((273.15 + 25) / (273.15 + 20) * (101.325 / 98.0), k, 12);
        Assert.True(k > 1);
    }

    [Fact]
    public void The_beam_quality_factor_is_interpolated_and_held_at_the_ends()
    {
        Assert.Equal(1.005, InstrumentCorrections.QualityFactorAt(Chamber.QualityFactors, 85, out var inside)!.Value, 9);
        Assert.False(inside);
        Assert.Equal(0.994, InstrumentCorrections.QualityFactorAt(Chamber.QualityFactors, 140, out var outside)!.Value, 9);
        Assert.True(outside);
        Assert.Null(InstrumentCorrections.QualityFactorAt(Array.Empty<QualityFactor>(), 80, out _));
    }

    [Fact]
    public void Apply_multiplies_the_factors_and_says_what_it_could_not_apply()
    {
        var full = InstrumentCorrections.Apply(1e-9, Chamber, new ReadingConditions(22, 100, 100));
        var ktp = InstrumentCorrections.TemperaturePressureFactor(22, 100, 20, 101.325);
        Assert.Equal(1e-9 * 4.83e7 * ktp * 1.000, full.Value, 12);
        Assert.Equal(new[] { "Ncal", "kTP", "kQ" }, full.Factors.Select(f => f.Name));
        Assert.Empty(full.Warnings);

        var bare = InstrumentCorrections.Apply(2.0, Chamber);
        Assert.Equal(2.0 * 4.83e7, bare.Value, 3);
        Assert.Equal(2, bare.Warnings.Count);   // no kTP, no kQ

        Assert.Equal(5.0, InstrumentCorrections.Apply(5.0, InstrumentCorrectionFactors.None).Value);
        Assert.Equal("No correction", InstrumentCorrections.Apply(5.0, InstrumentCorrectionFactors.None).FactorsText);
    }

    [Fact]
    public void The_calibrated_range_answers_inside_or_outside()
    {
        var range = new CalibratedRange(70, 120, 0.1, 5, "mGy/s", "RQR 5 to RQR 9");
        Assert.True(range.Covers(100));
        Assert.Equal("140 kVp is above the calibrated 70 to 120 kVp", Assert.Single(range.Check(140)));
        Assert.Contains("below", Assert.Single(range.Check(60)));
        // 600 mGy/min = 10 mGy/s: above 5 mGy/s.
        Assert.Contains("above", Assert.Single(range.Check(null, 600, "mGy/min")));
        Assert.True(range.Covers(null, 3, "mGy/s"));
        Assert.True(range.Covers(null, 3, "furlongs"));   // a unit that does not convert is not checked
        Assert.True(CalibratedRange.None.Covers(300, 1e6, "Gy/min"));
        Assert.Equal(new[] { "RQR 5 to RQR 9", "70 to 120 kVp", "0.1 to 5 mGy/s" }, range.Lines);
    }

    [Fact]
    public void Quality_factors_read_from_the_editor_and_round_trip_as_stored_text()
    {
        var (factors, problem) = InstrumentCorrections.ReadQualityFactorLines("80 kVp 1.005\n70 = 1.012\n120: 0.994");
        Assert.Null(problem);
        Assert.Equal(new[] { 70.0, 80, 120 }, factors.Select(f => f.Kvp));
        var stored = InstrumentCorrections.FormatQualityFactors(factors);
        Assert.Equal("70=1.012;80=1.005;120=0.994", stored);
        Assert.Equal(factors, InstrumentCorrections.ParseQualityFactors(stored));
        Assert.NotNull(InstrumentCorrections.ReadQualityFactorLines("RQR 5").Problem);
        Assert.NotNull(InstrumentCorrections.ReadQualityFactorLines("80 1\n80 1.1").Problem);
    }

    [Fact]
    public void An_instrument_answers_with_its_own_factors_and_range()
    {
        var instrument = new TestInstrument
        {
            Name = "FC65", CalibrationCoefficient = 2, ReferenceTemperature = 20, ReferencePressure = 101.325,
            QualityFactors = "80=1.1", CalibratedKvpMin = 70, CalibratedKvpMax = 120
        };
        Assert.Equal(2 * 1.1 * 3, InstrumentCorrections.Apply(3, instrument, new ReadingConditions(20, 101.325, 80)).Value, 9);
        Assert.Equal("FC65: 140 kVp is above the calibrated 70 to 120 kVp", Assert.Single(InstrumentCorrections.RangeProblems(instrument, 140)));
    }
}
