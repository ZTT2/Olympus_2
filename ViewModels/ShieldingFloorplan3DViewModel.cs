using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The shielding designer's 3D Preview (SHD.19): the open design's floor plan with every wall, door and window extruded, coloured
/// by its result or its required lead equivalence. Read-only: built from the plan and the barrier table when opened; nothing is
/// stored.
/// </summary>
public sealed partial class ShieldingFloorplan3DViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public ShieldingFloorplan3DViewModel(DialogManager dialog, string? designName, BarrierScene scene)
    {
        _dialog = dialog;
        Scene = scene;
        Lead = string.IsNullOrWhiteSpace(designName)
            ? "The floor plan's barriers extruded to their heights. Drag to turn, scroll to zoom."
            : $"{designName.Trim()}: the floor plan's barriers extruded to their heights. Drag to turn, scroll to zoom.";
    }

    public BarrierScene Scene { get; }

    public string Lead { get; }

    public bool HasBarriers => !Scene.IsEmpty;

    /// <summary>What the barriers are coloured by; Result first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ColourByResult), nameof(ColourByLead))]
    private BarrierColouring _colouring = BarrierColouring.Result;

    public bool ColourByResult
    {
        get => Colouring == BarrierColouring.Result;
        set
        {
            if (value) Colouring = BarrierColouring.Result;
        }
    }

    public bool ColourByLead
    {
        get => Colouring == BarrierColouring.RequiredLead;
        set
        {
            if (value) Colouring = BarrierColouring.RequiredLead;
        }
    }

    /// <summary>"6 barriers: 4 pass, 1 needs more shielding, 1 not calculated."</summary>
    public string Summary
    {
        get
        {
            var barriers = Scene.Boxes.Where(b => b.IsShielded).GroupBy(b => b.WallId).Select(g => g.First().Result?.Tone).ToList();
            if (barriers.Count == 0) return "The floor plan has no barriers yet. Draw walls, doors or windows on the Floorplan tab.";
            var pass = barriers.Count(t => t == BarrierResultTone.Pass);
            var more = barriers.Count(t => t == BarrierResultTone.NeedsMore);
            var none = barriers.Count - pass - more;
            return $"{barriers.Count.Plural("barrier")}: {pass} pass, {more} {(more == 1 ? "needs" : "need")} more shielding, {none} not calculated.";
        }
    }

    /// <summary>The top of the Required lead scale ("0 to 2.4 mm Pb"), or why there is no scale.</summary>
    public string LeadScaleText => Scene.MaxRequiredLeadMm > 0
        ? $"0 to {Scene.MaxRequiredLeadMm.ToString("0.##", CultureInfo.CurrentCulture)} mm Pb required"
        : "No barrier needs lead yet";

    /// <summary>The heights the plan does not hold, said once under the view.</summary>
    public static string HeightsNote =>
        $"Barriers are drawn shielded to {BarrierScene3D.ShieldedHeight.ToString("0.0", CultureInfo.CurrentCulture)} m (NCRP 147), " +
        $"with plain wall to {BarrierScene3D.CeilingHeight.ToString("0.0", CultureInfo.CurrentCulture)} m; windows from " +
        $"{BarrierScene3D.WindowSill.ToString("0.0", CultureInfo.CurrentCulture)} m. Double-click or Home fits the view again.";

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
