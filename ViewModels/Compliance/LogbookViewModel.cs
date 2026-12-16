using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// The trainee's Logbook page (Q98): the tests the trainee drafted, the signature each got and the hours recorded on it. A trainee reads their own lines only; hours come from the
/// recorded test time and are never made up, so a test with no time says so.
/// </summary>
public sealed class LogbookViewModel : PageViewModel
{
    public const string Title = "Logbook";

    public LogbookTabViewModel Tab { get; } = new();

    public LogbookViewModel() => Tab.Reload();
}

/// <summary>The lines of the signed-in trainee, read only, with the hours by modality as the summary.</summary>
public sealed class LogbookTabViewModel : ComplianceTabViewModel
{
    public LogbookTabViewModel() : base("Logbook") { }

    public override string Lead => "Your tests, with the signature each got and the time recorded on it. Hours come only from recorded test time.";

    public override string EmptyText => "No tests yet. Start a test under Equipment Manager and it appears here.";

    public override bool CanAdd => false;

    protected override IEnumerable<ComplianceRow> Read()
    {
        if (GlobalConfig.currentUser is not { UserId: { } id } user) yield break;
        var entries = Logbook.For(user, id);
        foreach (var e in entries)
            yield return new ComplianceRow(e.Id, $"{e.TestType} on {e.UnitLabel}", $"{e.Modality} at {e.SiteName}, {e.TestDate:d MMM yyyy}. {e.HoursText}.", e.SignedText, e.Signed is null ? "Neutral" : "Ok", NoEdit: true, NoDelete: true);
    }

    protected override string Summarise(IReadOnlyList<ComplianceRow> rows)
    {
        if (GlobalConfig.currentUser is not { UserId: { } id } user) return "";
        var totals = Logbook.Totals(Logbook.For(user, id));
        return string.Join(", ", totals.Select(t => $"{t.Modality}: {t.Entries} test{(t.Entries == 1 ? "" : "s")}, {t.Hours:0.##} h")) is { Length: > 0 } text ? text : "";
    }

    protected override void Add() { }

    protected override void Change(ComplianceRow row) { }

    protected override void Remove(ComplianceRow row) { }

    protected override void Fill(ComplianceRow row) { }
}
