using Avalonia.Headless.XUnit;
using Avalonia.Input;

namespace Olympus_2.Tests.ReportDesigner;

/// <summary>The Report Templates page's other shortcut gestures: Ctrl+Shift+Z redoes, and other modifier combinations run nothing.</summary>
public sealed partial class ReportDesignerTests
{
    [AvaloniaFact]
    public void Ctrl_Shift_Z_redoes_and_is_handled_even_with_nothing_to_redo()
    {
        NewDraft();
        var page = OpenPage("Custom");
        var (_, view) = Show(page);
        var designer = page.Designer!;
        designer.Draft.Apply(TextEdit(designer.Draft.Layout, "Typed"));
        Assert.True(Press(view, Key.Z, KeyModifiers.Control).Handled);
        Assert.Equal("Hello", TextOf(designer.Draft.Layout));

        Assert.True(Press(view, Key.Z, KeyModifiers.Control | KeyModifiers.Shift).Handled);
        Assert.Equal("Typed", TextOf(designer.Draft.Layout));
        Assert.True(Press(view, Key.Z, KeyModifiers.Control | KeyModifiers.Shift).Handled);
        Assert.Equal("Typed", TextOf(designer.Draft.Layout));
    }

    [AvaloniaFact]
    public void Other_modifier_combinations_run_no_shortcut()
    {
        NewDraft();
        var page = OpenPage("Custom");
        var (_, view) = Show(page);
        var designer = page.Designer!;
        designer.Draft.Apply(TextEdit(designer.Draft.Layout, "Typed"));

        foreach (var (key, modifiers) in new[]
                 {
                     (Key.Z, KeyModifiers.Control | KeyModifiers.Alt), (Key.S, KeyModifiers.Control | KeyModifiers.Shift),
                     (Key.Y, KeyModifiers.Control | KeyModifiers.Shift), (Key.P, KeyModifiers.Control | KeyModifiers.Shift),
                     (Key.S, KeyModifiers.None), (Key.Z, KeyModifiers.Shift)
                 })
            Assert.False(Press(view, key, modifiers).Handled, $"{modifiers}+{key} was handled");

        Assert.Equal("Typed", TextOf(designer.Draft.Layout));
        Assert.NotEqual("Saved", designer.SaveStatus);
    }
}
