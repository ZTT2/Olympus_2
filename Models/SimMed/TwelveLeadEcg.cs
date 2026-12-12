using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>One lead of a 12-lead ECG: its name and its samples (mV) at <see cref="TwelveLeadEcg.SampleRate"/>.</summary>
public sealed record EcgLeadTrace(string Name, IReadOnlyList<double> Samples);

/// <summary>
/// A 12-lead ECG of the sim patient as it is now (SMD.03, pure): the rhythm and rate, and the ST and T changes the engine has
/// (an inferior STEMI in II, III and aVF with reciprocal change in I and aVL; demand ischaemia as diffuse depression; a Brugada
/// pattern in V1 and V2). Each limb and chest lead is made from the generator's lead II and V1: the normal complex scaled for the
/// lead, plus the lead's share of the ST and T change. A teaching picture, not a vector model.
/// </summary>
public sealed record TwelveLeadEcg(IReadOnlyList<EcgLeadTrace> Leads, string Interpretation)
{
    public const int SampleRate = 250;
    public const double Seconds = 2.5;

    public static readonly IReadOnlyList<string> LeadNames = ["I", "II", "III", "aVR", "aVL", "aVF", "V1", "V2", "V3", "V4", "V5", "V6"];

    /// <summary>Records 2.5 s of every lead for the rhythm, rate and morphology given.</summary>
    public static TwelveLeadEcg Record(CardiacRhythm rhythm, int heartRate, EcgMorphology morphology, bool inferiorInfarct)
    {
        var withChange = new RhythmGenerator(7);
        var normal = new RhythmGenerator(7);
        var flat = morphology with { StShiftMv = 0, TWaveInversion = 0 };
        var n = (int)(Seconds * SampleRate);
        var leads = LeadNames.ToDictionary(l => l, _ => new List<double>(n));
        const double Dt = 1.0 / SampleRate;
        for (var i = 0; i < n; i++)
        {
            var (ii, v1) = withChange.Next(Dt, heartRate, rhythm, morphology);
            var (ii0, v10) = normal.Next(Dt, heartRate, rhythm, flat);
            var change = ii - ii0;   // the ST and T change as lead II shows it
            foreach (var lead in LeadNames)
                leads[lead].Add(Lead(lead, ii0, v10, v1, change, inferiorInfarct));
        }
        return new TwelveLeadEcg(LeadNames.Select(l => new EcgLeadTrace(l, leads[l])).ToList(),
            Interpret(rhythm, heartRate, morphology, inferiorInfarct));
    }

    private static double Lead(string lead, double ii, double v1Normal, double v1, double change, bool inferior)
    {
        // The normal complex in each lead, from II (and V1 for the right chest leads).
        var normal = lead switch
        {
            "I" => 0.6 * ii,
            "II" => ii,
            "III" => 0.45 * ii,
            "aVR" => -0.8 * ii,
            "aVL" => 0.15 * ii,
            "aVF" => 0.7 * ii,
            "V1" => v1Normal,
            "V2" => 0.6 * v1Normal + 0.3 * ii,
            "V3" => 0.3 * v1Normal + 0.6 * ii,
            "V4" => 1.2 * ii,
            "V5" => 1.1 * ii,
            _ => 0.9 * ii,
        };
        // Each lead's share of the ST and T change: inferior territory with reciprocal change, or diffuse (demand) change.
        var share = inferior
            ? lead switch { "II" => 1, "III" => 1.2, "aVF" => 1.1, "I" => -0.4, "aVL" => -0.8, "V2" => -0.3, "aVR" => -0.3, _ => 0 }
            : lead switch { "aVR" => -0.8, "V1" => -0.2, "III" => 0.5, "aVL" => 0.3, "I" => 0.6, "V2" => 0.5, "V3" => 0.8, _ => 1 };
        var brugada = lead switch { "V1" => v1 - v1Normal, "V2" => 0.7 * (v1 - v1Normal), _ => 0 };
        return normal + share * change + (lead is "V1" or "V2" ? brugada : 0);
    }

    /// <summary>"Sinus tachycardia, 118/min. ST elevation in II, III and aVF with reciprocal depression in I and aVL: inferior STEMI."</summary>
    public static string Interpret(CardiacRhythm rhythm, int heartRate, EcgMorphology m, bool inferiorInfarct)
    {
        var info = CardiacRhythms.Info(rhythm);
        var parts = new List<string> { info.HasPulse ? $"{RateName(rhythm, heartRate, info.Name)}, {heartRate}/min." : $"{info.Name}." };
        if (m.StShiftMv >= 0.04)
            parts.Add(inferiorInfarct
                ? $"ST elevation {m.StShiftMv * 10:0.0} mm in II, III and aVF with reciprocal depression in I and aVL: inferior STEMI."
                : $"ST elevation {m.StShiftMv * 10:0.0} mm.");
        else if (m.StShiftMv <= -0.04) parts.Add($"Diffuse ST depression {-m.StShiftMv * 10:0.0} mm with ST elevation in aVR: demand ischaemia.");
        if (m.TWaveInversion > 0.2) parts.Add("T-wave inversion in the lateral and inferior leads.");
        if (m.Brugada > 0.3) parts.Add("Coved ST elevation in V1 and V2: Brugada type 1 pattern.");
        if (parts.Count == 1 && info.HasPulse) parts.Add("No acute ST changes.");
        return string.Join(" ", parts);
    }

    private static string RateName(CardiacRhythm rhythm, int rate, string name) =>
        rhythm != CardiacRhythm.Sinus ? name : rate > 100 ? "Sinus tachycardia" : rate < 60 ? "Sinus bradycardia" : "Sinus rhythm";
}
