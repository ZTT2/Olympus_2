using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.ViewModels;

/// <summary>A group of a room floor plan (<see cref="Controls.RoomFloorPlan"/>): a title, a hint beside it and its rows of tiles.</summary>
public interface IFloorPlanGroup
{
    string Title { get; }
    string Hint { get; }
    IEnumerable Rows { get; }
}

/// <summary>One row of room tiles of a floor plan group; <see cref="DetailHost"/>, when set, is shown under the row.</summary>
public interface IFloorPlanRow
{
    IEnumerable Tiles { get; }
    object? DetailHost { get; }
    bool HasDetail { get; }
}

/// <summary>
/// One row of room tiles. The page that owns the floor plan cuts each group into rows of as many tiles as fit (the
/// control's Columns): a detail shown under a row (the QC details bar) then sits under the tile it belongs to.
/// </summary>
public sealed record FloorPlanRow<TTile>(IReadOnlyList<TTile> Tiles, object? DetailHost) : IFloorPlanRow
{
    public bool HasDetail => DetailHost is not null;
    IEnumerable IFloorPlanRow.Tiles => Tiles;
}

/// <summary>One group of a room floor plan (a modality's rooms): its title, a hint such as "3 of 4 set up", and its rows.</summary>
public sealed record FloorPlanGroup<TTile>(string Title, string Hint, IReadOnlyList<FloorPlanRow<TTile>> Rows) : IFloorPlanGroup
{
    IEnumerable IFloorPlanGroup.Rows => Rows;

    /// <summary>The group's tiles cut into rows of <paramref name="columns"/>; <paramref name="detailHost"/> picks each row's detail.</summary>
    public static FloorPlanGroup<TTile> Of(string title, string hint, IReadOnlyList<TTile> tiles, int columns,
        Func<IReadOnlyList<TTile>, object?>? detailHost = null) =>
        new(title, hint, tiles.Chunk(Math.Max(1, columns)).Select(chunk => new FloorPlanRow<TTile>(chunk, detailHost?.Invoke(chunk))).ToList());
}
