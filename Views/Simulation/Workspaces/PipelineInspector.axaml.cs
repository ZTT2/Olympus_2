using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Olympus_2.Views.Simulation.Workspaces;

/// <summary>
/// The Pipeline canvas's node inspector (see the markup); arrangement only. Its body is as wide as a Set-up section whose content is
/// <c>InspectorWidth</c> wide (the token plus the section's own inset, both from the theme), so the Default reconstruction's KernelPicker
/// sits whole at InspectorWidth, as the Siemens-kernels addendum sizes it (decode line on at most two lines).
/// </summary>
public partial class PipelineInspector : UserControl
{
    /// <summary>The token of the KernelPicker's width in the inspector (dp).</summary>
    public const string ContentWidthKey = "InspectorWidth";

    /// <summary>The token of a Set-up section's inset around its content (its StackPanel's margin).</summary>
    public const string SectionInsetKey = "InsetRowPadding";

    public PipelineInspector()
    {
        InitializeComponent();
        // The tokens live in the application's theme (Styles/Theme.axaml); the view is not in the tree yet.
        var app = Application.Current;
        if (app?.TryGetResource(ContentWidthKey, app.ActualThemeVariant, out var width) != true || width is not double content) return;
        var inset = app.TryGetResource(SectionInsetKey, app.ActualThemeVariant, out var value) && value is Thickness t ? t.Left + t.Right : 0;
        InspectorBody.Width = content + inset;
    }

    /// <summary>Gives the keyboard focus to the first control of the inspector that takes it (Enter on a node); true when one did.</summary>
    internal bool FocusFirst()
    {
        InspectorScroll.Offset = default;
        var first = InspectorBody.GetVisualDescendants().OfType<InputElement>()
            .FirstOrDefault(c => c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled);
        return first?.Focus(NavigationMethod.Tab) == true;
    }
}
