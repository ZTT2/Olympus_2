using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The building stack (glossary: Building stack, experimental): every floor of the shown floor's building as tilted sheets, with the
// unit dots in their due-state colours; the selected (or found) unit's floor is lit. A click on a sheet opens that floor flat.
public sealed partial class FloorMapsViewModel
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsFlatFloor))]
    private bool _isStackView;

    [ObservableProperty] private IReadOnlyList<FloorMapStackLevel>? _stackLevels;

    /// <summary>The flat drawing shows (not the stack).</summary>
    public bool ShowsFlatFloor => HasFloor && !IsStackView;

    /// <summary>The shown floor's building has more than one floor.</summary>
    public bool CanStack => Floor is { } map && _data.Maps.Count(m => m.BuildingName == map.BuildingName) > 1;

    partial void OnIsStackViewChanged(bool value)
    {
        if (value) LoadStack();
    }

    private void LoadStack()
    {
        if (Floor is not { } shown) return;
        var maps = _data.Maps.Where(m => m.BuildingName == shown.BuildingName).OrderBy(m => m.SortOrder).ToList();
        var cached = maps.ToDictionary(m => m.Id!.Value, m => _originals.TryGetValue(m.Id!.Value, out var c) ? c : null);
        var markers = _data.Markers;
        var units = _units;
        var found = SelectedUnitId;
        _ = Loading.RunHeavy("the building's floors", () => maps.Select((System.Func<SiteFloorMap, (SiteFloorMap Map, MapBitmap Image, List<FloorMapStackDot> Dots)?>)(m =>
            {
                var working = cached[m.Id!.Value] ?? (m.ResolvedFile is { } file && FloorMapFiles.Read(file) is { } full ? FloorMapImage.Shrink(full, 900) : null);
                if (working is null) return null;
                if (working.Width > 900 || working.Height > 900) working = FloorMapImage.Shrink(working, 900);
                var shownImage = FloorMapImage.Render(working, m.Adjustments);
                var transform = new FloorMapTransform(working.Width, working.Height, m.Adjustments);
                var dots = markers.Where(x => x.FloorMapId == m.Id).Select(x => (Marker: x, Unit: units.FirstOrDefault(u => u.UnitId == x.UnitId)))
                    .Where(x => x.Unit is not null)
                    .Select(x =>
                    {
                        var v = transform.ToView(x.Marker.Point);
                        return new FloorMapStackDot(v.X / transform.ViewWidth, v.Y / transform.ViewHeight, x.Unit!.Tone, x.Unit.UnitId == found);
                    }).ToList();
                return (Map: m, Image: shownImage, Dots: dots);
            })).Where(x => x is not null).Select(x => x!.Value).ToList(),
            levels => StackLevels = levels.Select(l => new FloorMapStackLevel(l.Map.Id!.Value, l.Map.Floor,
                DocumentViewerViewModel.ToBitmap(new RenderedPage(l.Image.Bgra, l.Image.Width, l.Image.Height)), l.Image.Width, l.Image.Height,
                l.Dots, l.Map.Id == Floor?.Id || l.Dots.Any(d => d.Found))).ToList());
    }

    /// <summary>A click on a sheet: that floor, flat.</summary>
    [RelayCommand]
    private void OpenStackLevel(int id)
    {
        IsStackView = false;
        SelectFloorCommand.Execute(id);
    }
}
