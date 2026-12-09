using System;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// How a dose report's patient shows in lists (DOS-09): initials and the last four MRN digits, so a list on a shared screen or a
/// projector at a site does not show who the patient is. The detail pane and the PDF show the full name and MRN.
/// </summary>
public static class DosePrivacy
{
    /// <summary>"Hernandez, Teresa" → "T. H."; "Teresa Hernandez" → "T. H."; blank → "—".</summary>
    public static string Initials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "—";
        // "Last, First" is written the other way round.
        var parts = name.Contains(',')
            ? name.Split(',', 2).Reverse()
            : new[] { name };
        var words = parts.SelectMany(p => p.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(w => char.IsLetter(w[0])).ToList();
        if (words.Count == 0) return "—";
        var initials = words.Count == 1 ? new[] { words[0] } : new[] { words[0], words[^1] };
        return string.Join(" ", initials.Select(w => char.ToUpperInvariant(w[0]) + "."));
    }

    /// <summary>"PIC-00418831" → "•••• 8831"; four characters or fewer are masked whole.</summary>
    public static string MaskedMrn(string? mrn)
    {
        var value = mrn?.Trim() ?? string.Empty;
        if (value.Length == 0) return "—";
        return value.Length <= 4 ? "••••" : "•••• " + value[^4..];
    }
}
