using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>
/// EQM-07: the testing screen builds only what is on screen. The Walkthrough and Summary lists build only their rows in view
/// (<see cref="VirtualItemsControl"/>); the Tests tab already shows one section at a time and keeps a plain list, because
/// Enter-to-next-reading finds the next reading's box among the built cards and the cards share their column widths.
/// </summary>
public class TestingScreenVirtualisationTests
{
    [AvaloniaFact]
    public void The_walkthrough_and_summary_lists_build_only_the_rows_in_view()
    {
        var view = new TestSessionEditorView();

        Assert.IsType<VirtualItemsControl>(view.FindControl<ItemsControl>("WalkthroughList"));
        Assert.IsNotType<VirtualItemsControl>(view.FindControl<ItemsControl>("TestsList"));
        Assert.Equal(2, view.GetLogicalDescendantsOfType<VirtualItemsControl>().Count());
    }
}

internal static class LogicalTreeHelpers
{
    public static IEnumerable<T> GetLogicalDescendantsOfType<T>(this Avalonia.LogicalTree.ILogical root) =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(root).OfType<T>();
}
