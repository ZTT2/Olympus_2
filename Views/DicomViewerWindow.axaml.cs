using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// A window hosting the DICOM Viewer for saved image series, so the Equipment Manager, testing dialog, follow-ups,
/// Daily QC and the Client Report Viewer open series without leaving their page (plan B ruling R4).
/// </summary>
public partial class DicomViewerWindow : ShadUI.Window
{
    /// <summary>Smallest usable viewer, at the 2560 × 1440 reference canvas (the window's minimum is this times the UI scale).</summary>
    public const double MinContentWidth = 720;
    public const double MinContentHeight = 480;

    /// <summary>Smallest initial viewer, at the reference canvas (times the UI scale).</summary>
    private const double MinInitialWidth = 1000;
    private const double MinInitialHeight = 700;

    public DicomViewerWindow()
    {
        InitializeComponent();
        // Content is scaled like the main window's, so the minimum size grows and shrinks with it.
        UiScaleService.FollowScale(this, ScaleHost, ApplyMinimumSize);
        // The screen is only known once the window is shown, so the cap is applied again then.
        Opened += (_, _) => ApplyMinimumSize(UiScaleService.CurrentScale);
    }

    /// <summary>The minimum size at <paramref name="scale"/>, capped to the working area of the screen the window (or its owner) is on.</summary>
    private void ApplyMinimumSize(double scale)
    {
        var screen = (IsVisible ? Screens.ScreenFromWindow(this) : null)
                     ?? (Owner is Window owner ? owner.Screens.ScreenFromWindow(owner) : null);
        var (width, height) = MinimumSize(screen?.WorkingArea.Size, screen?.Scaling ?? 1, scale);
        MinWidth = width;
        MinHeight = height;
    }

    /// <summary>
    /// 720 × 480 of content times <paramref name="uiScale"/>, but never larger than the screen's working area (with the
    /// same room for the title bar and borders as <see cref="InitialSize"/>), so a large UI scale can't push the window
    /// off screen. Without a screen the scaled size is used as it is.
    /// </summary>
    internal static (double Width, double Height) MinimumSize(PixelSize? workingArea, double scaling, double uiScale)
    {
        var width = MinContentWidth * uiScale;
        var height = MinContentHeight * uiScale;
        if (workingArea is { } area && scaling > 0)
        {
            width = Math.Min(width, area.Width / scaling * 0.95);
            height = Math.Min(height, area.Height / scaling - 48);
        }
        return (width, height);
    }

    /// <summary>Shows <paramref name="vm"/> in a window over <paramref name="owner"/> (80 % of its size); the view model is disposed on close.</summary>
    public static DicomViewerWindow Show(Window owner, DicomViewerViewModel vm)
    {
        var screen = owner.Screens.ScreenFromWindow(owner);
        var (width, height) = InitialSize(owner.Bounds.Size, screen?.WorkingArea.Size, screen?.Scaling ?? 1, UiScaleService.CurrentScale);
        var window = new DicomViewerWindow
        {
            DataContext = vm,
            Width = width,
            Height = height,
        };
        window.Closed += (_, _) =>
        {
            OpenWindows.Remove(window);
            vm.Dispose();
        };
        OpenWindows.Add(window);
        window.Show(owner);
        return window;
    }

    /// <summary>The viewer windows open now (closed on sign-out).</summary>
    private static readonly List<DicomViewerWindow> OpenWindows = new();

    /// <summary>How many viewer windows are open.</summary>
    public static int OpenCount => OpenWindows.Count;

    /// <summary>
    /// Closes every viewer window (on sign-out). Closing disposes each view model, which writes its unsaved
    /// measurements, so call this while the account that opened them is still signed in.
    /// </summary>
    public static void CloseAll()
    {
        foreach (var window in OpenWindows.ToList()) window.Close();
    }

    /// <summary>
    /// <paramref name="share"/> of the owner window (80 % unless the caller asks for more), at least 1000 × 700 of content (times <paramref name="uiScale"/>, the UI scale the
    /// content is drawn at), but never larger than the screen's working area (so a small or scaled display doesn't push
    /// the toolbar or the status line off screen). Width and Height are the client size, so the cap leaves room for the
    /// title bar and borders.
    /// </summary>
    internal static (double Width, double Height) InitialSize(Size owner, PixelSize? workingArea, double scaling, double uiScale = 1, double share = 0.8)
    {
        var width = Math.Max(MinInitialWidth * uiScale, owner.Width * share);
        var height = Math.Max(MinInitialHeight * uiScale, owner.Height * share);
        if (workingArea is { } area && scaling > 0)
        {
            width = Math.Min(width, area.Width / scaling * 0.95);
            height = Math.Min(height, area.Height / scaling - 48);
        }
        return (width, height);
    }

    /// <summary>Client accounts get a read-only viewer whose measurements aren't saved; everyone else can edit.</summary>
    public static ViewerHostOptions OptionsForCurrentUser()
    {
        var client = GlobalConfig.currentUser is { } user && !ClientAccess.CanEdit(user);
        return new ViewerHostOptions(ReadOnly: client, SaveAnnotations: !client);
    }

    /// <summary>
    /// Opens a saved image series in a new viewer window over the main window, read-only for client accounts, at
    /// <paramref name="sliceIndex"/> when given; <paramref name="compareWithBaseline"/> opens its baseline beside it.
    /// <paramref name="fillTestReadings"/>, from a testing dialog, gives the QA tab its Fill test readings button.
    /// </summary>
    public static async Task OpenAsync(ImageSeries series, int? sliceIndex = null, bool compareWithBaseline = false,
        Func<ImageSeries, Task>? fillTestReadings = null)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return;
        var vm = new DicomViewerViewModel(OptionsForCurrentUser());
        vm.PhantomAnalysis.FillTestReadings = fillTestReadings;
        Show(owner, vm);
        await vm.OpenSavedAsync(series);
        // A saved slice index: a missing file of the series may move the image (D115).
        if (sliceIndex is { } i && vm.ActivePane.ScannedSliceOf(i) is { } shown) vm.ActivePane.ShowSlice(shown, notify: false);
        if (compareWithBaseline) await vm.CompareWithBaselineCommand.ExecuteAsync(null);
    }

    /// <summary>The options of a viewer that shows simulated images: read-only, nothing saved, for every account.</summary>
    public static ViewerHostOptions SimulatedOptions => new(ReadOnly: true, SaveAnnotations: false);

    /// <summary>
    /// Opens simulated images (a reconstruction's folder or files) in a new read-only viewer window over the main
    /// window (Open in DICOM Viewer, a unit's Simulated images). The window disposes its view model when it closes.
    /// </summary>
    public static async Task OpenSimulatedAsync(IReadOnlyList<string> paths)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return;
        var vm = new DicomViewerViewModel(SimulatedOptions);
        Show(owner, vm);
        await vm.OpenSimulatedAsync(paths);
    }

    /// <summary>Opens two simulated studies side by side with their difference image in a new read-only viewer window (SRD.18).</summary>
    public static async Task CompareSimulatedAsync(IReadOnlyList<string> current, IReadOnlyList<string> reference, string currentName, string referenceName)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return;
        var vm = new DicomViewerViewModel(SimulatedOptions);
        Show(owner, vm);
        await vm.CompareSimulatedAsync(current, reference, currentName, referenceName);
    }
}
