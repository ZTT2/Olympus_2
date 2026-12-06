using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Olympus_2.Models.Reporting;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>The block canvas's gestures: selection by click, drag and drop of cards and palette entries, and the keyboard.</summary>
public partial class BlockCanvas
{
    /// <summary>The left press on a card, kept until the pointer moves past the drag threshold (or is released).</summary>
    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private string? _pressBlockId;

    // ------------------------------------------------------------------ drop logic (testable)

    /// <summary>
    /// Where a block dropped at <paramref name="position"/> (in the canvas's coordinates) would land: the innermost list under the
    /// point (a column of a columns block before its region) and the place in it, before the first card whose middle is below the
    /// point. The position counts the cards as drawn, the dragged card included. Null when the point is over no region.
    /// </summary>
    public BlockTarget? DropTargetAt(Point position) => FindDrop(position) is { } found ? found.Target : null;

    /// <summary>
    /// Drops <paramref name="item"/> at <paramref name="position"/> (in the canvas's coordinates): moves the dragged block there
    /// (<see cref="LayoutEditor.Move"/>) or inserts the palette entry (<see cref="BlockPresets.Insert"/>), applies the edit to the host
    /// and selects the block. Returns false when nothing changed: read-only, no target, or the edit was refused (then
    /// <see cref="EditRefused"/> is raised with the problem).
    /// </summary>
    public bool Drop(BlockDragItem item, Point position)
    {
        if (item is null || Host is not { CanEdit: true } host || DropTargetAt(position) is not { } target) return false;

        LayoutEdit edit;
        if (!string.IsNullOrEmpty(item.BlockId))
        {
            var id = item.BlockId;
            // The target counts the dragged block still in place; LayoutEditor.Move counts the list without it.
            if (BlockTargets.Locate(host.Layout, id) is { } from && SameList(from, target))
            {
                if (from.Index == target.Position || from.Index + 1 == target.Position) return false;   // dropped where it already is
                if (from.Index < target.Position) target = target with { Position = target.Position - 1 };
            }

            edit = LayoutEditor.Move(host.Layout, id, target);
        }
        else if (!string.IsNullOrEmpty(item.PaletteEntry))
        {
            edit = BlockPresets.Insert(host.Layout, item.PaletteEntry, target);
        }
        else
        {
            return false;
        }

        return ApplyEdit(host, edit, edit.BlockId);
    }

    private static bool SameList(BlockLocation at, BlockTarget target) =>
        at.Region == target.Region && at.ParentColumnsId == target.ParentColumnsId && (at.ParentColumnsId is null || at.Column == target.Column);

    private sealed record DropFound(BlockTarget Target, DropList List);

    private DropFound? FindDrop(Point position)
    {
        DropList? best = null;
        foreach (var list in _dropLists)
        {
            if (!BoundsIn(list.Container, out var rect) || !rect.Contains(position)) continue;
            if (best is null || list.Depth > best.Depth) best = list;
        }

        if (best is null) return null;
        var place = 0;
        foreach (var (_, card) in best.Cards)
        {
            if (!BoundsIn(card, out var r) || position.Y < r.Center.Y) break;
            place++;
        }

        if (best.EndsWithBreak && best.Cards.Count > 0) place = Math.Min(place, best.Cards.Count - 1);   // below a sheet's Page Break still means before it
        return new DropFound(new BlockTarget(best.Region, best.ParentColumnsId, best.Column, best.Offset + place), best);
    }

    /// <summary>The control's bounds in the canvas's coordinates; false when it is not laid out under the canvas.</summary>
    private bool BoundsIn(Control control, out Rect rect)
    {
        rect = default;
        if (!control.IsEffectivelyVisible) return false;
        // The sheets are scaled, so the control's size is mapped through its transform to the canvas.
        if (control.TransformToVisual(this) is not { } matrix) return false;
        rect = new Rect(default, control.Bounds.Size).TransformToAABB(matrix);
        return true;
    }

    private bool ApplyEdit(ILayoutHost host, LayoutEdit edit, string? select)
    {
        if (!edit.Ok)
        {
            EditRefused?.Invoke(edit.Problem!);
            return false;
        }

        if (!host.Apply(edit)) return false;
        if (select is not null) host.SelectedBlockId = select;
        return true;
    }

    // ------------------------------------------------------------------ drop indicator

    private void ShowDropLine(DropFound found)
    {
        if (!BoundsIn(found.List.Container, out var area)) return;
        var cards = found.List.Cards;
        var gap = Math.Max(1, _dropLine.Height);
        double y;
        if (cards.Count == 0) y = area.Center.Y;
        else if (found.Target.Position - found.List.Offset is var index && index < cards.Count && BoundsIn(cards[index].Card, out var next)) y = next.Top - gap;
        else if (BoundsIn(cards[^1].Card, out var last)) y = last.Bottom + gap / 2;
        else y = area.Bottom;

        var origin = _overlay.TranslatePoint(default, this) ?? default;
        Canvas.SetLeft(_dropLine, area.Left - origin.X);
        Canvas.SetTop(_dropLine, y - origin.Y - _dropLine.Height / 2);
        _dropLine.Width = Math.Max(0, area.Width);
        _dropLine.IsVisible = true;
    }

