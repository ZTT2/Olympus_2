using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// One projection X-ray irradiation event of an RDSR (TID 10003) as the skin dose map uses it (DOS.03): the positioner angles
/// (primary: LAO positive, RAO negative; secondary: cranial positive, caudal negative), the reference point air kerma Ka,r of the
/// event, its kerma-area product (for the field size), and the source distances when the report gives them.
/// </summary>
public sealed record SkinDoseEvent(double PrimaryAngleDeg, double SecondaryAngleDeg, double KarMgy, double? KapGyCm2 = null,
    double? SourceToIrpCm = null, double? SourceToIsocentreCm = null);

/// <summary>The assumptions of the skin dose map, printed with it: a patient ellipse, the backscatter and the table and pad transmission.</summary>
public sealed record SkinDoseMapOptions
{
    /// <summary>Half of the patient's width (left to right) in cm.</summary>
    public double HalfWidthCm { get; init; } = 17;

    /// <summary>Half of the patient's depth (front to back) in cm.</summary>
    public double HalfDepthCm { get; init; } = 11;

    public double BackscatterFactor { get; init; } = 1.35;

    /// <summary>Table and pad transmission for a beam that enters from below (posterior half): a fraction 0–1.</summary>
    public double TableTransmission { get; init; } = 0.8;

    /// <summary>The source-to-isocentre distance when the report gives none.</summary>
    public double DefaultSourceToIsocentreCm { get; init; } = 75;

    /// <summary>The interventional reference point lies this far from the isocentre towards the source (IEC 60601-2-43).</summary>
    public const double IrpOffsetCm = 15;

    /// <summary>The field at the reference point when the event has no kerma-area product: 10 × 10 cm.</summary>
    public const double DefaultFieldAreaCm2 = 100;
}

/// <summary>
/// An estimated skin dose map (DOS.03): the patient's skin unrolled around the body (angle: 0 posterior, +90 the patient's right,
/// ±180 anterior) and along it (cm, + towards the head, 0 at the isocentre plane), each cell the summed estimated skin dose in mGy.
/// An estimate from the angles and Ka,r only: the patient is an ellipse centred on the isocentre and the beam's field is a square.
/// </summary>
public sealed record SkinDoseMap(double[,] DoseMgy, double PeakMgy, double PeakAngleDeg, double PeakZCm, int EventCount, int SkippedEvents,
    double TotalKarMgy, SkinDoseMapOptions Options)
{
    public int Columns => DoseMgy.GetLength(0);
    public int Rows => DoseMgy.GetLength(1);

    public bool IsEmpty => EventCount == 0;

    /// <summary>The cell's angle around the body (its centre), degrees from -180 to 180.</summary>
    public static double AngleOf(int column) => -180 + (column + 0.5) * SkinDoseMaps.AngleStepDeg;

    /// <summary>The cell's position along the body (its centre), cm.</summary>
    public static double ZOf(int row) => SkinDoseMaps.ZMinCm + (row + 0.5) * SkinDoseMaps.ZStepCm;

    /// <summary>"Peak skin dose estimate 2.41 Gy, right posterior oblique, 4 cm towards the head".</summary>
    public string PeakText => IsEmpty ? "No irradiation events to map."
        : $"Peak skin dose estimate {DoseWorksheet.F(PeakMgy / 1000)} Gy, {SkinDoseMaps.RegionName(PeakAngleDeg)}" +
          (Math.Abs(PeakZCm) < SkinDoseMaps.ZStepCm ? "" : $", {Math.Abs(PeakZCm).ToString("0", CultureInfo.CurrentCulture)} cm towards the {(PeakZCm > 0 ? "head" : "feet")}");

    /// <summary>What the estimate assumes (printed under the map).</summary>
    public string AssumptionsText =>
        $"Estimate from {EventCount.Plural("irradiation event")} (total Ka,r {DoseWorksheet.F(TotalKarMgy / 1000)} Gy): the patient as an ellipse " +
        $"{(2 * Options.HalfWidthCm).ToString("0", CultureInfo.CurrentCulture)} × {(2 * Options.HalfDepthCm).ToString("0", CultureInfo.CurrentCulture)} cm " +
        $"centred on the isocentre, backscatter {Options.BackscatterFactor.ToString("0.##", CultureInfo.CurrentCulture)}, table and pad " +
        $"{Options.TableTransmission.ToString("0.##", CultureInfo.CurrentCulture)} for beams from below, square fields from KAP ÷ Ka,r. " +
        "Not a measured skin dose." + (SkippedEvents > 0 ? $" {SkippedEvents.Plural("event")} without Ka,r left out." : "");
}

/// <summary>Builds the skin dose map of a fluoroscopy procedure from its irradiation events, and stores the events with a dose report.</summary>
public static class SkinDoseMaps
{
    /// <summary>The worksheet input key the events are kept under in a dose report (not a worksheet field: never shown as a value).</summary>
    public const string InputKey = "skinDoseEvents";

    public const double AngleStepDeg = 5, ZMinCm = -30, ZMaxCm = 30, ZStepCm = 2;

