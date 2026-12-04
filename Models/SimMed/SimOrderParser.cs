using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.SimMed;

/// <summary>What an order from the console's order bar acts on: the engine, the instructor's vitals and the cuff.</summary>
public interface ISimOrderTarget
{
    PatientPhysiology Physiology { get; }

    /// <summary>The transition used when an order doesn't say "over …", seconds.</summary>
    double DefaultTransitionSeconds { get; }

    /// <summary>Moves the instructor's vitals by <paramref name="patch"/> over <paramref name="seconds"/>.</summary>
    void SetVitals(VitalsPatch patch, double seconds);

    void CycleNibp();
}

/// <summary>
/// One parsed order: what it will do in words (shown under the order bar before Enter), a warning when it is unusual (a
/// dose far above the reference), and the action; <see cref="Run"/> is null when the text was not understood.
/// </summary>
public sealed record SimOrder(string Label, Action<ISimOrderTarget>? Run, string? Warning = null)
{
    public bool IsUnderstood => Run is not null;
}

/// <summary>
/// Reads the console's order bar (plain words, case ignored): a drug and dose ("ketamine 3.5 mg/kg", "norepinephrine
/// 0.1 mcg/kg/min" on the next free pump), a rhythm ("vt", "af"), vitals ("hr 140 over 30 s", "bp 80/45 over 2 min"),
/// an intervention ("intubate", "o2"), "tourniquet", a bleed ("bleed thigh 200"), a complication ("anaphylaxis"), an
/// imaging study ("ct head"), "assess pupils", "decide activate MTP", "cycle nibp", and any of these after
/// "in 2 min" to schedule it. Forgiving the way people talk: order verbs and route words are dropped ("push 5 mg
/// ketamine iv"), the dose may come first ("5 mg of ketamine"), common names and slang find the drug ("adrenaline",
/// "versed", "sux"), a near miss on the name still finds it ("ketamin", "rock your onium"), and g, mg and mcg convert.
/// The label always names the drug it found, so the instructor sees what will run before pressing Enter.
/// </summary>
public static partial class SimOrderParser
{
    public const string NotUnderstood =
        "Not understood. Try a drug and dose, a rhythm, \"bp 90/50\", \"intubate\", \"tourniquet\" or \"ct head\".";

    public static SimOrder? Parse(string? text, ISimOrderTarget target)
    {
        var s = Normalise(text);
        if (s.Length == 0) return null;

        var later = InPattern().Match(s);
        if (later.Success)
        {
            var seconds = Seconds(later.Groups[1].Value, later.Groups[2].Value);
            var inner = ParseNow(later.Groups[3].Value, target);
            if (!inner.IsUnderstood) return inner;
            var when = VitalsTransition.Label(seconds)[5..];
            return new SimOrder($"In {when}: {inner.Label}",
                t => t.Physiology.Schedule(seconds, inner.Label, _ => inner.Run!(t)), inner.Warning);
        }
        return ParseNow(s, target);
    }

