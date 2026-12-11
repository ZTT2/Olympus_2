using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Services;

/// <summary>One commercial lead sheet: its nominal thickness, its weight per area and the trade name (SHD.08).</summary>
public sealed record LeadSheet(string Nominal, double Millimetres, double PoundsPerSquareFoot)
{
    /// <summary>Weight per square metre: lead is 11.34 g/cm³, so 11.34 kg/m² per mm.</summary>
    public double KilogramsPerSquareMetre => Millimetres * LeadSheetStock.LeadDensity;

    /// <summary>"1/16 in (1.58 mm) · 4 lb/ft² · 17.9 kg/m²".</summary>
    public string Display
    {
        get
        {
            var c = CultureInfo.CurrentCulture;
            return $"{Nominal} ({Millimetres.ToString("0.##", c)} mm) · {PoundsPerSquareFoot.ToString("0.#", c)} lb/ft² · " +
                   $"{KilogramsPerSquareMetre.ToString("0.#", c)} kg/m²";
        }
    }

    /// <summary>"1/16 in (4 lb)": short, for a table cell.</summary>
    public string ShortDisplay => $"{Nominal} ({PoundsPerSquareFoot.ToString("0.#", CultureInfo.CurrentCulture)} lb)";
}

/// <summary>
/// The commercial lead sheet sizes (SHD.08): the thinnest stock sheet that meets a required lead thickness, with its weight per
/// area, for the contractor's and the client's quote. Sheet lead is sold by weight per square foot; 1 lb/ft² is 1/64 in (0.40 mm).
/// Pure.
/// </summary>
public static class LeadSheetStock
{
    /// <summary>Density of lead, g/cm³ (= kg/m² per mm).</summary>
    public const double LeadDensity = 11.34;

    /// <summary>The usual stock sheets, thinnest first.</summary>
    public static readonly IReadOnlyList<LeadSheet> Sheets = new[]
    {
        new LeadSheet("1/64 in", 0.40, 1),
        new LeadSheet("1/32 in", 0.79, 2),
        new LeadSheet("0.04 in", 1.00, 2.5),
        new LeadSheet("3/64 in", 1.19, 3),
        new LeadSheet("1/16 in", 1.58, 4),
        new LeadSheet("5/64 in", 1.98, 5),
        new LeadSheet("3/32 in", 2.38, 6),
        new LeadSheet("1/8 in", 3.17, 8),
        new LeadSheet("5/32 in", 3.97, 10),
        new LeadSheet("3/16 in", 4.76, 12),
        new LeadSheet("1/4 in", 6.35, 16),
    };

    /// <summary>
    /// The thinnest stock sheet of at least <paramref name="requiredMillimetres"/> mm Pb; null when nothing is required (≤ 0) or the
    /// requirement is thicker than the thickest sheet (then sheets are layered: see <see cref="LayersFor"/>).
    /// A 0.005 mm tolerance keeps a requirement printed as 1.58 on the 1/16 in sheet.
    /// </summary>
    public static LeadSheet? NearestFor(double? requiredMillimetres)
    {
        if (requiredMillimetres is not { } mm || mm <= 0 || double.IsNaN(mm)) return null;
        return Sheets.FirstOrDefault(s => s.Millimetres + 0.005 >= mm);
    }

    /// <summary>For a requirement past the thickest sheet: how many of the thickest sheets, layered, meet it.</summary>
    public static int LayersFor(double requiredMillimetres) =>
        requiredMillimetres <= 0 ? 0 : (int)Math.Ceiling((requiredMillimetres - 0.005) / Sheets[^1].Millimetres);

    /// <summary>
    /// The stock suggestion for a lead thickness: "1/16 in (1.58 mm) · 4 lb/ft² · 17.9 kg/m²", or "2 × 1/4 in …" past the thickest
    /// sheet; null when nothing is required.
    /// </summary>
    public static string? SuggestionFor(double? requiredMillimetres)
    {
        if (requiredMillimetres is not { } mm || mm <= 0 || double.IsNaN(mm)) return null;
        if (NearestFor(mm) is { } sheet) return sheet.Display;
        return $"{LayersFor(mm).ToString(CultureInfo.CurrentCulture)} × {Sheets[^1].Display}";
    }

    /// <summary>"1/16 in (4 lb)" or "2 × 1/4 in (16 lb)"; null when nothing is required.</summary>
    public static string? ShortSuggestionFor(double? requiredMillimetres)
    {
        if (requiredMillimetres is not { } mm || mm <= 0 || double.IsNaN(mm)) return null;
        if (NearestFor(mm) is { } sheet) return sheet.ShortDisplay;
        return $"{LayersFor(mm).ToString(CultureInfo.CurrentCulture)} × {Sheets[^1].ShortDisplay}";
    }
}
