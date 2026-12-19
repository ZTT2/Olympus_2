using System.Linq;
using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class DisplayPatternsView : UserControl
{
    private DisplayPatternsViewModel? _model;

    public DisplayPatternsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Connect();
    }

    private void Connect()
    {
        if (_model is not null) _model.ShowRequested -= OnShow;
        _model = DataContext as DisplayPatternsViewModel;
        if (_model is null) return;
        _model.ShowRequested += OnShow;
        var screens = DisplayPatternWindow.ScreensOf(TopLevel.GetTopLevel(this));
        _model.SetScreens(screens.Select((s, i) => $"Screen {i + 1} ({s.Bounds.Width} x {s.Bounds.Height}){(s.IsPrimary ? ", main" : "")}").ToList());
    }

    private void OnShow(Olympus_2.Models.Testing.DisplayPattern pattern, int screenIndex)
    {
        var top = TopLevel.GetTopLevel(this);
        var screens = DisplayPatternWindow.ScreensOf(top);
        var window = new DisplayPatternWindow(pattern, screenIndex < screens.Count ? screens[screenIndex] : null);
        window.Closed += (_, _) => _model?.PatternClosed();
        if (top is Window owner) window.Show(owner);
        else window.Show();
    }
}
