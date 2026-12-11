using System;
using System.Collections.Generic;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.ViewModels;

// The drawing's layers: what each marker shows, notes, walls, route and the drawing's look.
public sealed partial class FloorMapsViewModel
{
    private partial string MarkerInner(MapUnit unit) => FloorMapLayout.Initials(unit.Modality);
    private partial bool IsDimmedMore(MapUnit unit) => false;
    private partial PinTone? RingOf(MapUnit unit) => null;
    private partial bool IsHatched(MapUnit unit) => false;
    private partial IReadOnlyList<MapPoint> NotesOnFloor(SiteFloorMap map) => Array.Empty<MapPoint>();
    private partial IReadOnlyList<MapLine> WallsOnFloor(SiteFloorMap map) => Array.Empty<MapLine>();
    private partial IReadOnlyList<MapPoint> RouteOnFloor(SiteFloorMap map) => Array.Empty<MapPoint>();
    private partial bool ShowsEntrance(SiteFloorMap map) => false;
    private partial double DrawingOpacity(SiteFloorMap map) => 1;
    private partial FloorMapAdjustments ShownAdjustments(SiteFloorMap map) => map.Adjustments;
    private partial string? MoreToolHint(FloorMapTool tool) => null;
    private partial bool ShowsPoints => true;
    private partial bool ShowsOutlines => true;
    private partial void ToolClicked(MapPoint point, ViewPoint view) { }
    private partial void ToolDragged(ViewPoint from, ViewPoint to) { }
}
