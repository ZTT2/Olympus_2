using Avalonia.Controls;
using Avalonia.Interactivity;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The DICOM Viewer's side panel: the Measurements, Profile and Header tabs for the active pane. It takes the page's
/// data context; the selected tab is kept on the view model so the panel can be moved without losing its place.
/// </summary>
public partial class ViewerSidePanelView : UserControl
{
    public ViewerSidePanelView() => InitializeComponent();

    /// <summary>
    /// A measurement's Send button: a measurement with one value (a distance's length, an angle) sends it; one with several
    /// (an ROI's mean, SD, area, min and max) opens a menu of them, as the image's Send to reading submenu does.
    /// </summary>
    private void OnSendToReadingClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not Annotation annotation || DataContext is not DicomViewerViewModel viewer) return;
        if (annotation.Values.Count == 1)
        {
            viewer.SendAnnotationToReadingCommand.Execute(annotation);
            return;
        }
        var menu = new MenuFlyout { ItemsSource = DicomImageCanvas.MenuItems(this, ViewerContextMenu.SendChoices(viewer, viewer.ActivePane, annotation)) };
        menu.ShowAt(button);
    }
}
