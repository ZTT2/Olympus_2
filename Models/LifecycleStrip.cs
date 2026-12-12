using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>A marker on the lifecycle strip: where (0 = first event, 1 = today), its tone (a MiniBar tone key) and its tooltip line.</summary>
public sealed record LifecycleMarker(double Position, string Tone, string Tip, bool IsMilestone);

/// <summary>A unit's lifecycle strip: the markers, the first and last labels and the whole span as one tooltip.</summary>
public sealed record LifecycleStripData(IReadOnlyList<LifecycleMarker> Markers, string StartText, string EndText, string Tip)
{
    public bool HasMarkers => Markers.Count > 0;
}

/// <summary>
/// The unit lifecycle strip on a unit's Overview (glossary: lifecycle strip, SWS.09): installation, acceptance test, moves and other
/// changes, tests, service calls and retirement placed on one line from the first event to today, so the unit's age and history show
/// at a glance. Built from the unit timeline's events (pure).
/// </summary>
public static class LifecycleStrip
{
    /// <summary>The steps the strip shows (reports and follow-ups stay on the Activity card).</summary>
    public static bool Shows(TimelineStep step) => step is TimelineStep.Added or TimelineStep.Installed or TimelineStep.Acceptance
        or TimelineStep.Tested or TimelineStep.ServiceOpened or TimelineStep.Changed or TimelineStep.Retired or TimelineStep.Replaced;

    public static string ToneOf(TimelineStep step) => step switch
    {
        TimelineStep.Installed or TimelineStep.Acceptance or TimelineStep.Added => "Ok",
        TimelineStep.ServiceOpened => "Warn",
        TimelineStep.Retired or TimelineStep.Replaced => "Bad",
        TimelineStep.Changed => "ChartSeries2",
        _ => "ChartSeries1"
    };

    public static LifecycleStripData Build(IEnumerable<(DateTime When, TimelineStep Step, string What)> events, DateTime today)
    {
        var shown = events.Where(e => Shows(e.Step) && e.When.Date <= today.Date).OrderBy(e => e.When).ToList();
        if (shown.Count == 0) return new LifecycleStripData(Array.Empty<LifecycleMarker>(), string.Empty, string.Empty, string.Empty);
        var start = shown[0].When.Date;
        var span = Math.Max(1, (today.Date - start).TotalDays);
        var markers = shown.Select(e => new LifecycleMarker(Math.Clamp((e.When.Date - start).TotalDays / span, 0, 1), ToneOf(e.Step),
            $"{e.When.ToIsoDay()} · {e.What}", e.Step is not TimelineStep.Tested)).ToList();
        var years = (today.Date - start).TotalDays / 365.25;
        var age = years >= 1 ? $"{Math.Floor(years):0} years" : $"{Math.Max(1, (int)((today.Date - start).TotalDays / 30.4)).Plural("month")}";
        return new LifecycleStripData(markers, start.ToIsoDay(), $"Today · {age}",
            string.Join(Environment.NewLine, markers.Where(m => m.IsMilestone).Select(m => m.Tip).TakeLast(12)));
    }
}
