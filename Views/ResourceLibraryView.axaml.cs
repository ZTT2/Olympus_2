using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Olympus_2.Views;

/// <summary>The Resources page's Library view (DataContext: the page's <c>ResourceViewModel</c>).</summary>
public partial class ResourceLibraryView : UserControl
{
    public ResourceLibraryView()
    {
        InitializeComponent();
    }

    /// <summary>"On this page": scrolls the reading view to the section heading with that name.</summary>
    private void OnOutlineClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Content: string heading }) return;
        var target = ArticleScroller.GetVisualDescendants().OfType<TextBlock>()
            .FirstOrDefault(t => t.Classes.Contains("GroupLabel") && t.IsEffectivelyVisible &&
                                 string.Equals(t.Text, heading, StringComparison.OrdinalIgnoreCase));
        target?.BringIntoView();
    }
}
