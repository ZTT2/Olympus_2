using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The calculators of the drawer (Q12), built from <see cref="PhysicsCalculator"/>.</summary>
public static class PhysicsCalculators
{
    public static IReadOnlyList<CalculatorViewModel> Create() =>
        [InverseSquare(), Decay(), DoseCalibratorLinearityByDecay(), HalfValueLayer(), Exposure(), CtdiAndDlp(), OrganDose(), Magnification(), SignalToNoise()];

    private static CalculatorAnswer Need(string what) => CalculatorAnswer.Waiting(what);

    private static CalculatorAnswer Answer(params CalculatorResult?[] results) => new(results.OfType<CalculatorResult>().ToList());

    private static CalculatorResult? Result(string label, double? value, string? unit = null) =>
        value is { } v ? CalculatorResult.Of(label, v, unit) : null;

    private static CalculatorViewModel InverseSquare() => new("Inverse square", "Reading × (distance ÷ new distance)²",
    [
        new CalculatorField("Reading"), new CalculatorField("Measured at", "cm"), new CalculatorField("Wanted at", "cm", "100")
    ], f => f[0].Number is { } reading && f[1].Number is { } from && f[2].Number is { } to
        ? PhysicsCalculator.InverseSquare(reading, from, to) is { } v ? Answer(Result("At the wanted distance", v)) : Need("Both distances must be greater than zero.")
        : Need("Enter the reading and both distances."));

    private static CalculatorViewModel Decay()
    {
        var now = DateTime.Now;
        return new CalculatorViewModel("Decay", "Activity × ½^(time ÷ half-life)",
        [
            new CalculatorField("Radionuclide") { Options = RadionuclideDataService.Names, Text = RadionuclideDataService.Names.FirstOrDefault(n => n == "Tc-99m") ?? RadionuclideDataService.Names.FirstOrDefault() },
            new CalculatorField("Activity"), new CalculatorField("Activity unit") { Options = ActivityUnits.All, Text = ActivityUnits.All[0] },
            new CalculatorField("Calibrated on") { IsDate = true, Date = now.Date },
            new CalculatorField("Calibrated at") { AllowsText = true, Hint = "e.g. 07:30" },
            new CalculatorField("Wanted on") { IsDate = true, Date = now.Date },
            new CalculatorField("Wanted at", text: now.ToString("HH:mm", CultureInfo.InvariantCulture)) { AllowsText = true, Hint = "e.g. 13:00" }
        ], f =>
        {
            if (RadionuclideDataService.Get(f[0].Text) is not { } nuclide) return Need("Choose the radionuclide.");
            if (f[1].Number is not { } activity) return Need("Enter the activity.");
            if (f[3].Date is not { } fromDay || f[5].Date is not { } toDay) return Need("Enter both days.");
            if (Time(f[4].Text) is not { } from || Time(f[6].Text) is not { } to) return Need("Enter both times as hours and minutes, e.g. 07:30.");
            var decayed = nuclide.ActivityAt(activity, fromDay.Date + from, toDay.Date + to);
            return Answer(Result("Activity then", decayed, f[2].Text), Result("Share left", activity == 0 ? null : decayed / activity * 100, "%"));
        });
    }

