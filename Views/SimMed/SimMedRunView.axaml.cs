using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;

namespace Olympus_2.Views.SimMed;

/// <summary>
/// Part of the Sim Med console; its data context is the page's <c>SimMedViewModel</c>. Redraws the small copy of the patient
/// monitor (SMD-10) five times a second while it is on screen; the monitor window itself draws at full rate.
/// </summary>
public partial class SimMedRunView : UserControl
{
    private readonly DispatcherTimer _redraw = new() { Interval = TimeSpan.FromMilliseconds(200) };

    public SimMedRunView()
    {
        InitializeComponent();
        _redraw.Tick += (_, _) => RedrawMiniMonitor();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _redraw.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _redraw.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void RedrawMiniMonitor()
    {
        if (!MiniMonitor.IsEffectivelyVisible) return;
        foreach (var trace in MiniMonitor.GetVisualDescendants().OfType<WaveformTrace>()) trace.InvalidateVisual();
    }
}
