using System;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// Column transforms (<c>Col^name</c> in the catalogue, design OLY-19 §12 option A, board decision D-1): the wire carries a
/// reduced value and the installation keeps the full one. Shared by the app's translator and the service's column check,
/// so both read the same rule.
/// <list type="bullet">
/// <item><c>year</c>: a date (<c>yyyy-MM-dd</c>) travels as its year (<c>"2026"</c>). On apply an installation keeps its own
/// date when the year agrees, else it stores <c>yyyy-01-01</c>, so the app still reads a date (<c>DoseReports.ExamDate</c>).</item>
/// </list>
/// </summary>
public static class SyncTransform
{
    public const string Year = "year";

    /// <summary>The value to send for a local value.</summary>
    public static string? ToWire(string? transform, object? local)
    {
        if (local is null) return null;
        var text = Convert.ToString(local, CultureInfo.InvariantCulture) ?? "";
        return transform switch
        {
            Year => text.Length >= 4 && int.TryParse(text.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y > 0
                ? y.ToString("0000", CultureInfo.InvariantCulture)
                : null,
            _ => throw new InvalidOperationException($"Unknown column transform '{transform}'.")
        };
    }

    /// <summary>
    /// The local value to store for a wire value, given the local value now (null for a new row). Returns
    /// <paramref name="current"/> itself when it already agrees with the wire value, so nothing is rewritten.
    /// </summary>
    public static object? FromWire(string? transform, string? wire, object? current)
    {
        if (wire is null) return null;
        if (!IsValidWire(transform, JsonValue.Create(wire))) throw new FormatException($"'{wire}' is not a value of transform '{transform}'.");
        return transform switch
        {
            Year => current is not null && ToWire(Year, current) == wire ? current : wire + "-01-01",
            _ => throw new InvalidOperationException($"Unknown column transform '{transform}'.")
        };
    }

    /// <summary>True when a pushed or pulled value has the reduced form: the service refuses anything more (a full date is a patient identifier).</summary>
    public static bool IsValidWire(string? transform, JsonNode? node)
    {
        if (node is null) return true;
        if (node is not JsonValue v || !v.TryGetValue<string>(out var s)) return false;
        return transform switch
        {
            Year => s.Length == 4 && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y > 0,
            _ => false
        };
    }
}
