using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;

namespace Olympus_2.Views.Simulation.Workspaces;

/// <summary>
/// The Teaching notebook workspace of the study screen (see <see cref="NotebookWorkspaceViewModel"/>); arrangement only. The code-behind
/// does presentation alone: it scrolls the document to the cell a recipe part, an outline entry or a panel request names, and sizes the
/// image cell so the image fills the notebook's visible height (a scrolling page gives the viewer no height of its own).
/// </summary>
public partial class NotebookWorkspaceView : UserControl
{
    /// <summary>The token of the image's least height (dp), when the notebook is shorter than that.</summary>
    public const string ImageMinHeightKey = "ListHeightMd";

    private StudyScreenViewModel? _study;
    private double _imageMinHeight;

    public NotebookWorkspaceView()
    {
        InitializeComponent();
        var app = Application.Current;
        if (app?.TryGetResource(ImageMinHeightKey, app.ActualThemeVariant, out var min) == true && min is double m) _imageMinHeight = m;
        Document.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ViewportProperty) SizeImage();
        };
        ResultCell.SizeChanged += (_, _) => SizeImage();
        // The hosted viewer asks to be brought into view as it sets itself up (its panes and ribbon); in a scrolling notebook that would
        // jump the page to the image while the reader is elsewhere. The outline's "§3 Result" and Focus Image bring the image into view.
        ViewerSlot.AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled = true);
        ViewerToolsBar.PaneFocusRequested += (_, _) => (ViewerSlot.Child as DicomViewerView)?.FocusActivePane();
    }

    /// <summary>The control the outline, a recipe part or a panel request scrolls to: a cell or a sentence, by name.</summary>
    internal Control? Target(string name) => this.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name);

    /// <summary>The cell (or sentence) of a Set-up section a recipe part names.</summary>
    internal static string TargetOfSection(string section) => section switch
    {
        StudyStates.PhantomSection => "PhantomCell",
        StudyStates.UnitSection or StudyStates.TechniqueSection => "TechniqueSentence",
        StudyStates.PhysicsSection => "PhysicsSentence",
        StudyStates.ReconstructionSection => "ReconstructionSentenceBlock",
        _ => "AcquisitionCell",
    };

    /// <summary>The cell of a study panel (0 Set-up, 1 Reconstructions, 2 Ground truth, 3 Details), as the side-panel tabs number them.</summary>
    internal static string TargetOfPanel(int panel) => panel switch
    {
        1 => "ReconstructionsCell",
        2 => "GroundTruthCell",
        3 => "DetailsCell",
        _ => "AcquisitionCell",
    };

    // Subscribed only while on screen: a workspace view switched away must not be kept alive by the study (the 20-switch test).
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch((DataContext as NotebookWorkspaceViewModel)?.Study);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Watch(null);
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Watch(this.IsAttachedToVisualTree() ? (DataContext as NotebookWorkspaceViewModel)?.Study : null);
    }

    private void Watch(StudyScreenViewModel? study)
    {
        if (ReferenceEquals(study, _study)) return;
        if (_study is not null) _study.PropertyChanged -= OnStudyPropertyChanged;
        _study = study;
        if (_study is not null) _study.PropertyChanged += OnStudyPropertyChanged;
    }

    private void OnStudyPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StudyScreenViewModel.RequestedSetupSection) && _study?.RequestedSetupSection is { } section)
            ScrollTo(TargetOfSection(section));
        else if (e.PropertyName == nameof(StudyScreenViewModel.SelectedSidePanelTab) && _study is { } study)
            ScrollTo(TargetOfPanel(study.SelectedSidePanelTab));
    }

    /// <summary>An outline entry: its cell scrolls into view (after Focus Image, which its command leaves, has laid the cells out).</summary>
    private void OnOutlineClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string name }) ScrollTo(name);
    }

    private void ScrollTo(string name) => Dispatcher.UIThread.Post(() => ShowTarget(name), DispatcherPriority.Background);

    /// <summary>Scrolls the named cell or sentence into view; true when it exists.</summary>
    internal bool ShowTarget(string name)
    {
        if (Target(name) is not { } target) return false;
        target.BringIntoView();
        return true;
    }

    /// <summary>The image fills the notebook's visible height, less the Result cell's heading, toolbar and hint (never below the least height).</summary>
    private void SizeImage()
    {
        var viewport = Document.Viewport.Height;
        if (viewport <= 0) return;
        var rest = ImageArea.Bounds.Height > 0 ? ResultCell.Bounds.Height - ImageArea.Bounds.Height : 0;
        var height = Math.Max(_imageMinHeight, viewport - rest);
        if (double.IsNaN(ImageArea.Height) || Math.Abs(ImageArea.Height - height) > 1) ImageArea.Height = height;
    }
}
