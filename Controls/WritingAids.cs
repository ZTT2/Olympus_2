using System;
using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Controls;

/// <summary>
/// Q25 and Q61: which text boxes hold prose. Spell check and text shortcuts run only where people write sentences: never in a box that
/// holds a formula, JSON, code, an address, a file pattern or a report token. A box opts out with <c>WritingAids.Off="True"</c> (it applies
/// to everything inside it too); a box is also left alone when its name or its font says it is code.
/// </summary>
public static class WritingAids
{
    public static readonly AttachedProperty<bool> OffProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Off", typeof(WritingAids), inherits: true);

    public static bool GetOff(Control c) => c.GetValue(OffProperty);
    public static void SetOff(Control c, bool value) => c.SetValue(OffProperty, value);

    private static readonly string[] CodeWords = ["formula", "json", "code", "pattern", "token", "script", "expression", "regex", "sql", "address", "url", "path"];
    private static readonly string[] CodeFonts = ["mono", "consolas", "courier", "cascadia", "menlo"];

    /// <summary>True when <paramref name="box"/> is for prose, so the writing aids may work in it.</summary>
    public static bool IsProse(TextBox box)
    {
        if (GetOff(box)) return false;
        var name = box.Name ?? "";
        foreach (var word in CodeWords)
            if (name.Contains(word, StringComparison.OrdinalIgnoreCase)) return false;
        var font = box.FontFamily?.Name ?? "";
        foreach (var word in CodeFonts)
            if (font.Contains(word, StringComparison.OrdinalIgnoreCase)) return false;
        return !box.Classes.Contains("Code") && !box.Classes.Contains("Mono") && !box.Classes.Contains("Formula");
    }
}
