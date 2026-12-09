using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using ShadUI;

namespace Olympus_2.Views;

/// <summary>
/// An editor view shown in a page's side sheet (Controls/SideSheet.cs) rather than a dialog: the sheet brings the title, Save,
/// Cancel, the frame, the scrolling and the keys, so the editor's card shows only its fields. Used by the Resources editors (RES-03).
/// </summary>
internal static class SheetFrame
{
    /// <summary>Strips the dialog frame from <paramref name="frame"/>, the card that holds <paramref name="view"/>'s fields.</summary>
    public static void Use(UserControl view, Card frame)
    {
        frame.Header = null;
        frame.Footer = null;
        frame.Width = double.NaN;
        frame.MaxWidth = double.PositiveInfinity;
        frame.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        frame.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        frame.BorderThickness = new Thickness(0);
        frame.Padding = new Thickness(0);
        frame.Background = Brushes.Transparent;
        foreach (var body in view.GetLogicalDescendants().OfType<ScrollViewer>().Where(s => s.Classes.Contains("DialogBody")))
            body.MaxHeight = double.PositiveInfinity;
        Olympus_2.Controls.DialogKeys.SetSaveCommand(view, null);
        Olympus_2.Controls.DialogKeys.SetCancelCommand(view, null);
    }
}
