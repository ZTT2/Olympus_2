using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// Saved pane layouts (DCM.16): panes, links, compare mode, window and colour table, per modality and account.
public sealed partial class DicomViewerViewModel
{
    /// <summary>Where saved layouts are kept (the app folder; tests point it at a temporary folder).</summary>
    public string LayoutsFolder { get; set; } = GlobalConfig.appFolder;

    /// <summary>The saved layouts for the active pane's modality (and those for any modality).</summary>
    public ObservableCollection<ViewerLayout> SavedLayouts { get; } = new();

    /// <summary>The name typed for a new layout.</summary>
    [ObservableProperty] private string _newLayoutName = string.Empty;

    /// <summary>True (the default): a saved layout keeps the active pane's window and colour; false keeps each series' own.</summary>
    [ObservableProperty] private bool _layoutKeepsWindow = true;

    public bool HasSavedLayouts => SavedLayouts.Count > 0;

    private string LayoutAccount => GlobalConfig.currentUser?.UserId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "local";

    /// <summary>Reads the layouts again for the active pane's modality (the layout menu opens with this).</summary>
    [RelayCommand]
    public void RefreshSavedLayouts()
    {
        IReadOnlyList<ViewerLayout> all;
        try { all = ViewerLayouts.Load(LayoutsFolder, LayoutAccount); }
        catch (IOException e) { all = NoLayouts(e); }
        catch (UnauthorizedAccessException e) { all = NoLayouts(e); }
        SavedLayouts.Clear();
        foreach (var l in ViewerLayouts.For(all, ActivePane.Series?.Modality)) SavedLayouts.Add(l);
        OnPropertyChanged(nameof(HasSavedLayouts));
    }

    private static IReadOnlyList<ViewerLayout> NoLayouts(Exception e)
    {
        LogService.Warn("Could not read the saved viewer layouts.", e);
        return [];
    }

    /// <summary>Saves the viewer as it is now under <see cref="NewLayoutName"/>, for the active pane's modality.</summary>
    [RelayCommand]
    private void SaveLayout()
    {
        var name = NewLayoutName.Trim();
        if (name.Length == 0) { NotifyUser("Layouts", "Type a name for the layout first.", success: false); return; }
        var pane = ActivePane;
        var keep = LayoutKeepsWindow && pane.Frame is not null;
        var layout = new ViewerLayout(name, pane.Series?.Modality ?? string.Empty, Layout, SyncSlices, SyncWindow, SyncZoom, Compare.Mode,
            keep ? pane.Window.Centre : null, keep ? pane.Window.Width : null, keep ? pane.Lut.Name : null);
        Try("Save layout", () =>
        {
            ViewerLayouts.Save(LayoutsFolder, LayoutAccount, layout);
            NewLayoutName = string.Empty;
            RefreshSavedLayouts();
        }, $"Layout “{name}” saved");
    }

    /// <summary>Sets the viewer up as <paramref name="layout"/> says: panes, links, compare, then the window and colour of every pane.</summary>
    [RelayCommand]
    public void ApplyLayout(ViewerLayout? layout)
    {
        if (layout is null) return;
        Layout = layout.Panes is 1 or 2 or 4 ? layout.Panes : 1;
        SyncSlices = layout.SyncSlices;
        SyncWindow = layout.SyncWindow;
        SyncZoom = layout.SyncZoom;
        if (Layout == 2) Compare.Mode = layout.Compare;
        foreach (var pane in Panes)
        {
            if (layout.WindowCentre is { } c && layout.WindowWidth is { } w && pane.Series is not null) pane.SetWindow(new WindowLevel(c, w), notify: false);
            if (layout.Lut is { } lut) pane.Lut = ColourLuts.ByName(lut);
        }
        OnPropertyChanged(nameof(SelectedLut));
        StatusText = $"Layout “{layout.Name}” applied.";
    }

    [RelayCommand]
    private void DeleteLayout(ViewerLayout? layout)
    {
        if (layout is null) return;
        Try("Delete layout", () =>
        {
            ViewerLayouts.Delete(LayoutsFolder, LayoutAccount, layout);
            RefreshSavedLayouts();
        });
    }
}