    private void HideDropLine()
    {
        if (_dropLine is not null) _dropLine.IsVisible = false;
        if (_overlay is not null) HideGhost();
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var item = BlockDrag.TryGet(e.DataTransfer);
        if (item is null || !CanEdit || FindDrop(e.GetPosition(this)) is not { } found)
        {
            HideDropLine();
            e.DragEffects = DragDropEffects.None;
            return;
        }

        e.DragEffects = item.BlockId is not null ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;
        ShowDropLine(found);
        if (_paper) ShowGhost(found, item);
    }

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        HideDropLine();
        _ghostFor = null;
    }

    private void OnDropEvent(object? sender, DragEventArgs e)
    {
        HideDropLine();
        EndGhost();
        if (BlockDrag.TryGet(e.DataTransfer) is not { } item) return;
        e.Handled = true;
        Drop(item, e.GetPosition(this));
    }

    // ------------------------------------------------------------------ pointer

    /// <summary>The innermost card under a pointer event's source, or null over empty canvas.</summary>
    private static Border? CardOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(CardClass));

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        ClearPress();
        if (FromEditor(e.Source)) return;
        if (_editor is not null) EndInlineEdit(commit: true);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((e.Source as Visual)?.FindAncestorOfType<ScrollBar>(includeSelf: true) is not null) return;
        if ((e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null) return;   // Add Page
        Focus();
        if (Host is not { } host) return;

        var card = CardOf(e.Source);
        var id = card?.Tag as string;
        host.SelectedBlockId = id;
        if (id is null || !host.CanEdit) return;
        _press = e;
        _pressAt = e.GetPosition(this);
        _pressBlockId = id;
    }

    /// <inheritdoc />
    protected override async void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_press is not { } press || _pressBlockId is not { } id) return;
        if (!DragThreshold.Exceeded(_pressAt, e.GetPosition(this))) return;
        ClearPress();
        await DragStart.RunAsync(press, BlockDrag.Create(new BlockDragItem(null, id)), DragDropEffects.Move, () => { HideDropLine(); EndGhost(); });
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        ClearPress();
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        ClearPress();
    }

    private void ClearPress()
    {
        _press = null;
        _pressBlockId = null;
    }

    // ------------------------------------------------------------------ keyboard

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Host is not { } host || FromEditor(e.Source)) return;
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && host.SelectedBlockId is { } id && BeginInlineEdit(id))
        {
            e.Handled = true;
            return;
        }
        e.Handled = HandleKey(host, e.Key, e.KeyModifiers);
    }

    /// <summary>
    /// Delete removes the selected block, Alt+Up / Alt+Down move it one place among its siblings, Ctrl+D duplicates it (edits only
    /// when the host can edit); plain Up / Down select the previous / next card in reading order. True when the key was used.
    /// </summary>
    private bool HandleKey(ILayoutHost host, Key key, KeyModifiers modifiers)
    {
        var selected = host.SelectedBlockId;
        var command = modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta);
        var alt = modifiers.HasFlag(KeyModifiers.Alt);

        if (modifiers == KeyModifiers.None && key is Key.Up or Key.Down)
            return SelectNeighbour(host, key == Key.Down ? 1 : -1);

        if (!host.CanEdit || string.IsNullOrEmpty(selected)) return false;
        var layout = host.Layout;

        if (key == Key.Delete && modifiers == KeyModifiers.None)
        {
            var at = BlockTargets.Locate(layout, selected);
            if (at is null) return false;
            var next = SiblingId(layout, at, at.Index + 1) ?? SiblingId(layout, at, at.Index - 1);
            var edit = LayoutEditor.Remove(layout, selected);
            if (ApplyEdit(host, edit, null)) host.SelectedBlockId = next;
            return true;
        }

        if (alt && !command && key is Key.Up or Key.Down)
        {
            if (BlockTargets.Step(layout, selected, key == Key.Down ? 1 : -1) is { } target)
                ApplyEdit(host, LayoutEditor.Move(layout, selected, target), selected);
            return true;
        }

        if (command && !alt && key == Key.D)
        {
            var edit = LayoutEditor.Duplicate(layout, selected);
            ApplyEdit(host, edit, edit.BlockId);
            return true;
        }

        return false;
    }

    private bool SelectNeighbour(ILayoutHost host, int step)
    {
        if (_cardIds.Count == 0) return false;
        var index = host.SelectedBlockId is { } id ? _cardIds.IndexOf(id) : -1;
        var next = index < 0 ? (step > 0 ? 0 : _cardIds.Count - 1) : Math.Clamp(index + step, 0, _cardIds.Count - 1);
        host.SelectedBlockId = _cardIds[next];
        return true;
    }

    /// <summary>The id of the block at <paramref name="index"/> in the same list as <paramref name="at"/>, or null.</summary>
    private static string? SiblingId(ReportLayout layout, BlockLocation at, int index)
    {
        var list = at.Region switch
        {
            BlockTarget.Header => layout.Header,
            BlockTarget.Footer => layout.Footer,
            _ => layout.Body,
        };
        if (at.ParentColumnsId is { } parentId)
        {
            var parent = layout.Header.Concat(layout.Body).Concat(layout.Footer).SelectMany(Subtree)
                .FirstOrDefault(b => string.Equals(b.Id, parentId, StringComparison.Ordinal));
            if (parent?.Children is not { } columns || at.Column >= columns.Count) return null;
            list = columns[at.Column];
        }

        return index >= 0 && index < list.Count ? list[index].Id : null;
    }

    private static System.Collections.Generic.IEnumerable<ReportBlock> Subtree(ReportBlock block)
    {
        yield return block;
        if (block.Children is null) yield break;
        foreach (var column in block.Children)
            foreach (var child in column)
                foreach (var inner in Subtree(child))
                    yield return inner;
    }
}
