using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels.Tour;

namespace Olympus_2.Views;

/// <summary>
/// Draws the first-run tour over the shell: the offer card at the bottom right, and for each step a highlight around the step's
/// control (found by <c>Name</c> among the shell's visuals, the page on screen included) with the callout beside it: at its right
/// when there is room, else below, else above. A control that is not on screen (My open drafts with no drafts) gets the callout
/// in the middle of the window, without a highlight.
/// </summary>
public partial class TourLayerView : UserControl
{
    private TourViewModel? _tour;

    public TourLayerView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        SizeChanged += (_, _) => Place();
    }

    private double Gap => this.TryFindResource("SpaceMd", out var value) && value is double gap ? gap : 12;

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_tour is { } old) old.PropertyChanged -= OnTourChanged;
        _tour = DataContext as TourViewModel;
        if (_tour is { } tour) tour.PropertyChanged += OnTourChanged;
        Place();
    }

    private void OnTourChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TourViewModel.Current) or nameof(TourViewModel.IsOffered))
            // After the layout pass, so a page the step just opened has its controls in place.
            Dispatcher.UIThread.Post(Place, DispatcherPriority.Background);
    }

    /// <summary>Places the offer, the highlight and the callout for the current state.</summary>
    internal void Place()
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0) return;
        var gap = Gap;

        if (Offer.IsVisible)
        {
            Offer.Measure(size);
            Canvas.SetLeft(Offer, Math.Max(gap, size.Width - Offer.DesiredSize.Width - 2 * gap));
            Canvas.SetTop(Offer, Math.Max(gap, size.Height - Offer.DesiredSize.Height - 2 * gap));
        }

        if (_tour?.Current is not { } step)
        {
            Highlight.IsVisible = false;
            return;
        }

        Callout.Measure(size);
        var card = Callout.DesiredSize;
        var target = FindTarget(step.Target);
        if (target is null)
        {
            Highlight.IsVisible = false;
            Canvas.SetLeft(Callout, Math.Max(gap, (size.Width - card.Width) / 2));
            Canvas.SetTop(Callout, Math.Max(gap, (size.Height - card.Height) / 2));
            return;
        }

        var rect = target.Value.Inflate(gap / 3);
        Highlight.Width = rect.Width;
        Highlight.Height = rect.Height;
        Canvas.SetLeft(Highlight, rect.X);
        Canvas.SetTop(Highlight, rect.Y);
        Highlight.IsVisible = true;

        var (x, y) = CalloutPosition(rect, card, size, gap);
        Canvas.SetLeft(Callout, x);
        Canvas.SetTop(Callout, y);
    }

    /// <summary>
    /// Where the callout goes for a highlighted <paramref name="target"/>: at its right when it fits, else below, else above, else
    /// over the middle; always kept inside <paramref name="area"/>.
    /// </summary>
    internal static (double X, double Y) CalloutPosition(Rect target, Size card, Size area, double gap)
    {
        double ClampX(double x) => Math.Clamp(x, gap, Math.Max(gap, area.Width - card.Width - gap));
        double ClampY(double y) => Math.Clamp(y, gap, Math.Max(gap, area.Height - card.Height - gap));

        if (target.Right + gap + card.Width + gap <= area.Width) return (target.Right + gap, ClampY(target.Y));
        if (target.Bottom + gap + card.Height + gap <= area.Height) return (ClampX(target.X), target.Bottom + gap);
        if (target.Y - gap - card.Height >= gap) return (ClampX(target.X), target.Y - gap - card.Height);
        return (ClampX((area.Width - card.Width) / 2), ClampY((area.Height - card.Height) / 2));
    }

    /// <summary>The bounds, in this layer, of the shown control named <paramref name="name"/> under the shell; null when none is on screen.</summary>
    private Rect? FindTarget(string name)
    {
        var root = (Visual?)this.FindAncestorOfType<HomeView>() ?? this.GetVisualParent();
        var control = root?.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible && c.Bounds.Width > 0 && c.Bounds.Height > 0);
        if (control?.TranslatePoint(default, this) is not { } topLeft) return null;
        return new Rect(topLeft, control.Bounds.Size);
    }
}
