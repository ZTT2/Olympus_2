using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Olympus_2.Controls;

/// <summary>
/// The Pipeline canvas's stage graph (step 6.12c, plan §3.10): its nodes are a focusable list in graph order, left to right; one is
/// always selected. The arrows move along the edges (Left and Up back, Right and Down on), Home and End go to the first and last node,
/// and Enter or a double-click asks for the selected node's inspector (<see cref="NodeActivated"/>). The look is the
/// <c>ListBox.BoardCards</c> style (each node a <c>Border.BoardCard</c>) with the class <c>StageGraph</c>; the item template, the
/// edges and each node's accessible name come from the view that places it.
/// </summary>
public sealed class StageGraph : ListBox
{
    public StageGraph()
    {
        Classes.Add("BoardCards");
        Classes.Add("StageGraph");
        SelectionMode = SelectionMode.Single | SelectionMode.AlwaysSelected;
        AddHandler(DoubleTappedEvent, (_, e) =>
        {
            NodeActivated?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }, RoutingStrategies.Bubble);
    }

    /// <summary>Uses the ListBox template; the classes carry the look.</summary>
    protected override Type StyleKeyOverride => typeof(ListBox);

    /// <summary>Enter or a double-click on a node: the view shows the node's inspector and moves the focus into it.</summary>
    public event EventHandler? NodeActivated;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!e.Handled && e.KeyModifiers == KeyModifiers.None && ItemCount > 0)
        {
            var target = e.Key switch
            {
                Key.Left or Key.Up => SelectedIndex - 1,
                Key.Right or Key.Down => SelectedIndex + 1,
                Key.Home => 0,
                Key.End => ItemCount - 1,
                _ => (int?)null,
            };
            if (target is { } index)
            {
                MoveTo(Math.Clamp(index, 0, ItemCount - 1));
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                NodeActivated?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            }
        }
        base.OnKeyDown(e);
    }

    /// <summary>Selects the node at <paramref name="index"/> and gives it the keyboard focus.</summary>
    public void MoveTo(int index)
    {
        if (index < 0 || index >= ItemCount) return;
        SelectedIndex = index;
        ScrollIntoView(index);
        ContainerFromIndex(index)?.Focus(NavigationMethod.Directional);
    }
}
