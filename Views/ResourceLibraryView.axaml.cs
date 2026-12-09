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

    /// <summary>"On this page": opens the model tab of that name (RES-10), or scrolls the reading view to the section heading.</summary>
    private void OnOutlineClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Content: string heading }) return;
        if (ViewModels.ResourceArticleViewModel.TabIndexOf(heading) is var index and >= 0 &&
            ModelTabs.DataContext is ViewModels.ModalityResourcesViewModel tab)
        {
            tab.DetailsTabIndex = index;
            ModelTabs.BringIntoView();
            return;
        }
        var target = ArticleScroller.GetVisualDescendants().OfType<TextBlock>()
            .FirstOrDefault(t => t.Classes.Contains("GroupLabel") && t.IsEffectivelyVisible &&
                                 string.Equals(t.Text, heading, StringComparison.OrdinalIgnoreCase));
        target?.BringIntoView();
    }
}
