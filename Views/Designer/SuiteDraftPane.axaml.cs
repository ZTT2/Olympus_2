using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Tests and Outline screen: the Arrange Outline tab (the outline, then the Editor, Graph or Code view; in the Editor view the
/// test editor and the Preview pane) and the Find Tests tab. While the Preview pane is open the outline gives up width (one share
/// instead of two), so the editor between them stays wide enough to edit in.
/// </summary>
public partial class SuiteDraftPane : UserControl
{
    private TestSuitesViewModel? _page;

    /// <summary>Creates the editor pane.</summary>
    public SuiteDraftPane()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(this.FindAncestorOfType<TestSuitesView>()?.DataContext as TestSuitesViewModel);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Watch(null);
    }

    private void Watch(TestSuitesViewModel? page)
    {
        if (_page is not null) _page.PropertyChanged -= OnPageChanged;
        _page = page;
        if (_page is not null) _page.PropertyChanged += OnPageChanged;
        FitOutline();
    }

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TestSuitesViewModel.IsPreviewPaneOpen) or nameof(TestSuitesViewModel.DesignerView)) FitOutline();
    }

    private void FitOutline()
    {
        var narrow = _page is { IsPreviewPaneOpen: true, DesignerView: DesignerView.Editor };
        ArrangeGrid.ColumnDefinitions[0].Width = new GridLength(narrow ? 1 : 2, GridUnitType.Star);
    }
}
