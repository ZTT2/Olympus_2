using System.Runtime.CompilerServices;
using System.Threading;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using ShadUI;

namespace Olympus_2.Services;

/// <summary>
///     Gives controls an accessible name (<see cref="AutomationProperties.NameProperty" />) from what the screen already
///     shows, so a screen reader never announces an unnamed button or box:
///     <list type="bullet">
///         <item>a button without text content (an icon button) is named by its tooltip, when the tooltip is text;</item>
///         <item>any templated control with ShadUI's <c>ControlAssist.Label</c> is named by that label;</item>
///         <item>a text box, combo box, numeric box, auto-complete box or date picker without a label is named by its
///         placeholder text.</item>
///     </list>
///     A name set in XAML or code always wins and is never overwritten: only a name this class wrote itself is
///     updated (when the tooltip, label or placeholder changes) or cleared. A button whose content is text (a string or a
///     TextBlock) keeps no derived name, because Avalonia already names it by that text.
///     Call <see cref="Register" /> once at start-up, before any view is loaded.
/// </summary>
public static class AccessibleNames
{
    // The last name this class wrote on each control; a name that differs from it was set by someone else.
    private static readonly ConditionalWeakTable<Control, string> Derived = new();

    private static int _registered;

    // True while this class writes a name, so the name handler can tell its own writes from explicit ones.
    private static bool _writing;

    /// <summary>Installs the class handlers; safe to call more than once.</summary>
    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1) return;

        ToolTip.TipProperty.Changed.AddClassHandler<Button>((button, _) => Update(button));
        ContentControl.ContentProperty.Changed.AddClassHandler<Button>((button, _) => Update(button));
        ControlAssist.LabelProperty.Changed.AddClassHandler<TemplatedControl>((control, _) => Update(control));
        // ComboBox, NumericUpDown, AutoCompleteBox and CalendarDatePicker share this property (AddOwner).
        TextBox.PlaceholderTextProperty.Changed.AddClassHandler<TemplatedControl>((control, _) => Update(control));
        AutomationProperties.NameProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            // Someone else set the name: from now on it is explicit, so forget the derived one.
            if (!_writing) Derived.Remove(control);
        });
    }

    /// <summary>The name the control's visible text gives it, or null when it has none.</summary>
    public static string? NameFor(Control control)
    {
        if (control is TemplatedControl templated && Text(templated.GetValue(ControlAssist.LabelProperty)) is { } label)
            return label;

        if (control is TextBox or ComboBox or NumericUpDown or AutoCompleteBox or CalendarDatePicker
            && Text(control.GetValue(TextBox.PlaceholderTextProperty)) is { } placeholder)
            return placeholder;

        if (control is Button button && button.Content is not (string or TextBlock) && Text(ToolTip.GetTip(button) as string) is { } tip)
            return tip;

        return null;
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void Update(Control control)
    {
        var current = AutomationProperties.GetName(control);
        var hasDerived = Derived.TryGetValue(control, out var derived);
        if (!string.IsNullOrEmpty(current) && !(hasDerived && current == derived)) return; // explicit name: leave it

        var name = NameFor(control);
        _writing = true;
        try
        {
            if (name is null)
            {
                // Set to null rather than cleared: a name binding on the control (still empty) must stay attached.
                if (hasDerived) AutomationProperties.SetName(control, null);
                Derived.Remove(control);
            }
            else
            {
                AutomationProperties.SetName(control, name);
                Derived.AddOrUpdate(control, name);
            }
        }
        finally
        {
            _writing = false;
        }
    }
}
