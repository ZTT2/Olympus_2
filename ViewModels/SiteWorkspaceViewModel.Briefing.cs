using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Briefing Sheet… on a site (SWS.01): the pre-visit briefing as one printable PDF page.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The briefing's content from the record's data, for a visit on <paramref name="visitDay"/> (the packing list is read here).</summary>
    internal static VisitBriefingData BriefingData(WorkspaceRecordData r, DateTime visitDay, IReadOnlyList<PackingLine> packing)
    {
        var due = VisitBriefing.DueUnits(r.Units, visitDay);
        var units = due.Select(d =>
        {
            var last = r.Sessions.FirstOrDefault(s => s.Unit.id == d.Unit.id);
            return new BriefingUnit(Units.MakeModelLabel(d.Unit), d.Unit.Room, d.NextDue is { } n ? $"{d.StateText} · {n.ToIsoDay()}" : d.StateText,
                d.State is DueState.Overdue or DueState.NeverTested, VisitBriefing.LastTimeText(last?.Session.TestDate, last?.Count));
        }).ToList();
        var labels = r.AllSiteUnits.Where(u => u.id is not null).ToDictionary(u => u.id!.Value, u => Units.MakeModelLabel(u));
        var followUps = r.OpenFollowUps.OrderBy(i => i.OpenedDate)
            .Select(i => $"{(labels.TryGetValue(i.UnitId, out var l) ? l : "Unit")} · {i.TestName} ({i.Severity}, opened {i.OpenedDate.ToIsoDay()})").ToList();
        var contacts = r.Contacts.OrderByDescending(c => c.IsPrimary)
            .Select(c => string.Join(" · ", new[] { c.Name, c.Role, c.Phone, c.Email }.Where(t => !string.IsNullOrWhiteSpace(t)))).ToList();
        var notes = r.PinnedNotes.Select(n => $"{(labels.TryGetValue(n.EntityId, out var l) ? l : "Unit")}: {n.Body}").ToList();
        return new VisitBriefingData(r.Site.Name.TextOr("Site"), AddressOf(r.Site), visitDay, units, followUps, contacts,
            r.Access.Lines(), notes, packing);
    }

    /// <summary>
    /// The units of a multi-day visit (SWS.16): the briefing's due units (overdue first), each with its room's availability window
    /// (site access) and the hours a test of its modality takes (<paramref name="hours"/>).
    /// </summary>
    internal static IReadOnlyList<PlanUnit> PlanUnits(WorkspaceRecordData r, DateTime firstDay, Func<string?, double> hours)
    {
        var windows = SiteAccess.ParseRoomWindows(r.Access.RoomHours);
        return VisitBriefing.DueUnits(r.Units, firstDay)
            .Select(d => new PlanUnit(d.Unit.id!.Value, Units.MakeModelLabel(d.Unit), d.Unit.Modality, d.Unit.Room,
                SiteAccess.WindowFor(windows, d.Unit.Room), hours(d.Unit.Modality),
                d.NextDue is { } n ? $"{d.StateText} · {n.ToIsoDay()}" : d.StateText, d.State is DueState.Overdue or DueState.NeverTested))
            .ToList();
    }

    private void PlanVisitDays(WorkspaceRecordData r) => _ = TryAsync("Plan Visit Days", async () =>
    {
        var first = r.Today.AddDays(1);
        var past = await Task.Run(DueForecast.LoadHoursByModality);
        var units = PlanUnits(r, first, m => m is not null && past.TryGetValue(m, out var h) ? h : DueForecast.StandardHours(m));
        var user = GlobalConfig.currentUser?.UserId;
        RegisterIdeaDialogs();
        Dialog.CreateDialog(new VisitPlannerViewModel(Dialog, r.Site.Name.TextOr("Site"), units, first,
                (modalities, day) => VisitPackingList.Summary(VisitPackingList.Read(modalities, day, user)),
                (unitIds, day) => GlobalConfig.currentUser is { } person
                    ? Models.Planning.BookingWarnings.Text(Planning.BookingGuard.Read(new[] { Models.Planning.Booking.Visit(person, r.Site.SiteID, unitIds, day) })) : string.Empty))
            .Dismissible()
            .Show();
    }, failure: "Could not plan the visit days.");

    private Task SaveBriefing(WorkspaceRecordData r) => TryAsync("Briefing Sheet", async () =>
    {
        var day = r.Today;
        var name = r.Site.Name.TextOr("Site");
        var saved = await ExportService.SaveAsync(null, "Save briefing sheet", VisitBriefing.FileName(name, day), ExportService.PdfFile,
            () => Task.Run(async () =>
            {
                var due = VisitBriefing.DueUnits(r.Units, day);
                var modalities = due.Select(d => d.Unit.Modality).Distinct().ToList();
                var packing = VisitPackingList.Read(modalities, day, GlobalConfig.currentUser?.UserId);
                var lore = await ModelLoreBriefing.ForAsync(due.Select(d => d.Unit));
                return VisitBriefing.Pdf(BriefingData(r, day, packing) with { ModelLore = lore }, PracticeBrandManager.LoadLetterhead());
            }));
        if (saved is not null) NotifyUser("Briefing Sheet", $"Saved {saved}");
    }, failure: "Could not make the briefing sheet.");
}
