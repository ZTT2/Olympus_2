using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Training;

/// <summary>One test of the QC bench: its name, limit, the known truth, the trainee's reading and verdict, and how both were judged.</summary>
public sealed record BenchItem(string Test, string Unit, string LimitText, double Truth, bool TruthPasses, double Tolerance);

/// <summary>How one bench reading was scored.</summary>
public sealed record BenchScore(BenchItem Item, double? Reading, bool ReadingRight, bool? SaidPass, bool VerdictRight)
{
    public string Text => string.Create(CultureInfo.CurrentCulture,
        $"{Item.Test}: truth {Item.Truth:0.0} {Item.Unit} ({(Item.TruthPasses ? "pass" : "fail")}); " +
        $"you read {(Reading is { } r ? r.ToString("0.0", CultureInfo.CurrentCulture) + " " + Item.Unit : "nothing")}" +
        $"{(ReadingRight ? " ✓" : " ✗")}, verdict {(SaidPass is null ? "none" : SaidPass.Value ? "pass" : "fail")}{(VerdictRight ? " ✓" : " ✗")}.");
}

/// <summary>
/// The virtual QC bench (SPH.02): a daily CT test (water CT number, noise and uniformity) on a simulated CT whose fault and its size the
/// trainee does not know. The trainee measures with ROIs on the training image and calls each test pass or fail; the bench scores the
/// readings against the truth (the same ROIs at the ideal places of the procedure, <see cref="RoiDrill"/>) and the verdicts against the
/// limits. Built on its own screen; running the real testing dialog on a simulated unit is a later step.
/// </summary>
public sealed class QcBench
{
    public const double WaterLimit = 5;
    public const double NoiseBaseline = 4.0;
    public const double NoiseLimit = 4.8;
    public const double UniformityLimit = 5;

    public required TrainingImage Image { get; init; }
    public required ArtifactKind Fault { get; init; }
    public required double FaultStrength { get; init; }
    public required IReadOnlyList<BenchItem> Items { get; init; }

    private static readonly (ArtifactKind Kind, double Low, double High)[] Faults =
    [
        (ArtifactKind.None, 0, 0), (ArtifactKind.Offset, 2, 9), (ArtifactKind.Cupping, 2, 10), (ArtifactKind.Noise, 4.3, 6.5)
    ];

    /// <summary>A bench for <paramref name="seed"/>: the fault (or none) and its size picked at random; the same seed gives the same bench.</summary>
    public static QcBench Make(int seed)
    {
        var random = new Random(seed);
        var fault = Faults[random.Next(Faults.Length)];
        var strength = Math.Round(fault.Low + random.NextDouble() * (fault.High - fault.Low), 1);
        var image = TrainingImages.Make(fault.Kind, strength, seed);
        var centre = RoiDrill.Targets(RoiProcedure.Uniformity, image)[0];
        var centreReading = TrainingImages.Measure(image, centre.X, centre.Y, centre.RoiRadius * 2);
        var edges = RoiDrill.Targets(RoiProcedure.Uniformity, image).Skip(1)
            .Select(t => TrainingImages.Measure(image, t.X, t.Y, t.RoiRadius).Mean).ToList();
        var centreMean = TrainingImages.Measure(image, centre.X, centre.Y, centre.RoiRadius).Mean;
        var uniformity = edges.Max(e => Math.Abs(e - centreMean));
        BenchItem[] items =
        [
            new("Water CT number", "HU", "within ±5 HU", centreReading.Mean, Math.Abs(centreReading.Mean) <= WaterLimit, 1.5),
            new("Noise (SD, centre)", "HU", "≤ 4.8 HU (baseline 4.0 + 20 %)", centreReading.Sd, centreReading.Sd <= NoiseLimit, 0.6),
            new("Uniformity (largest edge − centre)", "HU", "≤ 5 HU", uniformity, uniformity <= UniformityLimit, 1.5)
        ];
        return new QcBench { Image = image, Fault = fault.Kind, FaultStrength = strength, Items = items };
    }

    /// <summary>Scores the trainee's readings and verdicts, one per item in order (null: not given).</summary>
    public IReadOnlyList<BenchScore> Score(IReadOnlyList<double?> readings, IReadOnlyList<bool?> saidPass)
    {
        ArgumentNullException.ThrowIfNull(readings);
        ArgumentNullException.ThrowIfNull(saidPass);
        return Items.Select((item, i) =>
        {
            var reading = i < readings.Count ? readings[i] : null;
            var verdict = i < saidPass.Count ? saidPass[i] : null;
            var right = reading is { } r && Math.Abs(r - item.Truth) <= item.Tolerance;
            return new BenchScore(item, reading, right, verdict, verdict == item.TruthPasses);
        }).ToList();
    }

    /// <summary>The share of readings and verdicts that were right, 0–100.</summary>
    public static double Total(IReadOnlyList<BenchScore> scores) =>
        scores.Count == 0 ? 0 : 100.0 * (scores.Count(s => s.ReadingRight) + scores.Count(s => s.VerdictRight)) / (2.0 * scores.Count);

    /// <summary>What the simulated unit really had: "Cupping (non-uniformity), 6.2 HU" or "No fault".</summary>
    public string FaultText => Fault == ArtifactKind.None ? "No fault: the unit was in good order."
        : string.Create(CultureInfo.CurrentCulture, $"{Flashcards.NameOf(Fault)}, set to {FaultStrength:0.0} HU.");
}
