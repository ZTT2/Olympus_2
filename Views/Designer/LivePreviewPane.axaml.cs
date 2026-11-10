using System;
using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>The live preview of the test designer: the test card with sample readings, the other results and the unit attributes.</summary>
public partial class LivePreviewPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public LivePreviewPane()
    {
        InitializeComponent();
        ShowWhenThereIsAPreview();
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ShowWhenThereIsAPreview();
    }

    // Without a view model the pane draws nothing at all, not its headings.
    private void ShowWhenThereIsAPreview()
    {
        if (Content is Control root) root.IsVisible = DataContext is not null;
    }
}
