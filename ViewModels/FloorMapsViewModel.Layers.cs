using System;
using System.Collections.Generic;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.ViewModels;

// The drawing's layers: what each marker shows, notes, walls, route and the drawing's look.
public sealed partial class FloorMapsViewModel
{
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
        FloorMapTool.Note => "Click where the note goes: inside a room outline it is about that room's unit. Esc stops.",
        FloorMapTool.Entrance => "Click the floor's entrance: where the walking route starts. Esc stops.",
        FloorMapTool.TraceEdit => "Drag along a wall to add it; click a traced wall or door to take it off. Esc stops.",
        FloorMapTool.Lift => "Click the lift or stairs to the next floor: where the walking route ends. Esc stops.",
        FloorMapTool.MrZone => $"Drag a box for Zone {MrZone.Roman(ZoneLevel)}; click a zone to take it off. Esc stops.",
        _ => null
    };
    private partial bool ShowsPoints => true;
    private partial bool ShowsOutlines => true;
    private partial void ToolClicked(MapPoint point, ViewPoint view)
    {
        if (Tool is FloorMapTool.SetScale or FloorMapTool.Measure) TwoPointClicked(point);
        else if (Tool == FloorMapTool.FindRoom) RoomFound(view);
        else if (Tool == FloorMapTool.Note) NoteClicked(point);
        else if (Tool is FloorMapTool.Entrance or FloorMapTool.Lift) PathPointClicked(point);
        else if (Tool == FloorMapTool.MrZone) ZoneClicked(point);
        else if (Tool == FloorMapTool.TraceEdit) TracedLineClicked(point);
    }
    private partial void ToolDragged(ViewPoint from, ViewPoint to)
    {
        if (Tool is FloorMapTool.Crop or FloorMapTool.BlankOut) SimplifyDragged(from, to);
        else if (Tool == FloorMapTool.DrawOutline) RoomDragged(from, to);
        else if (Tool == FloorMapTool.TraceEdit) WallDragged(from, to);
        else if (Tool == FloorMapTool.MrZone) ZoneDragged(from, to);
    }
}
