using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// A window hosting the DICOM Viewer for saved image series, so the Equipment Manager, testing dialog, follow-ups,
/// Daily QC and the Client Report Viewer open series without leaving their page (plan B ruling R4).
/// </summary>
public partial class DicomViewerWindow : Window
{
    public DicomViewerWindow()
    {
        InitializeComponent();
    }

    /// <summary>Shows <paramref name="vm"/> in a window over <paramref name="owner"/> (80 % of its size); the view model is disposed on close.</summary>
    public static DicomViewerWindow Show(Window owner, DicomViewerViewModel vm)
    {
        var window = new DicomViewerWindow
        {
            DataContext = vm,
            Width = Math.Max(1000, owner.Bounds.Width * 0.8),
            Height = Math.Max(700, owner.Bounds.Height * 0.8),
        };
        window.Closed += (_, _) => vm.Dispose();
        window.Show(owner);
        return window;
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
    /// </summary>
    public static async Task OpenAsync(ImageSeries series, int? sliceIndex = null, bool compareWithBaseline = false)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return;
        var vm = new DicomViewerViewModel(OptionsForCurrentUser());
        Show(owner, vm);
        await vm.OpenSavedAsync(series);
        if (sliceIndex is { } i) vm.ActivePane.ShowSlice(i, notify: false);
        if (compareWithBaseline) await vm.CompareWithBaselineCommand.ExecuteAsync(null);
    }
}
