using System.Collections.Generic;

namespace Olympus_2.Models.SimMed;

/// <summary>A patient preset: a named set of vitals the instructor console applies in one click.</summary>
public sealed record PatientPreset(string Name, string Description, PatientVitals Vitals);

/// <summary>The built-in patient presets of the Sim Med instructor console (adult values for teaching, not clinical limits).</summary>
public static class PatientPresets
{
    public static readonly PatientPreset NormalAdult = new("Normal Adult", "Healthy resting adult",
        new PatientVitals(80, 14, 99, 38, 37.0, 120, 80, 6, 120, 80));

    public static readonly IReadOnlyList<PatientPreset> All =
    [
        NormalAdult,
        new("Tachycardia", "Sinus tachycardia, mild fever",
            new PatientVitals(135, 20, 97, 34, 37.8, 110, 70, 5, 110, 70)),
        new("Bradycardia", "Sinus bradycardia, soft pressure",
            new PatientVitals(42, 12, 97, 40, 36.6, 95, 55, 7, 95, 55)),
        new("Hypoxia", "Desaturation with compensatory tachypnoea",
            new PatientVitals(115, 28, 84, 30, 37.0, 135, 85, 8, 135, 85)),
        new("Hypotension", "Shock: low pressure, fast and shallow",
            new PatientVitals(128, 26, 92, 28, 36.2, 78, 42, 2, 78, 42)),
        new("Hypertension", "Hypertensive crisis",
            new PatientVitals(92, 16, 98, 37, 37.0, 185, 110, 9, 185, 110)),
    ];
}
