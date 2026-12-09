using System;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace Olympus_2.Controls;

/// <summary>
/// An <see cref="ItemsControl"/> that builds only the rows in view (page lifetime, FND-06 / P3): its items panel is a
/// <see cref="VirtualizingStackPanel"/>, which follows the viewport of the nearest <see cref="ScrollViewer"/> around it, so a
/// list of hundreds of rows inside a page's scroll area costs only the rows on screen. Styled as a plain ItemsControl.
/// Use it for long lists of same-height-ish rows: swap <c>&lt;ItemsControl</c> for <c>&lt;controls:VirtualItemsControl</c>
/// and drop any <c>ItemsPanel</c> that sets a <c>StackPanel</c>. Keep a plain ItemsControl for short lists, wrap panels and
/// grids, and lists whose rows the code looks up by container (a row not in view has none).
/// </summary>
public class VirtualItemsControl : ItemsControl
{
    private static readonly FuncTemplate<Panel?> VirtualPanel = new(() => new VirtualizingStackPanel());

    static VirtualItemsControl()
    {
        ItemsPanelProperty.OverrideDefaultValue<VirtualItemsControl>(VirtualPanel);
    }

    protected override Type StyleKeyOverride => typeof(ItemsControl);
}
