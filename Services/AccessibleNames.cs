using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using ShadUI;

namespace Olympus_2.Services;

/// <summary>
///     Gives controls an accessible name (<see cref="AutomationProperties.NameProperty" />) from what the screen already
///     shows, so a screen reader never announces an unnamed button or box:
///     <list type="bullet">
///         <item>a button without text content (an icon button) is named by its tooltip, when the tooltip is text;</item>
///         <item>any templated control with ShadUI's <c>ControlAssist.Label</c> is named by that label;</item>
///         <item>a text box, combo box, numeric box, auto-complete box or date picker without a label is named by the
///         visible field label next to it (a <c>TextBlock</c> with class <c>FieldLabel</c>, see <see cref="FieldLabelFor" />),
///         or else by its placeholder text.</item>
///     </list>
///     A name set in XAML or code always wins and is never overwritten: only a name this class wrote itself is
///     updated (when the tooltip, label, field label or placeholder changes, or when the input is loaded) or cleared. A
///     button whose content is text (a string or a TextBlock) keeps no derived name, because Avalonia already names it by
///     that text.
///     Call <see cref="Register" /> once at start-up, before any view is loaded.
/// </summary>
public static class AccessibleNames
{
    private const string FieldLabelClass = "FieldLabel";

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
        // The field label and the input are siblings created at different times, so an input looks for its label
        // once it is in the tree (Loaded is raised for every control attached to a visual tree).
        Control.LoadedEvent.AddClassHandler<TemplatedControl>((control, _) =>
        {
            if (IsInput(control)) Update(control);
        });
        // A bound field label can change its text later: re-name the inputs next to it.
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((label, _) =>
        {
            if (label.Classes.Contains(FieldLabelClass)) UpdateInputsNear(label);
        });
        AutomationProperties.NameProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            // Someone else set the name: from now on it is explicit, so forget the derived one.
            if (!_writing) Derived.Remove(control);
        });
    }

    /// <summary>
    ///     Re-derives the name of every input and button under <paramref name="root" /> (logical tree). The class
    ///     handlers do this by themselves for controls in a window; this is for trees that are never shown.
    /// </summary>
    public static void Refresh(Control root)
    {
        foreach (var control in root.GetLogicalDescendants().OfType<Control>().ToList())
            if (IsInput(control) || control is Button)
                Update(control);
    }

    /// <summary>The name the control's visible text gives it, or null when it has none.</summary>
    public static string? NameFor(Control control)
    {
        if (control is TemplatedControl templated && Text(templated.GetValue(ControlAssist.LabelProperty)) is { } label)
            return label;

        if (IsInput(control))
        {
            if (FieldLabelFor(control) is { } fieldLabel) return LabelText(fieldLabel.Text);
            if (Text(control.GetValue(TextBox.PlaceholderTextProperty)) is { } placeholder) return placeholder;
        }

        if (control is Button button && button.Content is not (string or TextBlock) && Text(ToolTip.GetTip(button) as string) is { } tip)
            return tip;

        return null;
    }

    /// <summary>
    ///     The visible field label of an input: a <c>TextBlock</c> with class <c>FieldLabel</c> and text, in the same
    ///     panel (logical tree) as the input,
    ///     <list type="bullet">
    ///         <item>in a Grid: the nearest one to its left in the same row, or else the nearest one above it in the same
    ///         column, with no other field between them;</item>
    ///         <item>in any other panel: the nearest one before it, with no other field between them.</item>
    ///     </list>
    ///     When the input is the only field in its parent (a Border, or a panel holding the input and its buttons), the
    ///     rule is applied one level up, to that parent. Returns null when there is no such label.
    /// </summary>
    public static TextBlock? FieldLabelFor(Control input)
    {
        if (input.TemplatedParent is not null || input.Parent is not Control parent) return null;

        if (parent is Panel panel && LabelIn(panel, input) is { } label) return label;
        if (!IsWrapperOf(parent, input) || parent.TemplatedParent is not null) return null;
        return parent.Parent is Panel outer ? LabelIn(outer, parent) : null;
    }

    private static bool IsInput(Control control) =>
        control is TextBox or ComboBox or NumericUpDown or AutoCompleteBox or CalendarDatePicker;

    // A control that takes a label of its own, so a label before it is not the next input's.
    private static bool IsField(Control control) =>
        IsInput(control) || control is ToggleButton or Slider or DatePicker or TimePicker;

    // A field, or a wrapper with a field as a direct child (one level only, to keep the search cheap).
    private static bool HoldsField(Control control) =>
        IsField(control) || (control is not TextBlock && control.GetLogicalChildren().OfType<Control>().Any(IsField));

    private static bool IsFieldLabel(Control control, out TextBlock label)
    {
        label = (control as TextBlock)!;
        // A label whose text is made of inlines (no Text) is skipped.
        return control is TextBlock textBlock && textBlock.Classes.Contains(FieldLabelClass) && LabelText(textBlock.Text) is not null;
    }

    // True when the input is the only thing in its parent that a label could be meant for.
    private static bool IsWrapperOf(Control parent, Control input)
    {
        if (parent is UserControl or TopLevel) return false;
        if (parent is Panel panel)
            return !panel.Children.Any(c => c is TextBlock t && t.Classes.Contains(FieldLabelClass))
                   && panel.Children.Count(c => c != input && HoldsField(c)) == 0;
        return parent.GetLogicalChildren().OfType<Control>().Count() == 1;
    }

    private static TextBlock? LabelIn(Panel panel, Control target)
    {
        var children = panel.Children;
        if (panel is not Grid)
        {
            for (var i = children.IndexOf(target) - 1; i >= 0; i--)
            {
                if (IsFieldLabel(children[i], out var label)) return label;
                if (HoldsField(children[i])) return null;
            }

            return null;
        }

        int row = Grid.GetRow(target), column = Grid.GetColumn(target);
        return NearestInGrid(children, target, c => Grid.GetRow(c) == row, Grid.GetColumn, column)
               ?? NearestInGrid(children, target, c => Grid.GetColumn(c) == column, Grid.GetRow, row);
    }

    // Among the cells on the same line as the target and before it, the nearest label or field; the label if it is one.
    private static TextBlock? NearestInGrid(IEnumerable<Control> children, Control target, System.Func<Control, bool> sameLine,
        System.Func<Control, int> position, int targetPosition)
    {
        TextBlock? best = null;
        var bestPosition = -1;
        var bestIsLabel = false;
        foreach (var child in children)
        {
            if (child == target || !sameLine(child)) continue;
            var at = position(child);
            if (at >= targetPosition) continue;
            var isLabel = IsFieldLabel(child, out var label);
            if (!isLabel && !HoldsField(child)) continue;
            // Nearest wins; in a tie a field beats a label, so a label is never shared by two fields.
            if (at > bestPosition || (at == bestPosition && !isLabel))
            {
                bestPosition = at;
                bestIsLabel = isLabel;
                best = isLabel ? label : null;
            }
        }

        return bestIsLabel ? best : null;
    }

    // Re-names the inputs a field label could be labelling: its siblings and the inputs wrapped in them.
    private static void UpdateInputsNear(TextBlock label)
    {
        if (label.Parent is not Panel panel) return;
        foreach (var child in panel.Children.ToList())
        {
            if (IsInput(child))
                Update(child);
            else if (child is not TextBlock)
                foreach (var inner in child.GetLogicalChildren().OfType<Control>().Where(IsInput).ToList())
                    Update(inner);
        }
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // A field label's text without the trailing "*" (required) or ":".
    private static string? LabelText(string? value)
    {
        var text = Text(value);
        while (text is not null && (text.EndsWith('*') || text.EndsWith(':')))
            text = Text(text[..^1]);
        return text;
    }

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
