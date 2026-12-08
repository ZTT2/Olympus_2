using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A filter chip of the unit timeline: All, or one kind of event, with its count.</summary>
public sealed record TimelineFilter(string Label, TimelineKind? Kind, bool IsActive, IRelayCommand Select);

/// <summary>One year of the unit timeline: "2026 (14)" and its events, newest first.</summary>
public sealed record TimelineYear(string Title, IReadOnlyList<ActivityEvent> Events);

/// <summary>
/// The Unit Timeline dialog (glossary: unit timeline): every event of one unit, newest first, grouped by year, with filter
/// chips by kind. A click on an event closes the dialog and opens what it names (the event's own command).
/// </summary>
public sealed partial class UnitTimelineViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly IReadOnlyList<(TimelineKind Kind, ActivityEvent Event)> _events;

    public UnitTimelineViewModel(DialogManager dialog, string title, string hint, IReadOnlyList<(TimelineKind Kind, ActivityEvent Event)> events)
    {
        _dialog = dialog;
        Title = title;
        Hint = hint;
        _events = events
            .OrderByDescending(x => x.Event.When)
            .Select(x => (x.Kind, x.Event with { Go = new RelayCommand(() => Open(x.Event)) }))
            .ToList();
        Build();
    }

    public string Title { get; }
    public string Hint { get; }

    /// <summary>The chip that is on: null shows every kind.</summary>
    [ObservableProperty] private TimelineKind? _kind;

    [ObservableProperty] private IReadOnlyList<TimelineFilter> _filters = Array.Empty<TimelineFilter>();
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasEvents), nameof(IsEmpty))]
    private IReadOnlyList<TimelineYear> _years = Array.Empty<TimelineYear>();

    public bool HasEvents => Years.Count > 0;
    public bool IsEmpty => !HasEvents;

    /// <summary>"42 events since 2014"; "No events recorded".</summary>
    public string CountText => _events.Count == 0 ? "No events recorded"
        : $"{_events.Count.Plural("event")} since {_events.Min(x => x.Event.When).Year.ToString(CultureInfo.CurrentCulture)}";

    partial void OnKindChanged(TimelineKind? value) => Build();

    private void Build()
    {
        var kinds = _events.Select(x => x.Kind).Distinct().OrderBy(k => (int)k).ToList();
        var filters = new List<TimelineFilter> { new($"All ({_events.Count})", null, Kind is null, new RelayCommand(() => Kind = null)) };
        filters.AddRange(kinds.Select(k => new TimelineFilter($"{UnitTimeline.LabelOf(k)} ({_events.Count(x => x.Kind == k)})", k, Kind == k,
            new RelayCommand(() => Kind = k))));
        Filters = filters;
        Years = _events.Where(x => Kind is null || x.Kind == Kind)
            .GroupBy(x => x.Event.When.Year)
            .OrderByDescending(g => g.Key)
            .Select(g => new TimelineYear($"{g.Key.ToString(CultureInfo.CurrentCulture)} ({g.Count()})", g.Select(x => x.Event).ToList()))
            .ToList();
    }

    /// <summary>Closes the timeline, then runs the event's own command (given the event as built, before its Go was wrapped).</summary>
    private void Open(ActivityEvent original)
    {
        Close();
        original.Go.Execute(null);
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
