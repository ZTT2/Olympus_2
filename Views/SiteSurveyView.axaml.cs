using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>The survey: a full-window dialog (<see cref="WindowFill"/>) with the visit's units on the left and the current unit's testing dialog in place.</summary>
public partial class SiteSurveyView : UserControl
{
    private readonly WindowFill _fill;

    public SiteSurveyView()
    {
        InitializeComponent();
        _fill = new WindowFill(this, SurveyCard);
        // Photos dropped on the visit open Sort Photos (Q19); other files go on to the page.
        PhotoDrop.Attach(this, () => DataContext is Olympus_2.ViewModels.SiteSurveyViewModel { CanEdit: true, IsChoosing: false },
            paths => (DataContext as Olympus_2.ViewModels.SiteSurveyViewModel)?.OpenSortPhotos(paths));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is Olympus_2.ViewModels.SiteSurveyViewModel { IsEmbedded: true })
        {
            // Inside a page (the Site Workspace, SWS-04): the card fills the page's area instead of the window.
            SurveyCard.Width = double.NaN;
            SurveyCard.Height = double.NaN;
            SurveyCard.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            SurveyCard.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
            return;
        }

        _fill.Attach();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _fill.Detach();
    }
}
