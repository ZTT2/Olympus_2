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
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _fill.Attach();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _fill.Detach();
    }
}
