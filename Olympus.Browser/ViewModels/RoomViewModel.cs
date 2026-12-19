using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Browser.Services;
using Olympus.Look;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.ViewModels;

/// <summary>What the phone offers the Room View: whether WebXR immersive AR is there, and the compass heading as it changes.</summary>
public interface IRoomSensors
{
    Task<bool> ArSupportedAsync();

    /// <summary>
    /// Asks for the compass and starts it; <paramref name="heading"/> then gets degrees from north, clockwise, about 10 times a second. Call it
    /// first thing in the tap's handler (iOS asks for permission only inside a tap). Answers "on", "denied" or "none".
    /// </summary>
    Task<string> RequestHeadingAsync(Action<double> heading);

    void StopHeading();
}

/// <summary>No AR, no compass (tests, a desktop browser): the plan shows north up.</summary>
public sealed class NoRoomSensors : IRoomSensors
{
    public Task<bool> ArSupportedAsync() => Task.FromResult(false);
    public Task<string> RequestHeadingAsync(Action<double> heading) => Task.FromResult(CompassStates.None);
    public void StopHeading() { }
}

/// <summary>The sensors of this browser (set at start by Program.cs; tests keep <see cref="NoRoomSensors"/>).</summary>
public static class RoomSensors
{
    public static IRoomSensors Current { get; set; } = new NoRoomSensors();
}

/// <summary>The compass's answers.</summary>
public static class CompassStates
{
    public const string On = "on", Denied = "denied", None = "none";
}

/// <summary>One wall in the list and on the compass.</summary>
public sealed record RoomWallRow(int Number, string Name, string Beyond, string Lead, string Direction, double? Bearing, bool IsPass, bool IsFail)
{
    public bool HasBeyond => Beyond.Length > 0;

    /// <summary>The word on the plan beside the wall's number, so pass and fail do not rest on colour.</summary>
    public string ResultWord => IsPass ? ClientText.Get("Room.Pass") : IsFail ? ClientText.Get("Room.Fail") : "";
}

/// <summary>
/// Room View (B3.35, experimental): a unit's shielded walls with the lead the approved design requires and the verification's result, and an MR
/// unit's 5 G line. Shown as a compass plan that turns with the phone (the 2D fallback). True AR anchoring is not built: the page says whether the
/// browser offers WebXR AR, but the walls are placed by the compass direction in their names, not anchored to the room.
/// </summary>
public sealed partial class RoomViewModel(ClientSession session, string unitUid, string unitLabel, IRoomSensors sensors) : PageViewModel
{
    private bool _arChecked;
    private double? _shownHeading;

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
    public partial double? Heading { get; private set; }

    /// <summary>The heading as text, changed only when it moves 5° or more, so a screen reader is not flooded.</summary>
    [ObservableProperty]
    public partial string HeadingText { get; private set; } = ClientText.Get("Room.NoCompass");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUseCompass), nameof(IsCompassDenied))]
    [NotifyCanExecuteChangedFor(nameof(UseCompassCommand))]
    public partial string? CompassState { get; private set; }

    /// <summary>Use Compass shows until the compass is on (and again to try after a refusal).</summary>
    public bool CanUseCompass => CompassState is null or CompassStates.Denied;

    public bool IsCompassDenied => CompassState == CompassStates.Denied;

    [ObservableProperty]
    public partial string ArText { get; private set; } = ClientText.Get("Room.ArChecking");

    /// <summary>What the plan says to a screen reader: the walls in order, with their direction and result.</summary>
    public string PlanName => ClientText.Get("Room.PlanName") + " " + string.Join("; ",
        Walls.Where(w => w.Bearing is not null).Select(w => $"{w.Number} {w.Name}, {w.Direction}{(w.ResultWord.Length > 0 ? ", " + w.ResultWord : "")}"));

    public bool HasWallsWithoutDirection => Walls.Any(w => w.Bearing is null);

    protected override async Task<bool> ReadAsync(Func<bool> isCurrent)
    {
        var room = await session.RoomAsync(unitUid);
        if (!isCurrent()) return false;
        DesignName = room.DesignName;
        Walls = Rows(room);
        OnPropertyChanged(nameof(HasWallsWithoutDirection));
        OnPropertyChanged(nameof(PlanName));
        FringeText = room.Fringe is { } f
            ? ClientText.Format("Room.Fringe", f.Label, f.RadialMetres.ToString("0.0#", CultureInfo.InvariantCulture), f.AxialMetres.ToString("0.0#", CultureInfo.InvariantCulture))
            : null;
        _ = CheckArAsync();
        return !room.IsEmpty;
    }

    internal static List<RoomWallRow> Rows(ClientRoomResponse room) => room.Walls.Select((w, i) => new RoomWallRow(i + 1, w.Name,
        w.AdjacentArea ?? "", ClientRoom.LeadText(w, mm => ClientText.Format("Room.Required", mm.ToString("0.0#", CultureInfo.InvariantCulture)),
            ClientText.Get("Room.NotVerified")),
        w.Bearing is { } b ? Compass(b) : ClientText.Get("Room.NoDirection"), w.Bearing,
        IsPass: w.Verified?.StartsWith("Pass", StringComparison.OrdinalIgnoreCase) == true,
        IsFail: w.Verified?.StartsWith("Fail", StringComparison.OrdinalIgnoreCase) == true)).ToList();

    private static string Compass(double bearing) => ClientText.Get("Room.Dir" + (int)(((bearing % 360) + 360) % 360 / 45 + 0.5) % 8);

    private async Task CheckArAsync()
    {
        if (_arChecked) return;
        _arChecked = true;
        ArText = ClientText.Get(await sensors.ArSupportedAsync() ? "Room.ArAvailable" : "Room.ArNone");
    }

    /// <summary>Use Compass: asks for the compass first thing in the tap (no await before it), then follows the heading.</summary>
    [RelayCommand(CanExecute = nameof(CanUseCompass))]
    private async Task UseCompass()
    {
        var state = await sensors.RequestHeadingAsync(OnHeading);
        CompassState = state;
        if (state != CompassStates.On)
        {
            Heading = null;
            HeadingText = ClientText.Get(state == CompassStates.Denied ? "Room.CompassDenied" : "Room.NoCompass");
        }
    }

    private void OnHeading(double degrees)
    {
        Dispatcher.UIThread.Post(() =>
        {
            Heading = degrees;
            if (_shownHeading is { } shown && Math.Abs(((degrees - shown + 540) % 360) - 180) < 5) return;
            _shownHeading = degrees;
            HeadingText = ClientText.Format("Room.Heading", Math.Round(degrees).ToString(CultureInfo.InvariantCulture));
        });
    }

    /// <summary>The page closed: the compass stops.</summary>
    public void Stop() => sensors.StopHeading();
}
