using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The user guide viewer (F1): the guide as formatted text, scrolled to the link's section once it is laid out.</summary>
public partial class UserGuideView : UserControl
{
    public UserGuideView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(() => Dispatcher.UIThread.Post(ScrollToSection, DispatcherPriority.Background), DispatcherPriority.Background);
    }

    /// <summary>Puts the section's heading at the top of the scrolled area.</summary>
    internal void ScrollToSection()
    {
        if (DataContext is not UserGuideViewModel { AnchorIndex: >= 0 } vm || vm.AnchorIndex >= GuideText.Children.Count) return;
        if (GuideText.Children[vm.AnchorIndex].TranslatePoint(new Point(0, 0), GuideText) is not { } point) return;
        GuideScroll.Offset = new Vector(0, Math.Max(0, point.Y));
    }
}
