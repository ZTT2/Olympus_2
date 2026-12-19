using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Dashboard;

/// <summary>Where a regulatory deadline comes from: a site document's expiry, the mammography annual survey rule, or a site test rule.</summary>
public enum RegulatorySource { SiteDocument, MammographySurvey, SiteRule, Inspection, Incident }

/// <summary>
/// One hard deadline of the Regulatory clock (DSH.14): what is due, for which unit or site, by when and the days left (negative when
/// past). The source says where it comes from; the ids say what a row opens.
/// </summary>
public sealed record RegulatoryDeadline(RegulatorySource Source, string Subject, string What, string? SiteName, DateTime Due, int DaysLeft,
    int? SiteId, int? UnitId, int? DocumentId)
{
    /// <summary>"9 d", "Today", "12 d late".</summary>
    public string DaysText => DaysLeft switch { 0 => "Today", < 0 => $"{-DaysLeft} d late", _ => $"{DaysLeft} d" };

    /// <summary>Bad when past or within <see cref="RegulatoryClock.SoonDays"/>, Warn within <see cref="RegulatoryClock.ComingDays"/>, else Ok.</summary>
    public string Tone => DaysLeft <= RegulatoryClock.SoonDays ? "Bad" : DaysLeft <= RegulatoryClock.ComingDays ? "Warn" : "Ok";

    /// <summary>"MG 1 · annual survey (North Clinic)".</summary>
    public string Text => $"{Subject} · {What}" + (string.IsNullOrWhiteSpace(SiteName) || Subject == SiteName ? "" : $" ({SiteName})");
}

/// <summary>
/// The Regulatory clock (DSH.14): hard regulatory deadlines that differ from the practice's own test intervals, counting down in days.
/// Three sources: registration and accreditation certificates kept as site documents (their expiry), the mammography annual survey
/// (<see cref="MammographySurveyMonths"/> months after the last completed test of a mammography unit), and units under a site test
/// rule that names its reason (a state rule; the due date it gives). Pure apart from <see cref="Read"/>.
/// </summary>
public static class RegulatoryClock
{
    /// <summary>
    /// MQSA's annual survey, as FDA reads "annually": within 14 months of the previous survey. Checked against the practice's
    /// interval, which may be 12.
    /// </summary>
    public const int MammographySurveyMonths = 14;

    public const int SoonDays = 30, ComingDays = 90;

    /// <summary>Deadlines further out than this are not listed.</summary>
    public const int HorizonDays = 365;

    /// <summary>The site document types that carry a regulatory expiry.</summary>
    public static readonly IReadOnlyList<string> DocumentTypes = new[] { "Registration certificate", "Accreditation certificate" };

    /// <summary>"Registration renewal", "Accreditation renewal".</summary>
    public static string RenewalOf(string documentType) => documentType switch
    {
        "Registration certificate" => "registration renewal",
        "Accreditation certificate" => "accreditation renewal",
        _ => documentType.ToLowerInvariant() + " renewal"
    };

    /// <summary>
    /// The deadlines from the site documents (with their site names), the units' schedule and their last completed test dates, soonest
    /// first, up to <see cref="HorizonDays"/> ahead.
    /// </summary>
    public static IReadOnlyList<RegulatoryDeadline> Build(IEnumerable<(SiteDocument Document, string SiteName)> documents, IEnumerable<DueItem> schedule,
        DateTime today)
    {
        var list = new List<RegulatoryDeadline>();
        int Days(DateTime due) => (due.Date - today.Date).Days;
        foreach (var (document, siteName) in documents)
        {
            if (document.ExpiryDate is not { } expiry || !DocumentTypes.Contains(document.DocumentType, StringComparer.Ordinal)) continue;
            list.Add(new RegulatoryDeadline(RegulatorySource.SiteDocument, siteName, RenewalOf(document.DocumentType), siteName, expiry.Date, Days(expiry),
                document.SiteId, null, document.Id));
        }

        foreach (var item in schedule)
        {
            if (item.State is DueState.Retired or DueState.NotScheduled || !item.Unit.IsInService || item.Unit.id is not { } unitId) continue;
            var siteId = item.Unit.SiteID;
            if (IsMammography(item.Unit.Modality) && item.LastTested is { } last)
            {
                var due = last.Date.AddMonths(MammographySurveyMonths);
                list.Add(new RegulatoryDeadline(RegulatorySource.MammographySurvey, item.UnitLabel, "annual survey (MQSA)", item.SiteName, due, Days(due),
                    siteId, unitId, null));
            }
            if (item.SiteRule is { Reason: { Length: > 0 } reason } && item.NextDue is { } next)
                list.Add(new RegulatoryDeadline(RegulatorySource.SiteRule, item.UnitLabel, reason.Trim(), item.SiteName, next.Date, Days(next),
                    siteId, unitId, null));
        }

        return list.Where(d => d.DaysLeft <= HorizonDays).OrderBy(d => d.DaysLeft).ThenBy(d => d.Subject, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static bool IsMammography(string? modality) =>
        (Modalities.Normalize(modality) ?? modality ?? string.Empty).StartsWith("Mammography", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the sites' documents with an expiry and builds the clock from the given schedule (any thread).</summary>
    /// <param name="sites">Only the documents of these sites; null for every site.</param>
    public static IReadOnlyList<RegulatoryDeadline> Read(IEnumerable<DueItem> schedule, IReadOnlyDictionary<int, string> siteNames, DateTime today,
        IReadOnlySet<int>? sites = null)
    {
        var documents = Db.Query("""
                                 SELECT ID, SiteID, DocumentType, ExpiryDate FROM SiteDocuments WHERE ExpiryDate IS NOT NULL
                                 """, r => new SiteDocument { Id = r.Int(0) ?? 0, SiteId = r.Int(1) ?? 0, DocumentType = r.Str(2) ?? string.Empty, ExpiryDate = r.Date(3) })
            .Where(d => sites is null || sites.Contains(d.SiteId)).Select(d => (d, siteNames.GetValueOrDefault(d.SiteId) ?? string.Empty));
        var deadlines = Build(documents, schedule, today).ToList();
        // An inspection citation whose response is due (Q96): archived sites drop out, as they do from every other deadline.
        deadlines.AddRange(Olympus_2.Models.Compliance.RegulatorInspections.Deadlines(today, sites).Where(d => d.DaysLeft <= HorizonDays));
        // An open radiation incident's report deadlines (B3.18).
        deadlines.AddRange(Olympus_2.Models.RadiationSafety.RadiationIncidents.ClockDeadlines(today, sites).Where(d => d.DaysLeft <= HorizonDays));
        return deadlines.OrderBy(d => d.DaysLeft).ThenBy(d => d.Subject, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
