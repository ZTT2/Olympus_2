using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The View Suite dialog's content: the resolved suite of a unit, read-only.</summary>
public partial class SuiteViewerView : UserControl
{
    /// <summary>Creates the view.</summary>
    public SuiteViewerView()
    {
        InitializeComponent();
    }

    /// <summary>When the dialog is shown, its step images start loading (on the thread pool).</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        (DataContext as SuiteViewerViewModel)?.EnsureImagesLoading();
    }

    /// <summary>When the dialog is taken off the screen, its loaded step images are let go.</summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        (DataContext as SuiteViewerViewModel)?.ReleaseImages();
    }

    /// <summary>Clicking a step image opens it full size in the document viewer.</summary>
    private void OnStepImageTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: WalkthroughStepDisplay step })
        {
            step.OpenImageCommand.Execute(null);
            e.Handled = true;
        }
    }
}
