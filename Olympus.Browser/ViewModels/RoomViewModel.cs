using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Browser.Services;
using Olympus.Look;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.ViewModels;

/// <summary>What the phone offers the Room View: whether WebXR immersive AR is there, and the compass heading as it changes.</summary>
public interface IRoomSensors
{
    Task<bool> ArSupportedAsync();

    /// <summary>Starts the compass; <paramref name="heading"/> gets degrees from north, clockwise. False: no compass.</summary>
    Task<bool> StartHeadingAsync(Action<double> heading);
}

/// <summary>No AR, no compass (tests, a desktop browser): the plan shows north up.</summary>
public sealed class NoRoomSensors : IRoomSensors
{
    public Task<bool> ArSupportedAsync() => Task.FromResult(false);
    public Task<bool> StartHeadingAsync(Action<double> heading) => Task.FromResult(false);
}

/// <summary>The sensors of this browser (set at start by Program.cs; tests keep <see cref="NoRoomSensors"/>).</summary>
public static class RoomSensors
{
    public static IRoomSensors Current { get; set; } = new NoRoomSensors();
}

/// <summary>One wall in the list and on the compass.</summary>
public sealed record RoomWallRow(int Number, string Name, string Beyond, string Lead, string Direction, double? Bearing, bool IsPass, bool IsFail)
{
    public bool HasBeyond => Beyond.Length > 0;
}

/// <summary>
/// Room View (B3.35, experimental): a unit's shielded walls with the lead the approved design requires and the verification's result, and an MR
/// unit's 5 G line. Shown as a compass plan that turns with the phone (the 2D fallback). True AR anchoring is not built: the page says whether the
/// browser offers WebXR AR, but the walls are placed by the compass direction in their names, not anchored to the room.
/// </summary>
public sealed partial class RoomViewModel(ClientSession session, string unitUid, string unitLabel, IRoomSensors sensors) : PageViewModel
{
    private bool _sensorsStarted;

    public override BrowserPage BrowserPage => BrowserPage.Units;
    public override string Title => ClientText.Get("Room.Title");
    public override string Lead => unitLabel;
    public override string EmptyText => ClientText.Get("Room.Empty");

    [ObservableProperty]
    public partial IReadOnlyList<RoomWallRow> Walls { get; private set; } = [];

    [ObservableProperty]
    public partial string? DesignName { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFringe))]
    public partial string? FringeText { get; private set; }

    public bool HasFringe => FringeText is not null;

    /// <summary>Degrees from north the phone points; null without a compass (the plan then shows north up).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeadingText))]
    public partial double? Heading { get; private set; }

    [ObservableProperty]
    public partial string ArText { get; private set; } = ClientText.Get("Room.ArChecking");

    public string HeadingText => Heading is { } h
        ? ClientText.Format("Room.Heading", Math.Round(h).ToString(CultureInfo.InvariantCulture))
        : ClientText.Get("Room.NoCompass");

    public bool HasWallsWithoutDirection => Walls.Any(w => w.Bearing is null);

    protected override async Task<bool> ReadAsync(Func<bool> isCurrent)
    {
        var room = await session.RoomAsync(unitUid);
        if (!isCurrent()) return false;
        DesignName = room.DesignName;
        Walls = Rows(room);
        OnPropertyChanged(nameof(HasWallsWithoutDirection));
        FringeText = room.Fringe is { } f
            ? ClientText.Format("Room.Fringe", f.Label, f.RadialMetres.ToString("0.0#", CultureInfo.InvariantCulture), f.AxialMetres.ToString("0.0#", CultureInfo.InvariantCulture))
            : null;
        _ = StartSensorsAsync();
        return !room.IsEmpty;
    }

    internal static List<RoomWallRow> Rows(ClientRoomResponse room) => room.Walls.Select((w, i) => new RoomWallRow(i + 1, w.Name,
        w.AdjacentArea ?? "", ClientRoom.LeadText(w, mm => ClientText.Format("Room.Required", mm.ToString("0.0#", CultureInfo.InvariantCulture)),
            ClientText.Get("Room.NotVerified")),
        w.Bearing is { } b ? Compass(b) : ClientText.Get("Room.NoDirection"), w.Bearing,
        IsPass: w.Verified?.StartsWith("Pass", StringComparison.OrdinalIgnoreCase) == true,
        IsFail: w.Verified?.StartsWith("Fail", StringComparison.OrdinalIgnoreCase) == true)).ToList();

    private static string Compass(double bearing) => ClientText.Get("Room.Dir" + (int)(((bearing % 360) + 360) % 360 / 45 + 0.5) % 8);

    private async Task StartSensorsAsync()
    {
        if (_sensorsStarted) return;
        _sensorsStarted = true;
        try
        {
            ArText = ClientText.Get(await sensors.ArSupportedAsync() ? "Room.ArAvailable" : "Room.ArNone");
            if (!await sensors.StartHeadingAsync(h => Heading = h)) Heading = null;
        }
        catch (Exception)
        {
            ArText = ClientText.Get("Room.ArNone");
        }
    }
}
