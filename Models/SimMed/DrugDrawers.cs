using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>The drawers of the Sim Med drug cart, top to bottom, each holding the drugs with one kind of effect.</summary>
public enum DrugDrawer { Circulation, Rhythm, Intubation, PainAndReversal, Bleeding, Metabolic, Fluids, Other }

/// <summary>One drawer: its number on the cart, its label and what its drugs do.</summary>
public sealed record DrugDrawerInfo(DrugDrawer Drawer, int Number, string Name, string Effect);

/// <summary>
/// Sorts the drug cart by effect (Treat › Drug cart, Resus bay › Crash cart): pressors in drawer 1, rhythm drugs in 2,
/// intubation drugs in 3, and so on. A drug's drawer comes from its class, so saved drugs land in the right drawer when
/// their class is one the cart knows (synonyms such as "Vasopressor" or "Opioid" included), else in Other. Pure.
/// </summary>
public static class DrugDrawers
{
    public static readonly IReadOnlyList<DrugDrawerInfo> All =
    [
        new(DrugDrawer.Circulation, 1, "Circulation", "Raise blood pressure and heart rate"),
        new(DrugDrawer.Rhythm, 2, "Heart rhythm", "Slow, speed up or reset the rhythm"),
        new(DrugDrawer.Intubation, 3, "Intubation", "Put to sleep, sedate, paralyse"),
        new(DrugDrawer.PainAndReversal, 4, "Pain and reversal", "Treat pain, reverse opioids, antidotes"),
        new(DrugDrawer.Bleeding, 5, "Bleeding and clots", "Dissolve clots or stop bleeding"),
        new(DrugDrawer.Metabolic, 6, "Metabolic", "Electrolytes, glucose, steroids"),
        new(DrugDrawer.Fluids, 7, "Fluids", "Volume"),
        new(DrugDrawer.Other, 8, "Other", "Saved drugs whose class fits no drawer"),
    ];

    private static readonly Dictionary<string, DrugDrawer> ByClass = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pressor"] = DrugDrawer.Circulation, ["Vasopressor"] = DrugDrawer.Circulation, ["Inotrope"] = DrugDrawer.Circulation,
        ["Antiarrhythmic"] = DrugDrawer.Rhythm, ["Anticholinergic"] = DrugDrawer.Rhythm, ["Chronotrope"] = DrugDrawer.Rhythm,
        ["Induction"] = DrugDrawer.Intubation, ["Sedation"] = DrugDrawer.Intubation, ["Sedative"] = DrugDrawer.Intubation,
        ["Paralytic"] = DrugDrawer.Intubation, ["Neuromuscular blocker"] = DrugDrawer.Intubation,
        ["Analgesia"] = DrugDrawer.PainAndReversal, ["Analgesic"] = DrugDrawer.PainAndReversal, ["Opioid"] = DrugDrawer.PainAndReversal,
        ["Reversal"] = DrugDrawer.PainAndReversal, ["Antidote"] = DrugDrawer.PainAndReversal,
        ["Lytic"] = DrugDrawer.Bleeding, ["Thrombolytic"] = DrugDrawer.Bleeding, ["Haemostatic"] = DrugDrawer.Bleeding,
        ["Hemostatic"] = DrugDrawer.Bleeding, ["Anticoagulant"] = DrugDrawer.Bleeding,
        ["Electrolyte"] = DrugDrawer.Metabolic, ["Steroid"] = DrugDrawer.Metabolic, ["Metabolic"] = DrugDrawer.Metabolic,
        ["Fluid"] = DrugDrawer.Fluids, ["Fluids"] = DrugDrawer.Fluids, ["Blood product"] = DrugDrawer.Fluids,
    };

    /// <summary>The drawer <paramref name="drug"/> lives in.</summary>
    public static DrugDrawer Of(SimDrug drug)
    {
        if (drug.IsLytic) return DrugDrawer.Bleeding;
        return ByClass.TryGetValue(drug.DrugClass.Trim(), out var drawer) ? drawer : DrugDrawer.Other;
    }

    public static DrugDrawerInfo Info(DrugDrawer drawer) => All.First(d => d.Drawer == drawer);

    /// <summary>The drawers that hold any of <paramref name="drugs"/>, in cart order, each with its drugs by name.</summary>
    public static IReadOnlyList<(DrugDrawerInfo Drawer, IReadOnlyList<SimDrug> Drugs)> Sort(IEnumerable<SimDrug> drugs)
    {
        var byDrawer = drugs.GroupBy(Of).ToDictionary(g => g.Key, g => (IReadOnlyList<SimDrug>)g.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
        return All.Where(d => byDrawer.ContainsKey(d.Drawer)).Select(d => (d, byDrawer[d.Drawer])).ToList();
    }
}
