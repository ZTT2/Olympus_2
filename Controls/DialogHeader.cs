using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using ShadUI;

namespace Olympus_2.Controls;

/// <summary>
/// The header of a dialog: its title, a one-line lead under it, the "* required" legend when the dialog marks
/// fields with *, and a Close button (an X with the tooltip "Close") that runs <see cref="CloseCommand" />, the
/// same command as the footer's Cancel or Close button. See <see cref="DialogFooter" /> for the whole anatomy. The
/// look is the <c>controls|DialogHeader</c> template in <c>Styles/Controls.axaml</c>.
/// While a header is shown, its <see cref="DialogHost" /> gets the class <c>HasDialogHeader</c>, which hides and
/// disables ShadUI's own close button (it would be a second X, and its Escape hot key would close the dialog
/// around the dialog's own Cancel command).
/// </summary>
public class DialogHeader : TemplatedControl
{
    /// <summary>The class given to the dialog host while it shows a dialog with a <see cref="DialogHeader" />.</summary>
    public const string HostClass = "HasDialogHeader";

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<DialogHeader, string?>(nameof(Title));

    public static readonly StyledProperty<string?> LeadProperty =
        AvaloniaProperty.Register<DialogHeader, string?>(nameof(Lead));

    public static readonly StyledProperty<ICommand?> CloseCommandProperty =
        AvaloniaProperty.Register<DialogHeader, ICommand?>(nameof(CloseCommand));

    public static readonly StyledProperty<bool> ShowRequiredLegendProperty =
        AvaloniaProperty.Register<DialogHeader, bool>(nameof(ShowRequiredLegend));

    private DialogHost? _host;

    /// <summary>The dialog's title, e.g. "Edit QC Check".</summary>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>One sentence under the title: what the dialog is for. Hidden when empty.</summary>
    public string? Lead
    {
        get => GetValue(LeadProperty);
        set => SetValue(LeadProperty, value);
    }

    /// <summary>What the Close button runs: the dialog's Cancel (editor) or Close (viewer) command.</summary>
    public ICommand? CloseCommand
    {
        get => GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }

    /// <summary>Shows "* required" under the lead; set it when the dialog marks fields with *.</summary>
    public bool ShowRequiredLegend
    {
        get => GetValue(ShowRequiredLegendProperty);
        set => SetValue(ShowRequiredLegendProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _host = this.FindAncestorOfType<DialogHost>();
        if (_host is not null && !_host.Classes.Contains(HostClass)) _host.Classes.Add(HostClass);
        SetHostCloseButton(hidden: true);
    }

    /// <summary>
    /// Hides and disables ShadUI's own close button while this header is shown, and gives it back afterwards. Its
    /// visibility is a template binding, which a style cannot override, so a local value is set on the button itself
    /// (and cleared again, which gives the template binding back).
    /// </summary>
    private void SetHostCloseButton(bool hidden)
    {
        var button = _host?.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.Name == "PART_CloseButton" && ReferenceEquals(b.TemplatedParent, _host));
        if (button is null) return;
        if (hidden)
        {
            button.SetValue(IsVisibleProperty, false);
            button.SetValue(IsEnabledProperty, false);
        }
        else
        {
            button.ClearValue(IsVisibleProperty);
            button.ClearValue(IsEnabledProperty);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        SetHostCloseButton(hidden: false);
        _host?.Classes.Remove(HostClass);
        _host = null;
    }
}
