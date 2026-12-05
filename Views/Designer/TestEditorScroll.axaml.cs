using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Olympus_2.Views;

/// <summary>The test editor beside the outline on the Tests and Outline screen: the selected test in one scroll, and its walkthrough.</summary>
public partial class TestEditorScroll : UserControl
{
    /// <summary>Creates the editor.</summary>
    public TestEditorScroll()
    {
        InitializeComponent();
        // The identity, input and calculation panels keep their own scrollers (they are also the Edit Test screen's sub-tabs), and an
        // inner scroller that cannot scroll still stops the request to bring a focused field into view. So the outer scroll follows
        // the focus itself: Tab onto a field below (or above) the visible part scrolls it into view.
        EditorScroll.AddHandler(GotFocusEvent, OnFieldFocused, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private void OnFieldFocused(object? sender, FocusChangedEventArgs e)
    {
        if (e.Source is not Control field || EditorScroll.Content is not Control content) return;
        if (field.TranslatePoint(new Point(0, 0), content) is not { } top) return;
        var viewport = EditorScroll.Viewport.Height;
        var offset = EditorScroll.Offset.Y;
        var height = Math.Min(field.Bounds.Height, viewport);
        if (top.Y < offset) EditorScroll.Offset = EditorScroll.Offset.WithY(top.Y);
        else if (top.Y + height > offset + viewport) EditorScroll.Offset = EditorScroll.Offset.WithY(top.Y + height - viewport);
    }
}