    /// <summary>
    /// B5.13: readings of a decaying source over time against the decay law from a mid-range reference reading (<see cref="DoseCalibratorLinearity"/>).
    /// The background is one value for all readings; enter net readings when it varied.
    /// </summary>
    private static CalculatorViewModel DoseCalibratorLinearityByDecay()
    {
        const int Fixed = 5;
        static CalculatorField Row() => new("Elapsed", "h") { SecondCaption = "Reading" };
        return new CalculatorViewModel("Dose calibrator linearity",
            "Expected = reference × ½^((t − t ref) ÷ T½); deviation against the limit. Tc-99m from a generator: check the Mo-99 breakthrough separately.",
            [
                new CalculatorField("Radionuclide") { Options = RadionuclideDataService.Names, Text = RadionuclideDataService.Names.FirstOrDefault(n => n == "Tc-99m") ?? RadionuclideDataService.Names.FirstOrDefault() },
                new CalculatorField("Half-life", "h") { Hint = "Blank: Tc-99m 6.0067 h, else the nuclide's" },
                new CalculatorField("Limit", "%", DoseCalibratorLinearity.DefaultTolerancePercent.ToString(CultureInfo.InvariantCulture)),
                new CalculatorField("Background", null, "0") { Hint = "Taken off every reading" },
                new CalculatorField("Reference reading") { Hint = "Row number; blank: the mid-range reading" },
                Row(), Row(), Row()
            ], f =>
            {
                double? half = f[1].Number ?? DoseCalibratorLinearity.DefaultHalfLifeHours(f[0].Text);
                if (half is not > 0) return Need("Enter the half-life.");
                var rows = f.Skip(Fixed).Where(r => r.Number is not null && r.SecondNumber is not null).ToList();
                var readings = rows.Select(r => new LinearityReading(r.Number!.Value, r.SecondNumber!.Value, f[3].Number ?? 0)).ToList();
                if (readings.Count < 3) return Need("Enter at least three readings, each with the hours since the first and the reading.");
                int? reference = f[4].Number is { } n and >= 1 ? (int)n : null;
                var result = DoseCalibratorLinearity.Evaluate(readings, half.Value, f[2].Number ?? DoseCalibratorLinearity.DefaultTolerancePercent, reference,
                    string.Equals(f[0].Text, "Tc-99m", StringComparison.OrdinalIgnoreCase));
                if (result.Points.Count == 0) return Need(string.Join(" ", result.Notes));
                var answers = result.Points.Select(p => Result($"Reading {p.Number} deviation{(p.Number == result.ReferenceNumber ? " (reference)" : string.Empty)}", p.DeviationPercent, "%")).ToList();
                answers.Add(Result("Largest deviation", result.MaxDeviationPercent, "%"));
                answers.Add(Result("Readings outside the limit", result.Points.Count(p => !p.Within)));
                return Answer(answers.ToArray());
            }, Row, maxFields: 40);
    }

    private static TimeSpan? Time(string? text) =>
        TimeSpan.TryParseExact(text?.Trim(), [@"h\:mm", @"hh\:mm", @"hmm", @"hhmm"], CultureInfo.InvariantCulture, out var time) && time < TimeSpan.FromDays(1) ? time : null;

    private static CalculatorViewModel HalfValueLayer()
    {
        static CalculatorField Row(string? thickness = null) => new("Filter", "mm Al", thickness) { SecondCaption = "Reading" };
        return new CalculatorViewModel("HVL from attenuation readings", "Where the reading falls to half, between the two nearest filters (log scale)",
            [Row("0"), Row(), Row()], f =>
            {
                var rows = f.Where(r => r.Number is not null && r.SecondNumber is not null).Select(r => new AttenuationReading(r.Number!.Value, r.SecondNumber!.Value)).ToList();
                var (layers, problem) = PhysicsCalculator.HalfValueLayer(rows);
                return layers is null
                    ? Need(problem!)
                    : Answer(Result("HVL", layers.First, "mm Al"), Result("Second HVL", layers.Second, "mm Al"), Result("Homogeneity", layers.Homogeneity));
            }, () => Row());
    }

    private static readonly IReadOnlyList<string> ExposureUnits = ["R", "mR", "µR"];

    private static CalculatorViewModel Exposure() => new("R to mGy", "1 R = 8.76 mGy air kerma",
    [
        new CalculatorField("Exposure"), new CalculatorField("Exposure unit") { Options = ExposureUnits, Text = "mR" },
        new CalculatorField("Air kerma", "mGy") { Hint = "Or type mGy to get R" }
    ], f =>
    {
        var scale = f[1].Text switch { "R" => 1d, "µR" => 1e-6, _ => 1e-3 };
        if (f[0].Number is { } exposure)
        {
            var kerma = exposure * scale * Radionuclide.RoentgenToMilligray;
            return Answer(Result("Air kerma", kerma, "mGy"), Result("Air kerma in µGy", kerma * 1000, "µGy"));
        }

        return f[2].Number is { } mGy ? Answer(Result("Exposure", mGy / Radionuclide.RoentgenToMilligray / scale, f[1].Text)) : Need("Enter the exposure, or the air kerma.");
    });

    private static CalculatorViewModel CtdiAndDlp() => new("CTDIw and DLP", "CTDIw = ⅓ centre + ⅔ mean edge · CTDIvol = CTDIw ÷ pitch · DLP = CTDIvol × length",
    [
        new CalculatorField("Centre", "mGy"), new CalculatorField("Edge 12 o'clock", "mGy"), new CalculatorField("Edge 3 o'clock", "mGy"),
        new CalculatorField("Edge 6 o'clock", "mGy"), new CalculatorField("Edge 9 o'clock", "mGy"), new CalculatorField("Pitch", text: "1"),
        new CalculatorField("Scan length", "cm")
    ], f =>
    {
        var edges = f.Skip(1).Take(4).Select(e => e.Number).OfType<double>().ToList();
        if (f[0].Number is not { } center || PhysicsCalculator.CtdiW(center, edges) is not { } ctdiW) return Need("Enter the centre and at least one edge reading.");
        double? vol = f[5].Number is { } pitch ? PhysicsCalculator.CtdiVol(ctdiW, pitch) : null;
        return Answer(Result("CTDIw", ctdiW, "mGy"), Result("CTDIvol", vol, "mGy"), Result("DLP", f[6].Number is { } length and > 0 ? vol * length : null, "mGy·cm"));
    });