    /// <summary>Builds the map (pure).</summary>
    public static SkinDoseMap Build(IReadOnlyList<SkinDoseEvent> events, SkinDoseMapOptions? options = null)
    {
        var o = options ?? new SkinDoseMapOptions();
        var columns = (int)Math.Round(360 / AngleStepDeg);
        var rows = (int)Math.Round((ZMaxCm - ZMinCm) / ZStepCm);
        var dose = new double[columns, rows];
        int used = 0, skipped = 0;
        double total = 0;
        foreach (var e in events)
        {
            if (!double.IsFinite(e.KarMgy) || e.KarMgy <= 0 || !double.IsFinite(e.PrimaryAngleDeg) || !double.IsFinite(e.SecondaryAngleDeg))
            {
                skipped++;
                continue;
            }

            used++;
            total += e.KarMgy;
            var beta = Wrap(e.PrimaryAngleDeg);
            var radians = beta * Math.PI / 180;
            var (ux, uy) = (Math.Sin(radians), -Math.Cos(radians));
            var depth = 1 / Math.Sqrt(Math.Pow(ux / o.HalfWidthCm, 2) + Math.Pow(uy / o.HalfDepthCm, 2));   // centre to skin along the beam
            var iso = e.SourceToIsocentreCm ?? (e.SourceToIrpCm is { } irpGiven ? irpGiven + SkinDoseMapOptions.IrpOffsetCm : o.DefaultSourceToIsocentreCm);
            var irp = e.SourceToIrpCm ?? iso - SkinDoseMapOptions.IrpOffsetCm;
            var ssd = Math.Max(10, iso - depth);
            var fromBelow = Math.Abs(beta) < 90;
            var skin = e.KarMgy * Math.Pow(irp / ssd, 2) * o.BackscatterFactor * (fromBelow ? o.TableTransmission : 1);

            var area = e.KapGyCm2 is { } kap && kap > 0 ? kap / (e.KarMgy / 1000) : SkinDoseMapOptions.DefaultFieldAreaCm2;
            var side = Math.Clamp(Math.Sqrt(area), 2, 40) * ssd / irp;
            var z0 = -depth * Math.Tan(Math.Clamp(e.SecondaryAngleDeg, -60, 60) * Math.PI / 180);
            var halfArcDeg = side / 2 / depth * 180 / Math.PI;

            var hit = false;
            for (var c = 0; c < columns; c++)
            {
                if (Math.Abs(Wrap(SkinDoseMap.AngleOf(c) - beta)) > halfArcDeg) continue;
                for (var r = 0; r < rows; r++)
                {
                    if (Math.Abs(SkinDoseMap.ZOf(r) - z0) > side / 2) continue;
                    dose[c, r] += skin;
                    hit = true;
                }
            }

            if (!hit)   // a field smaller than a cell still counts, on the cell of its centre
            {
                var c = Math.Clamp((int)Math.Floor((beta + 180) / AngleStepDeg), 0, columns - 1);
                var r = Math.Clamp((int)Math.Floor((z0 - ZMinCm) / ZStepCm), 0, rows - 1);
                dose[c, r] += skin;
            }
        }

        double peak = 0, peakAngle = 0, peakZ = 0;
        for (var c = 0; c < columns; c++)
        for (var r = 0; r < rows; r++)
            if (dose[c, r] > peak)
                (peak, peakAngle, peakZ) = (dose[c, r], SkinDoseMap.AngleOf(c), SkinDoseMap.ZOf(r));
        return new SkinDoseMap(dose, peak, peakAngle, peakZ, used, skipped, total, o);
    }

    /// <summary>An angle in degrees brought into -180..180.</summary>
    public static double Wrap(double degrees)
    {
        var a = (degrees + 180) % 360;
        if (a < 0) a += 360;
        return a - 180;
    }

    /// <summary>The part of the body an angle faces: "posterior", "right posterior oblique", "left lateral", "anterior"…</summary>
    public static string RegionName(double angleDeg)
    {
        var a = Wrap(angleDeg);
        var side = a > 0 ? "right" : "left";
        return Math.Abs(a) switch
        {
            <= 22.5 => "posterior",
            <= 67.5 => $"{side} posterior oblique",
            <= 112.5 => $"{side} lateral",
            <= 157.5 => $"{side} anterior oblique",
            _ => "anterior"
        };
    }

    /// <summary>The events as stored with a report: "primary,secondary,Ka,r,KAP,source-IRP,source-isocentre" per event, ";" between, invariant.</summary>
    public static string Format(IEnumerable<SkinDoseEvent> events)
    {
        static string N(double? v) => v?.ToString("0.####", CultureInfo.InvariantCulture) ?? string.Empty;
        return string.Join(";", events.Select(e => string.Join(",", N(e.PrimaryAngleDeg), N(e.SecondaryAngleDeg), N(e.KarMgy), N(e.KapGyCm2),
            N(e.SourceToIrpCm), N(e.SourceToIsocentreCm))));
    }

    /// <summary>The events stored with a report (<see cref="Format"/>); events that can't be read are left out.</summary>
    public static IReadOnlyList<SkinDoseEvent> Parse(string? text)
    {
        var list = new List<SkinDoseEvent>();
        foreach (var part in (text ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var v = part.Split(',').Select(s => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : (double?)null).ToArray();
            if (v.Length < 3 || v[0] is not { } p || v[1] is not { } s2 || v[2] is not { } kar) continue;
            list.Add(new SkinDoseEvent(p, s2, kar, v.ElementAtOrDefault(3), v.ElementAtOrDefault(4), v.ElementAtOrDefault(5)));
        }
        return list;
    }

    /// <summary>The events stored with a report, or none.</summary>
    public static IReadOnlyList<SkinDoseEvent> Of(DoseReport report) =>
        report.Inputs.TryGetValue(InputKey, out var text) ? Parse(text) : Array.Empty<SkinDoseEvent>();
}
