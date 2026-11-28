using System;
using Avalonia.Controls;

namespace Olympus_2.Views.Simulation;

/// <summary>The New Study dialog (see <see cref="ViewModels.Simulation.NewStudyViewModel"/>).</summary>
public partial class NewStudyView : UserControl
{
    public NewStudyView()
    {
        InitializeComponent();
    }

    /// <summary>The dialog closed: the view model disposes its thumbnails.</summary>
    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        (DataContext as IDisposable)?.Dispose();
        base.OnDetachedFromVisualTree(e);
    }
}