    /// <summary>
    /// B5.18: organ doses from CTDIvol, the scanned range (between two body landmarks), tube voltage and patient size, from the practice's organ dose
    /// coefficient table (<see cref="OrganDoseTable"/>; the built-in one is a placeholder and says so in the answer).
    /// </summary>
    private static CalculatorViewModel OrganDose()
    {
        var table = OrganDoseTable.Read();
        var names = table.Landmarks.Select(l => l.Name).ToList();
        return new CalculatorViewModel("Organ dose (CT)",
            "Organ dose = CTDIvol × coefficient × share of the organ inside the scan × tube voltage factor × size factor (AAPM 204)",
            [
                new CalculatorField("CTDIvol", "mGy"), new CalculatorField("Tube voltage", "kV", "120"),
                new CalculatorField("Scan start") { Options = names, Text = names.FirstOrDefault(n => n.Contains("Lung", StringComparison.OrdinalIgnoreCase)) ?? names.First() },
                new CalculatorField("Scan end") { Options = names, Text = names.FirstOrDefault(n => n.Contains("Iliac", StringComparison.OrdinalIgnoreCase)) ?? names.Last() },
                new CalculatorField("Patient") { Options = ["Female", "Male"], Text = "Female" },
                new CalculatorField("Effective diameter", "cm") { Hint = "Optional: scales to the patient's size" },
                new CalculatorField("Height", "cm") { Hint = "Optional: the table's reference adult is " + table.ReferenceHeightCm.ToString("0", CultureInfo.InvariantCulture) + " cm" }
            ], f =>
            {
                if (f[0].Number is not { } ctdi || ctdi <= 0) return Need("Enter the CTDIvol of the scan.");
                if (table.Landmark(f[2].Text) is not { } start || table.Landmark(f[3].Text) is not { } end) return Need("Choose where the scan starts and ends.");
                var (from, to) = start.CmFromVertex <= end.CmFromVertex ? (start.CmFromVertex, end.CmFromVertex) : (end.CmFromVertex, start.CmFromVertex);
                var doses = CtOrganDose.Compute(table, ctdi, f[1].Number ?? 0, from, to, f[5].Number, f[6].Number, f[4].Text == "Male" ? "M" : "F").Where(r => r.DoseMgy >= 0.005).ToList();
                if (doses.Count == 0) return Need("No organ of the table is reached by this scan.");
                var note = (table.IsPlaceholder ? CtOrganDose.PlaceholderNote + " " : string.Empty) + CtOrganDose.UncertaintyNote + " Source: " + table.Source;
                return new CalculatorAnswer(doses.Select(d => CalculatorResult.Of(table.IsPlaceholder ? $"{d.Organ} ({CtOrganDose.PlaceholderLabel})" : d.Organ, d.DoseMgy, "mGy")).ToList(), note);
            });
    }

    private static CalculatorViewModel Magnification() => new("Magnification", "Source to image ÷ source to object",
    [
        new CalculatorField("Source to image", "cm"), new CalculatorField("Source to object", "cm"), new CalculatorField("Size on the image", "mm") { Hint = "Optional: gives the true size" }
    ], f =>
    {
        if (f[0].Number is not { } image || f[1].Number is not { } obj) return Need("Enter both distances.");
        return PhysicsCalculator.Magnification(image, obj) is { } m
            ? Answer(Result("Magnification", m), Result("True size", f[2].Number / m, "mm"))
            : Need("The object must be between the source and the image.");
    });

    private static CalculatorViewModel SignalToNoise() => new("SNR", "SNR = mean ÷ SD · CNR = |mean − background| ÷ SD",
    [
        new CalculatorField("Signal mean"), new CalculatorField("Standard deviation"), new CalculatorField("Background mean") { Hint = "Optional: gives the CNR" }
    ], f =>
    {
        if (f[0].Number is not { } mean || f[1].Number is not { } sd) return Need("Enter the mean and the standard deviation.");
        return PhysicsCalculator.SignalToNoise(mean, sd) is { } snr
            ? Answer(Result("SNR", snr), Result("CNR", f[2].Number is { } background ? PhysicsCalculator.ContrastToNoise(mean, background, sd) : null))
            : Need("The standard deviation must be greater than zero.");
    });
}
