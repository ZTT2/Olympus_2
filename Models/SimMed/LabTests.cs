using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>A lab or blood gas the team can order (SMD.02): its action key, name and how long the result takes.</summary>
public sealed record LabTest(string Key, string Name, double TurnaroundSeconds);

/// <summary>
/// The labs of the Sim Med console (SMD.02, pure). Results come back after the test's turnaround and follow the patient's state
/// at that moment: shock and blood loss lower the pH and raise the lactate, bleeding and fluids lower the Hb, a coronary
/// complication or ischaemia on the ECG raises the troponin, and hyperkalaemia or an arrest raise the potassium. Teaching
/// values, not clinical data.
/// </summary>
public static class LabTests
{
    public const string Prefix = "lab:";

    public static readonly IReadOnlyList<LabTest> All =
    [
        new(Prefix + "abg", "Arterial blood gas", 120),
        new(Prefix + "lactate", "Lactate", 120),
        new(Prefix + "hb", "Haemoglobin", 300),
        new(Prefix + "troponin", "Troponin", 600),
        new(Prefix + "k", "Potassium", 300),
    ];

    public static LabTest? Find(string key) => All.FirstOrDefault(t => t.Key == key);

    /// <summary>The result line of a test for the patient as they are now ("pH 7.21, pCO2 52 mmHg, …").</summary>
    public static string Result(LabTest test, PatientPhysiology p)
    {
        var v = p.Current;
        var shock = Math.Clamp(p.BloodLossFraction * 2.5, 0, 1)
                    + (v.ArtSystolic < 90 ? (90 - v.ArtSystolic) / 60.0 : 0)
                    + (p.RhythmInfo.HasPulse ? 0 : 1);
        var lactate = Math.Round(Math.Clamp(1.1 + 6 * shock + (p.ComplicationsUnderWay.Any(c => c.IsActive && c.Kind == ComplicationKind.SepticShock) ? 3 : 0), 0.5, 18), 1);
        string N(double x, string format) => x.ToString(format, CultureInfo.InvariantCulture);
        switch (test.Key)
        {
            case Prefix + "abg":
            {
                // CO2 follows the EtCO2 (a few mmHg above it); poor breathing raises it. Metabolic acid follows the lactate.
                var pco2 = Math.Clamp(v.EtCo2 + 5 + (v.RespiratoryRate < 8 ? (8 - v.RespiratoryRate) * 3 : 0), 15, 110);
                var baseExcess = Math.Round(-Math.Max(0, lactate - 2) * 1.6, 0);
                var hco3 = Math.Clamp(24 + baseExcess, 5, 40);
                var ph = Math.Clamp(6.1 + Math.Log10(hco3 / (0.03 * pco2)), 6.7, 7.7);
                var po2 = Po2(v.SpO2);
                return $"pH {N(ph, "0.00")}, pCO2 {N(pco2, "0")} mmHg, pO2 {N(po2, "0")} mmHg, HCO3 {N(hco3, "0")} mmol/L, BE {N(baseExcess, "0")}, " +
                       $"lactate {N(lactate, "0.0")} mmol/L";
            }
            case Prefix + "lactate":
                return $"Lactate {N(lactate, "0.0")} mmol/L" + (lactate >= 4 ? " (high)" : lactate >= 2 ? " (raised)" : "");
            case Prefix + "hb":
            {
                var volume = BloodLoss.BloodVolumeMlPerKg * p.Patient.WeightKg;
                var lost = Math.Clamp(p.BloodLossMl / volume, 0, 0.8);
                // Crystalloid dilutes what is left; blood products carry their own Hb (counted as volume given, so only partly).
                var dilution = Math.Clamp(p.VolumeGivenMl / volume, 0, 0.6);
                var baseline = p.Patient.Sex == PatientSex.Female ? 13.0 : 14.5;
                var hb = Math.Clamp(baseline * (1 - lost * 0.6) * (1 - dilution * 0.3), 3, 20);
                return $"Hb {N(hb, "0.0")} g/dL" + (hb < 7 ? " (transfuse)" : hb < 10 ? " (low)" : "");
            }
            case Prefix + "troponin":
            {
                var coronary = p.ComplicationsUnderWay.Any(c => c.Kind == ComplicationKind.InferiorStemi);
                var ischaemia = Math.Abs(p.Morphology.StShiftMv) >= 0.05 || p.Morphology.TWaveInversion > 0.2;
                var ng = coronary ? 850 : ischaemia ? 95 : 8;
                return $"High-sensitivity troponin {ng} ng/L" + (ng > 14 ? " (above the 99th centile)" : "");
            }
            default:
            {
                var high = p.ComplicationsUnderWay.Any(c => c.IsActive && c.Kind == ComplicationKind.Hyperkalaemia);
                var k = high ? 7.2 : !p.RhythmInfo.HasPulse ? 5.8 : 4.2 + Math.Min(1, shock) * 0.6;
                return $"K {N(k, "0.0")} mmol/L" + (k >= 6.5 ? " (critical)" : k > 5.5 ? " (high)" : "");
            }
        }
    }

    /// <summary>pO2 from SpO2 on room air, by the dissociation curve (rounded).</summary>
    public static double Po2(int spo2) => spo2 switch
    {
        >= 99 => 110,
        >= 97 => 95,
        >= 95 => 80,
        >= 92 => 65,
        >= 90 => 60,
        >= 85 => 50,
        >= 75 => 40,
        _ => 30,
    };
}
