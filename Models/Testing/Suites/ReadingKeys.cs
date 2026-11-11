using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// The flat keys of <c>TestResult.Inputs</c>: <c>&lt;id&gt;</c> for a single-reading input and <c>&lt;id&gt;#n</c>
/// (1-based reading index) for a multi-reading one; <c>&lt;id&gt;:target</c> is unchanged (Stage B spec §3).
/// </summary>
public static class ReadingKeys
{
    /// <summary>The most readings an open-ended ("n") input takes.</summary>
    public const int MaxOpenReadings = 50;

    /// <summary>The key of reading <paramref name="index"/> (1-based) of a multi-reading input: <c>id#index</c>.</summary>
    public static string Key(string inputId, int index) => inputId + "#" + index.ToString(CultureInfo.InvariantCulture);

    /// <summary>The key of a reading of this input: the plain id for a single-reading input, else <c>id#index</c>.</summary>
    public static string Key(SuiteInput input, int index) => input.IsMultiReading ? Key(input.Id, index) : input.Id;

    /// <summary>The key of the entered target of an input (<c>id:target</c>).</summary>
    public static string TargetKey(string inputId) => TestEvaluator.TargetKey(inputId);

    /// <summary>
    /// Splits a stored key into the input id and the reading index. A plain key gives index 1; a key ending in
    /// <c>#n</c> gives n (at least 1). A target key (<c>id:target</c>) a page key, or an unreadable index gives false.
    /// </summary>
    public static bool TryParse(string? key, out string inputId, out int index)
    {
        inputId = string.Empty;
        index = 0;
        if (string.IsNullOrEmpty(key) || key.Contains(':')) return false;
        if (key[0] == '@') return false;
        var hash = key.IndexOf('#');
        if (hash < 0)
        {
            inputId = key;
            index = 1;
            return true;
        }
        if (hash == 0 || !int.TryParse(key.AsSpan(hash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1)
            return false;
        inputId = key[..hash];
        index = n;
        return true;
    }

    /// <summary>
    /// The readings of one input out of the stored values. A single-reading input gives one slot. A fixed-count input
    /// gives exactly that many slots. An "n" input gives as many slots as the highest index that has a value (a hole
    /// below it stays null; none entered gives an empty list).
    /// </summary>
    public static IReadOnlyList<string?> ReadList(SuiteInput input, IReadOnlyDictionary<string, string?> values)
    {
        if (!input.IsMultiReading)
            return new[] { values.TryGetValue(input.Id, out var single) ? single : null };

        var slots = new List<string?>();
        if (input.FixedReadingCount is { } count)
        {
            for (var i = 1; i <= count; i++) slots.Add(values.TryGetValue(Key(input.Id, i), out var v) ? v : null);
            return slots;
        }

        var highest = 0;
        for (var i = 1; i <= MaxOpenReadings; i++)
            if (values.TryGetValue(Key(input.Id, i), out var v) && !string.IsNullOrWhiteSpace(v)) highest = i;
        for (var i = 1; i <= highest; i++) slots.Add(values.TryGetValue(Key(input.Id, i), out var v) ? v : null);
        return slots;
    }

    /// <summary>A stored reading's text as a number: invariant culture (stored readings are written with a point), so "12,5" is not 12.5. Null when empty or unreadable. Text typed in the dialog is read by <c>TestFormat.TryParse</c>.</summary>
    public static double? ParseNumber(string? text) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;
}
