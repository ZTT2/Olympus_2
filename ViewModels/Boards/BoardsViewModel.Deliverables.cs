using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;

namespace Olympus_2.ViewModels.Boards;

/// <summary>A stage cell of a visit lane, with whether it is the stage to chase.</summary>
public sealed record DeliverableStageCell(DeliverableStage Stage, bool IsCurrent)
{
    public string Name => Stage.Name;
    public string Status => Stage.Status;
    public string Tone => Stage.Tone;
    public string Detail => Stage.Detail;
    public bool HasDetail => Detail.Length > 0;
}

/// <summary>A visit lane of the Visit Deliverables tab.</summary>
public sealed record VisitDeliverableRow(VisitDeliverableLane Lane)
{
    public string Title => $"{Lane.SiteName} · {Lane.DayText}";
    public string Subtitle => $"{Lane.Title} · {Lane.Owner}";
    public IReadOnlyList<DeliverableStageCell> Stages { get; } =
        Lane.Stages.Select((s, i) => new DeliverableStageCell(s, i == Lane.CurrentStage)).ToList();
}

/// <summary>
/// The Visit Deliverables tab (BRD.18): the Visit tasks of the last 60 days and the next 14, newest first, each a lane of Tested, Draft
/// report, Peer review, Signed and Sent to client with who has it and when. Read-only, derived from existing data
/// (<see cref="VisitDeliverables"/>); Show finished visits is a toggle (off: finished lanes are left out).
/// </summary>
public partial class BoardsViewModel
{
    private List<VisitDeliverableLane> _deliverables = new();

    public BulkObservableCollection<VisitDeliverableRow> DeliverableRows { get; } = new();

    public bool HasNoDeliverables => DeliverableRows.Count == 0;

    /// <summary>Lanes with every stage done are shown too.</summary>
    [ObservableProperty] private bool _showFinishedVisits;

    partial void OnShowFinishedVisitsChanged(bool value) => ShowDeliverables();

    private void LoadDeliverables()
    {
        var user = CurrentUser;
        _ = Loading.Run("the visit deliverables", () => VisitDeliverables.Read(user, DateTime.Today), lanes =>
        {
            if (!IsDeliverables) return;
            _deliverables = lanes;
            ShowDeliverables();
        });
    }

    private void ShowDeliverables()
    {
        DeliverableRows.ReplaceAll(_deliverables.Where(l => ShowFinishedVisits || !l.IsFinished).Select(l => new VisitDeliverableRow(l)).ToList());
        OnPropertyChanged(nameof(HasNoDeliverables));
    }

    /// <summary>Open on a lane: the visit task in its dialog.</summary>
    [RelayCommand]
    private void OpenDeliverableVisit(VisitDeliverableRow? row)
    {
        if (row is null) return;
        CalendarTask? task = null;
        if (!Try("Boards", () => task = CalendarTaskRepository.GetTask(row.Lane.TaskId), failure: "Could not read the visit.")) return;
        if (task is null) NotifyUser("Boards", "That visit no longer exists", false);
        else OpenTimelineTask(task);
    }

    private void OpenTimelineTask(CalendarTask task) => OpenEditor(task, null, 0, false, "Task updated");
}
