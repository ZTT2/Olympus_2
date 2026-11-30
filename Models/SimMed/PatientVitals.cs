using System;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// One set of a simulated patient's vitals on the Sim Med patient monitor: heart rate, respiratory rate, SpO2, end-tidal
/// CO2, temperature, invasive arterial pressure, central venous pressure and the last non-invasive (cuff) pressure.
/// Pressures in mmHg, temperature in °C. Immutable; <see cref="Clamped"/> keeps every value in its range.
/// </summary>
public sealed record PatientVitals(
    int HeartRate,
    int RespiratoryRate,
    int SpO2,
    int EtCo2,
    double Temperature,
    int ArtSystolic,
    int ArtDiastolic,
    int Cvp,
    int NibpSystolic,
    int NibpDiastolic)
{
    public const int MaxHeartRate = 300;
    public const int MaxRespiratoryRate = 60;
    public const int MaxEtCo2 = 100;
    public const double MinTemperature = 25;
    public const double MaxTemperature = 45;
    public const int MaxPressure = 300;
    public const int MaxCvp = 40;

    /// <summary>Mean arterial pressure of the invasive arterial line.</summary>
    public int ArtMean => MeanArterial(ArtSystolic, ArtDiastolic);

    /// <summary>Mean arterial pressure of the last cuff reading.</summary>
    public int NibpMean => MeanArterial(NibpSystolic, NibpDiastolic);

    /// <summary>MAP ≈ diastolic + a third of the pulse pressure, rounded (120/80 → 93).</summary>
    public static int MeanArterial(int systolic, int diastolic) =>
        (int)Math.Round(diastolic + (systolic - diastolic) / 3.0, MidpointRounding.AwayFromZero);

    /// <summary>The same vitals with every value inside its range (temperature to one decimal).</summary>
    public PatientVitals Clamped() => new(
        Math.Clamp(HeartRate, 0, MaxHeartRate),
        Math.Clamp(RespiratoryRate, 0, MaxRespiratoryRate),
        Math.Clamp(SpO2, 0, 100),
        Math.Clamp(EtCo2, 0, MaxEtCo2),
        Math.Round(Math.Clamp(Temperature, MinTemperature, MaxTemperature), 1),
        Math.Clamp(ArtSystolic, 0, MaxPressure),
        Math.Clamp(ArtDiastolic, 0, MaxPressure),
        Math.Clamp(Cvp, 0, MaxCvp),
        Math.Clamp(NibpSystolic, 0, MaxPressure),
        Math.Clamp(NibpDiastolic, 0, MaxPressure));

    /// <summary>
    /// The vitals <paramref name="fraction"/> of the way from <paramref name="from"/> to <paramref name="to"/>
    /// (0 = from, 1 = to; clamped). Whole numbers are rounded, temperature to one decimal.
    /// </summary>
    public static PatientVitals Blend(PatientVitals from, PatientVitals to, double fraction)
    {
        var f = Math.Clamp(double.IsNaN(fraction) ? 1 : fraction, 0, 1);
        int I(int a, int b) => (int)Math.Round(a + (b - a) * f, MidpointRounding.AwayFromZero);
        return new PatientVitals(
            I(from.HeartRate, to.HeartRate),
            I(from.RespiratoryRate, to.RespiratoryRate),
            I(from.SpO2, to.SpO2),
            I(from.EtCo2, to.EtCo2),
            Math.Round(from.Temperature + (to.Temperature - from.Temperature) * f, 1),
            I(from.ArtSystolic, to.ArtSystolic),
            I(from.ArtDiastolic, to.ArtDiastolic),
            I(from.Cvp, to.Cvp),
            I(from.NibpSystolic, to.NibpSystolic),
            I(from.NibpDiastolic, to.NibpDiastolic));
    }
}
