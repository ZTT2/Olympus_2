using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// QC.17: the Fleet heat map tab (tab 2): every unit across, every check down, each cell the z-score of the unit's recent values
// against its own baseline. It follows the filter bar's Site and Modality chips, and is read when the tab is first opened and
// again when those chips change.
public sealed partial class QcLensViewModel
{
    public const int HeatmapTab = 2;

    public bool IsHeatmapTab => SelectedTab == HeatmapTab;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoHeatmap))]
    private HeatMapData _heatmap = HeatMapData.Empty;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoHeatmap))]
    private bool _isHeatmapRead;

    public bool HasNoHeatmap => IsHeatmapRead && Heatmap.IsEmpty;

    /// <summary>The heat map's scale (the shared z-score bands) and its key.</summary>
    public HeatMapScale HeatmapScale => HeatMapScale.ZScore;

    public string HeatmapKey => string.Join(" · ", HeatmapScale.Bands.Select(b => b.Label))
                                + $". Each cell compares the unit's last 3 values with its earlier values over {QcFleetHeatmap.Days} days.";

    private (string? Site, string? Modality)? _heatmapFor;
    private int _heatmapRequest;

    partial void OnSelectedTabChanged(int value)
    {
        OnPropertyChanged(nameof(IsHeatmapTab));
        if (value == HeatmapTab) _ = LoadHeatmapAsync();
    }

    /// <summary>Reads the heat map for the Site and Modality chips (again only when they changed).</summary>
    public async Task LoadHeatmapAsync(bool force = false)
    {
        var key = (Filters.ValueOf(SiteKey), Filters.ValueOf(ModalityKey));
        if (!force && _heatmapFor == key && IsHeatmapRead) return;
        _heatmapFor = key;
        var request = ++_heatmapRequest;
        var siteId = key.Item1 is { } site ? _all.FirstOrDefault(r => string.Equals(r.SiteName, site, StringComparison.CurrentCultureIgnoreCase))?.SiteId : null;
        try
        {
            var data = await Loader.Heavy(() => QcFleetHeatmap.Read(DateTime.Today, siteId, key.Item2));
            if (request != _heatmapRequest) return;
            Heatmap = data;
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the QC heat map", e);
            Heatmap = HeatMapData.Empty;
        }

        IsHeatmapRead = true;
    }
}
