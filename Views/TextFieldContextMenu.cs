using System;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Lucide.Avalonia;

namespace Olympus_2.Views;

/// <summary>
/// The right-click menu of the text fields inside a screen (item 29): Undo and Redo (when the screen has them), Cut, Copy,
/// Paste and Select All. Attached once to the screen's root; a field with its own context menu keeps it. In an input page cell
/// Paste goes through the page's paste (several cells from a spreadsheet, as Ctrl+V).
/// </summary>
public static class TextFieldContextMenu
{
    /// <summary>The Undo and Redo commands of a screen, for the menu's first two items (null: no such items).</summary>
    public sealed record Commands(ICommand Undo, ICommand Redo);

    /// <summary>Shows the menu on right-click (and the context key) in any text box under <paramref name="root"/>.</summary>
    public static void Attach(Control root, Func<Commands?> commands) =>
        root.AddHandler(Control.ContextRequestedEvent, (_, e) => OnContextRequested(e, commands), RoutingStrategies.Bubble);

    private static void OnContextRequested(ContextRequestedEventArgs e, Func<Commands?> commands)
    {
        if (e.Handled || e.Source is not Visual source) return;
        var box = source.GetSelfAndVisualAncestors().OfType<TextBox>().FirstOrDefault();
        if (box is null || box.ContextFlyout is not null || box.ContextMenu is not null) return;
        Build(box, commands()).ShowAt(box, showAtPointer: true);
        e.Handled = true;
    }

    /// <summary>The menu for <paramref name="box"/>, its items enabled as the box allows now.</summary>
    internal static MenuFlyout Build(TextBox box, Commands? commands)
    {
        var menu = new MenuFlyout();
        if (commands is not null)
        {
            menu.Items.Add(Item("Undo", "Ctrl+Z", LucideIconKind.Undo2, commands.Undo.CanExecute(null), () => commands.Undo.Execute(null)));
            menu.Items.Add(Item("Redo", "Ctrl+Y", LucideIconKind.Redo2, commands.Redo.CanExecute(null), () => commands.Redo.Execute(null)));
            menu.Items.Add(new Separator());
        }
        var editable = !box.IsReadOnly && box.IsEffectivelyEnabled;
        menu.Items.Add(Item("Cut", "Ctrl+X", LucideIconKind.Scissors, editable && box.CanCut, box.Cut));
        menu.Items.Add(Item("Copy", "Ctrl+C", LucideIconKind.Copy, box.CanCopy, box.Copy));
        menu.Items.Add(Item("Paste", "Ctrl+V", LucideIconKind.ClipboardPaste, editable, () => Paste(box)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Select All", "Ctrl+A", LucideIconKind.SquareDashedText, !string.IsNullOrEmpty(box.Text), box.SelectAll));
        return menu;
    }

    private static void Paste(TextBox box)
    {
        if (box.GetVisualAncestors().OfType<InputPageEntryView>().FirstOrDefault() is { } page && page.PasteFromMenu(box)) return;
        box.Paste();
    }

    private static MenuItem Item(string header, string keys, LucideIconKind icon, bool enabled, Action run)
    {
        var glyph = new LucideIcon { Kind = icon };
        glyph.Bind(LucideIcon.SizeProperty, glyph.GetResourceObservable("IconSizeSm"));
        var item = new MenuItem { Header = header, InputGesture = KeyGesture.Parse(keys), Icon = glyph, IsEnabled = enabled };
        item.Click += (_, _) => run();
        return item;
    }
}
