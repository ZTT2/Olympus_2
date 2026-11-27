using System;
using System.Collections.Generic;

namespace Olympus_2.ViewModels;

/// <summary>
/// The stored numbers behind a form's number boxes while their text is untouched (A17-07, A19-09). A box shows its number rounded
/// (three or four decimals); while the box reads exactly the text it was shown with, the number it stands for is the stored one, bit
/// for bit, so opening and saving a record never rewrites it (typing a character and deleting it, or retyping the same text, changes
/// nothing). Any other text stands for itself, parsed as typed. A number from the drawing (<see cref="Sync"/>) replaces the box's number
/// whenever the drawing's value changes, also below the display precision.
/// </summary>
internal sealed class UntouchedNumbers
{
    private readonly Dictionary<string, (double? Value, string? Text)> _shown = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double?> _drawn = new(StringComparer.Ordinal);

    /// <summary>
    /// Keeps <paramref name="value"/> as the number of the box <paramref name="property"/> while it reads <paramref name="text"/>, then
    /// writes <paramref name="text"/> (<paramref name="setText"/>). Kept first, so a handler of the text change already reads it.
    /// </summary>
    public void Show(string property, double? value, string? text, Action<string?> setText)
    {
        _shown[property] = (value, text);
        setText(text);
    }

    /// <summary>
    /// A number from the drawing for the box (the floorplan sync). The first one after the box was loaded is only remembered (the stored
    /// number stays) unless the box reads differently; after that the box takes the drawing's number whenever it changes, bit for bit.
    /// </summary>
    public void Sync(string property, double? value, string? text, string? shown, Action<string?> setText)
    {
        if (!_drawn.TryGetValue(property, out var last))
        {
            _drawn[property] = value;
            if (!string.Equals(text, shown, StringComparison.Ordinal)) Show(property, value, text, setText);
            return;
        }

        if (Same(last, value)) return;
        _drawn[property] = value;
        Show(property, value, text, setText);
    }

    /// <summary>
    /// True while the box <paramref name="property"/> reads the text it was shown with (<paramref name="text"/> is what it reads now);
    /// <paramref name="stored"/> is then the number it was shown for.
    /// </summary>
    public bool IsUntouched(string property, string? text, out double? stored)
    {
        var untouched = _shown.TryGetValue(property, out var shown) && string.Equals(shown.Text, text, StringComparison.Ordinal);
        stored = untouched ? shown.Value : null;
        return untouched;
    }

    /// <summary>The number the box stands for: the stored one while it reads the text it was shown with, else <paramref name="text"/> parsed.</summary>
    public double? Value(string property, string? text, Func<string?, double?> parse) =>
        IsUntouched(property, text, out var stored) ? stored : parse(text);

    private static bool Same(double? a, double? b) =>
        a is { } x ? b is { } y && BitConverter.DoubleToInt64Bits(x) == BitConverter.DoubleToInt64Bits(y) : b is null;
}
