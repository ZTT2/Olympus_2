using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

// Compare in the 1 × 2 layout (DCM.03 difference, DCM.11 blink and swipe) through the shared ImageCompareViewModel (block #25).
public sealed partial class DicomViewerViewModel
{
    /// <summary>The compare of the two panes of the 1 × 2 layout (side by side, difference, blink, swipe).</summary>
    public ImageCompareViewModel Compare { get; } = new();

    /// <summary>True while the loupe key (M) is held: the pane under the pointer shows a 4× magnifier (DCM.10).</summary>
    [ObservableProperty] private bool _isLoupeShown;

    /// <summary>True (the default): each pane has the slice strip beside it (DCM.12).</summary>
    [ObservableProperty] private bool _showSliceStrip = true;

    /// <summary>The panes the page shows: <see cref="Panes"/>, then the difference pane while Difference is on.</summary>
    public ObservableCollection<ViewerPaneViewModel> DisplayPanes { get; } = new();

    /// <summary>True in the 1 × 2 layout, where the two panes can be compared.</summary>
    public bool CanCompare => Layout == 2;

    private void InitCompare()
    {
        Compare.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ImageCompareViewModel.Mode)) UpdateCompare();
        };
        Panes.CollectionChanged += (_, _) => UpdateCompare();
        UpdateCompare();
    }

    /// <summary>Keeps the compare on the two panes of the 1 × 2 layout (off in other layouts) and the shown panes in step.</summary>
    private void UpdateCompare()
    {
        if (Layout == 2 && Panes.Count == 2) Compare.SetPanes(Panes[0], Panes[1]);
        else Compare.SetPanes(null, null);
        var wanted = Panes.ToList();
        if (Compare.IsDifference && Compare.First is not null) wanted.Add(Compare.DifferencePane);
        if (!wanted.SequenceEqual(DisplayPanes))
        {
            DisplayPanes.Clear();
            foreach (var p in wanted) DisplayPanes.Add(p);
        }
        OnPropertyChanged(nameof(PaneColumns));
        OnPropertyChanged(nameof(CanCompare));
    }
}
