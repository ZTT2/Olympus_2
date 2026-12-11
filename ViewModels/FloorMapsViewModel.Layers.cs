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
    private partial FloorMapAdjustments ShownAdjustments(SiteFloorMap map) =>
        IsSimplifying ? ShowOriginal ? FloorMapAdjustments.None : _draft : map.Adjustments;
    private partial string? MoreToolHint(FloorMapTool tool) => tool switch
    {
        FloorMapTool.Crop => "Drag a box round the part of the drawing to keep.",
        FloorMapTool.BlankOut => "Drag boxes over the parts to hide. Esc stops.",
        FloorMapTool.SetScale => ToolPoints.Count < 2 ? "Click the two ends of a length you know." : "Type the length in the side panel, then Save.",
        FloorMapTool.Measure => MeasureText ?? "Click two points to measure between them. Esc stops.",
        FloorMapTool.DrawOutline => "Drag a box round the selected unit's room. Esc stops.",
        FloorMapTool.FindRoom => RoomMessage ?? "Click inside the selected unit's room. Esc stops.",
        _ => null
    };
    private partial bool ShowsPoints => true;
    private partial bool ShowsOutlines => true;
    private partial void ToolClicked(MapPoint point, ViewPoint view)
    {
        if (Tool is FloorMapTool.SetScale or FloorMapTool.Measure) TwoPointClicked(point);
        else if (Tool == FloorMapTool.FindRoom) RoomFound(view);
    }
    private partial void ToolDragged(ViewPoint from, ViewPoint to)
    {
        if (Tool is FloorMapTool.Crop or FloorMapTool.BlankOut) SimplifyDragged(from, to);
        else if (Tool == FloorMapTool.DrawOutline) RoomDragged(from, to);
    }
}
