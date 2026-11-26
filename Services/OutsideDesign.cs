using System;
using System.Globalization;

namespace Olympus_2.Services;

/// <summary>
/// Outside designs (no calculation): the requirement is what the outside designer wrote, e.g. "1/16 in Pb",
/// "1.6 mm Pb", "6 in concrete". A lead equivalent ("Pb" or "lead") on a lead barrier is its thickness; on another
/// material it is kept as the lead equivalent only.
/// </summary>
public static class OutsideDesign
{
    public static BarrierResult RequirementFrom(string? text, string? material)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new BarrierResult(null, null, null, null, 0, null, "No requirement entered by the outside designer.");

        if (!ThicknessParser.TryParse(text, out var mm, out var isLead, out var readProblem))
        {
            var problem = $"Required shielding '{text}' not understood: {readProblem} (e.g. 1.6 mm Pb, 1/16 in, 15 cm)";
            return new BarrierResult(null, null, null, null, 0, problem, problem);
        }

        var lead = string.Equals(material, "Lead", StringComparison.OrdinalIgnoreCase);
        double? required = isLead && !lead ? null : mm;
        double? leadEq = isLead || lead ? mm : null;
        var c = CultureInfo.CurrentCulture;
        var detail = $"Required by the outside designer: {text.Trim()} = {mm.ToString("0.##", c)} mm{(isLead ? " Pb" : "")}";
        return new BarrierResult(required, leadEq, null, null, 0, null, detail);
    }
}
