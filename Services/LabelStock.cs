using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services;

/// <summary>
/// A label stock to print on, in millimetres: a sheet (page size, the first label's corner, the step to the next label, how many
/// across and down) or a label printer's roll, where each label is its own page.
/// </summary>
public sealed record LabelStock(string Key, string Name, float Width, float Height, int Across = 1, int Down = 1, float PageWidth = 0, float PageHeight = 0,
    float Left = 0, float Top = 0, float StepX = 0, float StepY = 0)
{
    private const float Inch = 25.4f;

    /// <summary>One label per page, the page as large as the label: a label printer.</summary>
    public bool IsRoll => PageWidth <= 0;

    public int PerPage => Across * Down;

    /// <summary>"102 × 51 mm, 10 on a sheet".</summary>
    public string SizeText => $"{Width:0} × {Height:0} mm, {(IsRoll ? "one after another on the roll" : $"{PerPage} on a sheet")}";

    public (float X, float Y) PlaceOf(int index) => (Left + index % Across * StepX, Top + index / Across * StepY);

    /// <summary>The common sheets (Avery numbers; other makers copy the same sizes) and label printer rolls.</summary>
    public static readonly IReadOnlyList<LabelStock> All =
    [
        Letter("5163", "Avery 5163 / 8163 (Letter, 4 × 2 in)", 4f, 2f, 2, 5, 0.15625f, 0.5f, 4.1875f, 2f),
        Letter("5164", "Avery 5164 / 8164 (Letter, 4 × 3⅓ in)", 4f, 10f / 3, 2, 3, 0.15625f, 0.5f, 4.1875f, 10f / 3),
        Letter("5160", "Avery 5160 / 8160 (Letter, 2⅝ × 1 in)", 2.625f, 1f, 3, 10, 0.1875f, 0.5f, 2.75f, 1f),
        new("L7163", "Avery L7163 (A4, 99.1 × 38.1 mm)", 99.1f, 38.1f, 2, 7, 210, 297, 4.65f, 15.15f, 101.6f, 38.1f),
        new("L7160", "Avery L7160 (A4, 63.5 × 38.1 mm)", 63.5f, 38.1f, 3, 7, 210, 297, 7.2f, 15.15f, 66.04f, 38.1f),
        new("Roll4x2", "Label printer, 4 × 2 in", 4 * Inch, 2 * Inch),
        new("Dymo30256", "DYMO LabelWriter 30256 (4 × 2 5/16 in)", 4 * Inch, 2.3125f * Inch),
        new("Dymo30252", "DYMO LabelWriter 30252 (3½ × 1⅛ in)", 3.5f * Inch, 1.125f * Inch),
        new("DK1202", "Brother QL DK-1202 (100 × 62 mm)", 100, 62),
        new("DK1209", "Brother QL DK-1209 (62 × 29 mm)", 62, 29),
    ];

    public static LabelStock Find(string? key) => All.FirstOrDefault(s => s.Key == key) ?? All[0];

    private static LabelStock Letter(string key, string name, float width, float height, int across, int down, float left, float top, float stepX, float stepY) =>
        new(key, name, width * Inch, height * Inch, across, down, 8.5f * Inch, 11 * Inch, left * Inch, top * Inch, stepX * Inch, stepY * Inch);
}
