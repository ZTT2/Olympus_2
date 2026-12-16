using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// One unit as a room tile of the Site Workspace Units tab's Floor Plan view: its room (or make and model), make and
/// model, serial number, when its next test is due and its open follow-ups. A click selects its row, as a click on the
/// list does, through the delegate the page gives (D52).
/// </summary>
public sealed partial class WorkspaceUnitTile : ObservableObject
{
    private readonly Action<WorkspaceUnitTile> _select;

    public WorkspaceUnitTile(DueItem due, int openFollowUps, bool isSelected, Action<WorkspaceUnitTile> select)
    {
        Due = due;
        OpenFollowUps = openFollowUps;
        _isSelected = isSelected;
        _select = select;
    }

    public DueItem Due { get; }
    public Units Unit => Due.Unit;

    /// <summary>The key of the unit's row on the list (<see cref="SiteWorkspaceViewModel.UnitKey"/>).</summary>
    public string Key => SiteWorkspaceViewModel.UnitKey(Unit);

    private bool HasRoom => !string.IsNullOrWhiteSpace(Unit.Room);

    /// <summary>The tile's big label: the room, or the make and model when the unit has no room.</summary>
    public string Room => HasRoom ? Unit.Room!.Trim() : Units.MakeModelLabel(Unit);

    /// <summary>The line under the room: make and model (empty when the room label is already the make and model).</summary>
    public string Model => HasRoom ? Units.MakeModelLabel(Unit) : string.Empty;

    public bool HasModel => Model.Length > 0;

    /// <summary>"S/N 12345", empty without a serial number.</summary>
    public string Serial => string.IsNullOrWhiteSpace(Unit.SerialNumber) ? string.Empty : $"S/N {Unit.SerialNumber.Trim()}";

    public bool HasSerial => Serial.Length > 0;

    /// <summary>The list's Next due chip in words: "12 days overdue", "Due in 9 days", "Never tested", "Due 2027-03-01"…</summary>
    public string DueText => SiteWorkspaceViewModel.DueBadge(Due).Text;

    public bool IsOverdue => Due.IsOverdue;
    public bool IsDueSoon => Due.IsDueSoon;
    public bool IsUpToDate => Due.State == DueState.UpToDate;
    public bool IsNotScheduled => Due.State is DueState.NotScheduled or DueState.Paused;

    public int OpenFollowUps { get; }
    public bool HasOpenFollowUps => OpenFollowUps > 0;

    /// <summary>"1 open follow-up", "3 open follow-ups".</summary>
    public string FollowUpsText => OpenFollowUps.Plural("open follow-up");

    /// <summary>The tile in words (tooltip and screen reader): the unit, then when it is due and its open follow-ups.</summary>
    public string ToolTip => string.Join("\n", new[]
    {
        string.Join(" · ", new[] { Units.MakeModelLabel(Unit), HasRoom ? Unit.Room!.Trim() : null, HasSerial ? Serial : null }.Where(x => x is not null)),
        DueText,
        HasOpenFollowUps ? FollowUpsText : null
    }.Where(x => x is not null));

    /// <summary>This tile's unit is the selected row (its details pane is open).</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>Selects the unit, as a click on its row does.</summary>
    [RelayCommand]
    private void Select() => _select(this);
}
