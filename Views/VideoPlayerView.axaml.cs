using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The video player dialog. Keeps the dialog inside the window and gives the picture the height the window allows, redraws the
/// picture for each new frame, starts playing when shown and stops (disposes the player) when the dialog closes.
/// </summary>
public partial class VideoPlayerView : UserControl
{
    // What the dialog keeps clear of the window: its header, the controls row and padding, and a margin above and below and at each side.
    private const double DialogChromeHeight = 300;
    private const double WindowSideMargins = 96;
    private const double SmallestDialogWidth = 720;
    private const double SmallestVideoHeight = 320;
    private const double AudioAreaHeight = 160;

    private VideoPlayerViewModel? _viewModel;
    private Control? _room;

    public VideoPlayerView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.FrameUpdated -= OnFrameUpdated;
        _viewModel = DataContext as VideoPlayerViewModel;
        if (_viewModel is not null) _viewModel.FrameUpdated += OnFrameUpdated;
    }

    private void OnFrameUpdated(object? sender, EventArgs e) => Picture.InvalidateVisual();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _room = (Control?)this.FindAncestorOfType<ShadUI.DialogHost>() ?? TopLevel.GetTopLevel(this);
        if (_room is not null) _room.SizeChanged += OnRoomSizeChanged;
        FitToWindow();
        Focus();
        _viewModel?.Start();
    }

    // The dialog closes by removing this view: stop the video and release the player then.
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_room is not null) _room.SizeChanged -= OnRoomSizeChanged;
        _room = null;
        if (_viewModel is not null)
        {
            _viewModel.FrameUpdated -= OnFrameUpdated;
            _viewModel.Dispose();
        }
    }

    private void OnRoomSizeChanged(object? sender, SizeChangedEventArgs e) => FitToWindow();

    /// <summary>Holds the dialog inside the window and gives the picture the height that is left (16:9 at most).</summary>
    private void FitToWindow()
    {
        if (_room is null) return;
        var window = _room.Bounds.Size;
        if (window.Width <= 0 || window.Height <= 0) return;
        Frame.MaxWidth = Math.Max(SmallestDialogWidth, window.Width - WindowSideMargins);
        var widthForVideo = Math.Min(Frame.Width, Frame.MaxWidth) - 48;
        VideoArea.Height = _viewModel is { IsAudio: true }
            ? AudioAreaHeight
            : Math.Max(SmallestVideoHeight, Math.Min(widthForVideo * 9 / 16, window.Height - DialogChromeHeight));
    }

    /// <summary>A click on the picture plays or pauses, as in most players.</summary>
    private void OnVideoPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _viewModel?.PlayPauseCommand.Execute(null);
        Focus();
        e.Handled = true;
    }
}