    private static SimOrder ParseNow(string s, ISimOrderTarget target)
    {
        var over = OverPattern().Match(s);
        var transition = over.Success ? Seconds(over.Groups[1].Value, over.Groups[2].Value) : target.DefaultTransitionSeconds;
        var core = StripCommandWords(over.Success ? s[..over.Index].Trim() : s);
        if (core.Length == 0) return new SimOrder(NotUnderstood, null);

        if (core is "cycle nibp" or "nibp") return new("Cycle NIBP now", t => t.CycleNibp());

        if (Rhythm(core) is { } rhythm)
            return new($"Rhythm: {CardiacRhythms.Info(rhythm).Name}", t => t.Physiology.SetRhythm(rhythm));

        var bp = BpPattern().Match(core);
        if (bp.Success)
        {
            int sys = int.Parse(bp.Groups[1].Value, CultureInfo.InvariantCulture), dia = int.Parse(bp.Groups[2].Value, CultureInfo.InvariantCulture);
            return new($"Blood pressure to {sys}/{dia} {Over(transition)}", t => t.SetVitals(new VitalsPatch(Systolic: sys, Diastolic: dia), transition));
        }
        var vital = VitalPattern().Match(core);
        if (vital.Success && double.TryParse(vital.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            var key = vital.Groups[1].Value;
            var patch = key switch
            {
                "hr" => new VitalsPatch(HeartRate: (int)Math.Round(value)),
                "rr" => new VitalsPatch(RespiratoryRate: (int)Math.Round(value)),
                "spo2" => new VitalsPatch(SpO2: (int)Math.Round(value)),
                "etco2" => new VitalsPatch(EtCo2: (int)Math.Round(value)),
                "temp" => new VitalsPatch(Temperature: value),
                "cvp" => new VitalsPatch(Cvp: (int)Math.Round(value)),
                "sbp" => new VitalsPatch(Systolic: (int)Math.Round(value)),
                _ => new VitalsPatch(Diastolic: (int)Math.Round(value)),
            };
            return new($"{key.ToUpperInvariant()} to {value.ToString("0.#", CultureInfo.CurrentCulture)} {Over(transition)}",
                t => t.SetVitals(patch, transition));
        }

        if (core.StartsWith("assess ", StringComparison.Ordinal) || core.StartsWith("check ", StringComparison.Ordinal))
        {
            var what = core[(core.IndexOf(' ') + 1)..];
            var f = AbcdeFindings.All.FirstOrDefault(f => f.Key == what || f.Label.ToLowerInvariant().StartsWith(what, StringComparison.Ordinal));
            return f is null
                ? new("No ABCDE finding called \"" + what + "\".", null)
                : new($"Log: the team assessed {f.Label.ToLowerInvariant()} ({target.Physiology.Findings[f.Key]})", t => t.Physiology.RecordAssessed(f.Key));
        }
        if (core.StartsWith("decide ", StringComparison.Ordinal) || core.StartsWith("decision ", StringComparison.Ordinal))
        {
            var what = core[(core.IndexOf(' ') + 1)..];
            return new($"Log team decision: {what}", t => t.Physiology.RecordDecision(what));
        }

        if (core == "tourniquet")
        {
            var limb = target.Physiology.Bleeds.FirstOrDefault(b => BleedSites.IsLimb(b.Site) && b.Control != BleedControl.Tourniquet);
            return limb is null
                ? new("No limb bleed to put a tourniquet on.", null)
                : new($"Tourniquet on the {BleedSites.Name(limb.Site).ToLowerInvariant()}", t => t.Physiology.ControlBleed(limb.Id, BleedControl.Tourniquet));
        }
        var bleed = BleedPattern().Match(core);
        if (bleed.Success)
        {
            var words = bleed.Groups[1].Value;
            var site = BleedSites.Startable.Cast<BleedSite?>()
                .FirstOrDefault(x => BleedSites.Name(x!.Value).ToLowerInvariant().Contains(words, StringComparison.Ordinal));
            var rate = double.Parse(bleed.Groups[2].Value, CultureInfo.InvariantCulture);
            return site is null
                ? new("No bleed site called \"" + words + "\".", null)
                : new($"Start bleeding: {BleedSites.Name(site.Value)} {rate:0} mL/min", t => t.Physiology.StartBleed(site.Value, rate));
        }

        if (Study(core) is { } study) return new($"Send to imaging: {study.Name}", t => t.Physiology.OrderImaging(study));

        var intervention = Interventions.All.FirstOrDefault(i => i.Key == core)
                           ?? (core.Length > 3 ? Interventions.All.FirstOrDefault(i => i.Name.ToLowerInvariant().StartsWith(core, StringComparison.Ordinal)) : null);
        if (intervention is not null)
        {
            var running = intervention.Ongoing && target.Physiology.RunningInterventions.ContainsKey(intervention.Kind);
            return new((running ? "Stop: " : "") + intervention.Name, t => t.Physiology.Perform(intervention.Kind));
        }

        var complication = core.Length > 4
            ? Complications.All.FirstOrDefault(c => c.Name.ToLowerInvariant().StartsWith(core, StringComparison.Ordinal))
            : null;
        if (complication is not null)
            return new($"Start complication: {complication.Name}", t => t.Physiology.StartComplication(complication.Kind));

        return Drug(core, target) ?? new SimOrder(NotUnderstood, null);
    }

    private static SimOrder? Drug(string core, ISimOrderTarget target)
    {
        string name, number, unit;
        var m = DrugPattern().Match(core);
        if (m.Success) (name, number, unit) = (m.Groups[1].Value.Trim(), m.Groups[2].Value, m.Groups[3].Value);
        else
        {
            var first = DoseFirstPattern().Match(core);
            if (!first.Success) return null;
            (name, number, unit) = (first.Groups[3].Value.Trim(), first.Groups[1].Value, first.Groups[2].Value);
        }
        var drug = FindDrug(name);
        if (drug is null || !double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
            return null;
        unit = Unit(unit);
        var kg = target.Physiology.Patient.WeightKg;

        if (unit.Contains("/min", StringComparison.Ordinal) || unit.Contains("/h", StringComparison.Ordinal) || (unit.Length == 0 && !drug.CanBolus))
        {
            if (!drug.CanInfuse) return new($"{drug.Name} isn't given as an infusion.", null);
            var label = DoseUnits.Label(drug.InfusionUnit!.Value);
            if (unit.Length > 0 && unit != label) return new($"{drug.Name} runs in {label}.", null);
            var channel = target.Physiology.Pumps.FirstOrDefault(p => !p.IsRunning)?.Channel ?? 'D';
            var ml = DoseMath.PumpMlPerHour(drug, amount, drug.InfusionUnit.Value, kg);
            return new($"Pump {channel}: {drug.Name} {Num(amount)} {label}" + (ml is { } x ? $" ({Num(x)} mL/h)" : ""),
                t => t.Physiology.SetInfusion(channel, drug, amount),
                amount > drug.ReferenceInfusionRate * 2.5 ? $"That is {amount / drug.ReferenceInfusionRate:0.#}× the usual rate." : null);
        }

        if (!drug.CanBolus) return new($"{drug.Name} is given only as an infusion.", null);
        var bolusUnit = DoseUnits.Label(drug.BolusUnit);
        var perKgTotal = bolusUnit.Replace("/kg", "", StringComparison.Ordinal);
        if (unit.Length > 0 && unit != bolusUnit)
        {
            if (MassFactor(unit) is { } from && MassFactor(perKgTotal) is { } to)
            {
                amount *= from / to;
                if (DoseUnits.IsPerKg(drug.BolusUnit)) amount /= kg;
            }
            else return new($"{drug.Name} is dosed in {bolusUnit}.", null);
        }
        var times = amount / drug.ReferenceBolus;
        var total = DoseUnits.IsPerKg(drug.BolusUnit) ? $" = {Num(DoseMath.Total(amount, drug.BolusUnit, kg))} {perKgTotal} for {Num(kg)} kg" : "";
        return new($"{drug.Name} {Num(amount)} {bolusUnit}{total}, IV bolus", t => t.Physiology.GiveBolus(drug, amount),
            times >= 2.5 ? $"That is {times:0.#}× the reference dose." : null);
    }

    private static CardiacRhythm? Rhythm(string s) => s switch
    {
        "sinus" or "nsr" => CardiacRhythm.Sinus,
        "af" or "afib" or "a fib" or "atrial fibrillation" => CardiacRhythm.AtrialFibrillation,
        "flutter" or "atrial flutter" => CardiacRhythm.AtrialFlutter,
        "svt" => CardiacRhythm.SupraventricularTachycardia,
        "pvc" or "pvcs" => CardiacRhythm.SinusWithPvcs,
        "1st degree" or "first degree" or "first-degree av block" => CardiacRhythm.FirstDegreeBlock,
        "mobitz" or "mobitz i" or "mobitz 1" or "wenckebach" => CardiacRhythm.MobitzOne,
        "chb" or "3rd degree" or "third degree" or "complete heart block" => CardiacRhythm.ThirdDegreeBlock,
        "vt" or "vtach" => CardiacRhythm.VentricularTachycardia,
        "torsades" => CardiacRhythm.Torsades,
        "vf" or "vfib" => CardiacRhythm.VentricularFibrillation,
        "pea" => CardiacRhythm.PulselessElectricalActivity,
        "asystole" => CardiacRhythm.Asystole,
        _ => null,
    };

    private static ImagingStudy? Study(string s)
    {
        var key = s.Replace(' ', '-');
        return ImagingStudies.Find(key)
               ?? (s.Length > 3 ? ImagingStudies.All.FirstOrDefault(x => x.Name.ToLowerInvariant().StartsWith(s, StringComparison.Ordinal)) : null);
    }

    /// <summary>Drops what people say around an order: "please push", "let's give", "iv push", "stat".</summary>
    private static string StripCommandWords(string s)
    {
        var t = LeadingWords().Replace(s, "");
        t = TrailingWords().Replace(t, "");
        return t.Trim();
    }

    /// <summary>Other names a drug is ordered by (UK names, brands, ward slang), to the drug's key.</summary>
    private static readonly Dictionary<string, string> DrugAliases = new(StringComparer.Ordinal)
    {
        ["adrenaline"] = "epinephrine", ["adrenalin"] = "epinephrine", ["epi"] = "epinephrine",
        ["noradrenaline"] = "norepinephrine", ["norad"] = "norepinephrine", ["norepi"] = "norepinephrine",
        ["levophed"] = "norepinephrine", ["levo"] = "norepinephrine",
        ["roc"] = "rocuronium", ["rocc"] = "rocuronium",
        ["sux"] = "succinylcholine", ["succs"] = "succinylcholine", ["sucks"] = "succinylcholine",
        ["scoline"] = "succinylcholine", ["suxamethonium"] = "succinylcholine",
        ["versed"] = "midazolam", ["midaz"] = "midazolam", ["narcan"] = "naloxone", ["amio"] = "amiodarone",
        ["tpa"] = "alteplase", ["t pa"] = "alteplase", ["activase"] = "alteplase", ["tnk"] = "tenecteplase",
        ["tranexamic"] = "txa", ["d50"] = "dextrose", ["d 50"] = "dextrose",
        ["ns"] = "saline", ["normal saline"] = "saline", ["fluids"] = "saline", ["fluid"] = "saline",
        ["solu cortef"] = "hydrocortisone", ["solucortef"] = "hydrocortisone", ["fent"] = "fentanyl",
        ["calcium chloride"] = "calcium", ["cagluc"] = "calcium",
    };

    /// <summary>
    /// The drug a name means: its key, the start of its name, an alias, or else the one drug whose name is a near miss
    /// (a few letters off, or the same consonants in the same order, spaces ignored), as speech recognition hears
    /// "ketamine" as "keta mean".
    /// </summary>
    internal static SimDrug? FindDrug(string name)
    {
        var n = name.Trim();
        if (n.Length == 0) return null;
        var drugs = SimDrugs.Everything;
        var found = drugs.FirstOrDefault(d => d.Key == n || d.Name.ToLowerInvariant().StartsWith(n, StringComparison.Ordinal));
        if (found is not null) return found;
        if (DrugAliases.TryGetValue(n, out var key)) return SimDrugs.Find(key);

        var squashed = n.Replace(" ", "", StringComparison.Ordinal);
        var allowed = squashed.Length switch { < 5 => 0, < 8 => 1, < 10 => 2, _ => 3 };
        if (allowed == 0) return null;
        var sound = Consonants(squashed);
        var names = drugs.SelectMany(d => new[] { d.Key, d.Name.ToLowerInvariant(), d.Name.ToLowerInvariant().Split(' ')[0] }
                .Select(x => (Text: x.Replace(" ", "", StringComparison.Ordinal), Drug: d)))
            .Concat(DrugAliases.Select(a => (Text: a.Key.Replace(" ", "", StringComparison.Ordinal), Drug: SimDrugs.Find(a.Value)!)))
            .Where(x => x.Drug is not null && x.Text.Length >= 4);
        var best = names.Select(x => (x.Drug, Distance: sound.Length >= 3 && sound == Consonants(x.Text)
                ? Math.Min(1, Distance(squashed, x.Text))
                : Distance(squashed, x.Text)))
            .Where(x => x.Distance <= allowed)
            .OrderBy(x => x.Distance)
            .ToList();
        if (best.Count == 0) return null;
        var closest = best.Where(x => x.Distance == best[0].Distance).Select(x => x.Drug.Key).Distinct().ToList();
        return closest.Count == 1 ? best[0].Drug : null;
    }

    /// <summary>How a word sounds, roughly: its first letter, then its consonants with c/q as k, ph as f, z as s, no repeats.</summary>
    private static string Consonants(string word)
    {
        var w = word.Replace("ph", "f", StringComparison.Ordinal);
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < w.Length; i++)
        {
            var c = w[i] switch { 'c' or 'q' => 'k', 'z' => 's', var x => x };
            if (i > 0 && "aeiouyhw".Contains(c, StringComparison.Ordinal)) continue;
            if (!char.IsLetter(c)) continue;
            if (sb.Length > 0 && sb[^1] == c) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Edit distance (insertions, deletions, substitutions) between two words.</summary>
    internal static int Distance(string a, string b)
    {
        var row = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) row[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }
        return row[b.Length];
    }

    /// <summary>A unit as written or said ("mgs", "milligrams", "ug", "cc", "mcg/kilo/minute") in the order bar's spelling.</summary>
    private static string Unit(string unit) => unit.Length == 0
        ? unit
        : string.Join('/', unit.Split('/').Select(part => part switch
        {
            "mgs" or "milligram" or "milligrams" or "mig" or "migs" => "mg",
            "mcgs" or "ug" or "microgram" or "micrograms" or "mic" or "mics" or "mike" or "mikes" => "mcg",
            "gm" or "gms" or "gram" or "grams" => "g",
            "mls" or "mil" or "mils" or "cc" or "ccs" or "millilitre" or "milliliter" or "millilitres" or "milliliters" => "ml",
            "kilo" or "kilos" or "kgs" or "kig" or "kigs" or "kilogram" or "kilograms" => "kg",
            "minute" or "minutes" or "mins" => "min",
            "hr" or "hour" or "hours" => "h",
            _ => part,
        }));

    /// <summary>A total mass unit in milligrams (g, mg, mcg), else null.</summary>
    private static double? MassFactor(string unit) => unit switch
    {
        "g" => 1000,
        "mg" => 1,
        "mcg" => 0.001,
        _ => null,
    };

    private static string Over(double seconds) => seconds <= 0 ? "at once" : "over " + VitalsTransition.Label(seconds)[5..];

    private static string Num(double x) => x.ToString("0.##", CultureInfo.CurrentCulture);

    private static double Seconds(string number, string unit) =>
        double.Parse(number, CultureInfo.InvariantCulture) * (unit.StartsWith('m') ? 60 : 1);

    private static string Normalise(string? text) =>
        Regex.Replace((text ?? "").Trim().ToLowerInvariant(), @"\s+", " ");

    [GeneratedRegex(@"^in (\d+(?:\.\d+)?) ?(s|sec|secs|seconds?|m|min|mins|minutes?) (.+)$")]
    private static partial Regex InPattern();

    [GeneratedRegex(@"\bover (\d+(?:\.\d+)?) ?(s|sec|secs|seconds?|m|min|mins|minutes?)$")]
    private static partial Regex OverPattern();

    [GeneratedRegex(@"^bp (\d{1,3}) ?/ ?(\d{1,3})$")]
    private static partial Regex BpPattern();

    [GeneratedRegex(@"^(hr|rr|spo2|etco2|temp|cvp|sbp|dbp) (\d+(?:\.\d+)?)$")]
    private static partial Regex VitalPattern();

    [GeneratedRegex(@"^bleed ([a-z ]+?) (\d+(?:\.\d+)?)(?: ?ml/min)?$")]
    private static partial Regex BleedPattern();

    [GeneratedRegex(@"^([a-z][a-z0-9 %.\-]*?) (\d+(?:\.\d+)?) ?([a-z/]*)$")]
    private static partial Regex DrugPattern();

    /// <summary>Dose first: "5 mg ketamine", "1 g of txa", "0.1 mcg/kg/min norepinephrine".</summary>
    [GeneratedRegex(@"^(\d+(?:\.\d+)?) ?([a-z/]+)? (?:of )?([a-z][a-z0-9 %.\-]*)$")]
    private static partial Regex DoseFirstPattern();

    [GeneratedRegex(@"^(?:(?:please|ok|okay|right|so|and|then|now|let'?s|lets|can (?:we|you|i)|could (?:we|you)|we'?ll|we will|i'?d like to|i want to|i want|id like to|go ahead and) )*(?:(?:push|give|get|we need|i need|need|administer|draw up|bolus|start|hang|run|commence|begin|initiate|put on|put up) (?:(?:a|an|the|another|some) )?)?")]
    private static partial Regex LeadingWords();

    [GeneratedRegex(@"(?: (?:iv push|iv bolus|ivp|iv|io|intravenous|intravenously|push|bolus|stat|now|please|slowly|slow|right now|thanks|thank you))+$")]
    private static partial Regex TrailingWords();
}
