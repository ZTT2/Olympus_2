using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Cbt;

namespace Olympus_2.Models.Training;

/// <summary>
/// Links a Sim Physics artifact or test name to its section of the CBT Physics library (SPH.13, pure): the section whose title is the
/// name, else one whose title holds the name, else one whose title (four letters or more) the name holds. Null when no section fits
/// (the link then opens the top of the Physics library).
/// </summary>
public static class CbtLinks
{
    public static int? SectionFor(string? term, IEnumerable<CbtNode> nodes)
    {
        if (string.IsNullOrWhiteSpace(term)) return null;
        var sections = nodes.Where(n => n.IsSection && n.Library == CbtLibraries.Physics).ToList();
        var t = term.Trim();
        return (sections.FirstOrDefault(s => string.Equals(s.Title.Trim(), t, StringComparison.OrdinalIgnoreCase))
                ?? sections.FirstOrDefault(s => s.Title.Contains(t, StringComparison.OrdinalIgnoreCase))
                ?? sections.Where(s => s.Title.Trim().Length >= 4 && t.Contains(s.Title.Trim(), StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(s => s.Title.Length).FirstOrDefault())?.Id;
    }
}
