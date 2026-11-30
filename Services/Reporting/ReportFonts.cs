using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using QuestPDF.Drawing;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// Font families Olympus ships for test reports (embedded resources <c>ReportFonts.*.ttf</c>), registered with QuestPDF once,
/// so a template that names them prints the same on every computer, installed or not. Montserrat (SIL OFL 1.1) is the
/// practice's report font.
/// </summary>
public static class ReportFonts
{
    private static readonly object Gate = new();
    private static IReadOnlySet<string>? _families;

    /// <summary>The bundled family names, registering them on first use.</summary>
    public static IReadOnlySet<string> Families
    {
        get
        {
            if (_families is not null) return _families;
            lock (Gate)
            {
                if (_families is not null) return _families;
                var assembly = typeof(ReportFonts).Assembly;
                var families = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("ReportFonts.", StringComparison.Ordinal)
                                                                                    && n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        using var stream = assembly.GetManifestResourceStream(name);
                        if (stream is null) continue;
                        FontManager.RegisterFontFromStream(stream);
                        families.Add(FamilyOf(name));
                    }
                    catch (Exception ex)
                    {
                        LogService.Warn($"The bundled report font {name} could not be loaded: {ex.Message}");
                    }
                }
                _families = families;
                return _families;
            }
        }
    }

    /// <summary>True when the family ships with Olympus.</summary>
    public static bool IsBundled(string? family) => !string.IsNullOrWhiteSpace(family) && Families.Contains(family.Trim());

    /// <summary>"ReportFonts.Montserrat-Bold.ttf" → "Montserrat".</summary>
    private static string FamilyOf(string resource)
    {
        var file = resource["ReportFonts.".Length..^".ttf".Length];
        var dash = file.IndexOf('-');
        return dash > 0 ? file[..dash] : file;
    }
}
