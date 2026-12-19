using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>The stored data a limit replay (B4.07) reads. Read-only.</summary>
public static class LimitReplayData
{
    /// <summary>
    /// Every stored test session of units of <paramref name="modality"/> (completed, and imported ones for staff; <see cref="TestManager.StoredStatus"/>),
    /// with its results, the site's name and the unit's label, make and model.
    /// </summary>
    public static List<LimitReplaySession> Sessions(string modality)
    {
        var rows = Db.Query($"""
                             SELECT s.ID, s.UnitType, u.Make, u.Model,
                                    TRIM(COALESCE(u.Make, '') || ' ' || COALESCE(u.Model, '') || COALESCE(' · ' || NULLIF(u.LocalID, ''), '') || COALESCE(' (' || NULLIF(u.SerialNumber, '') || ')', '')),
                                    COALESCE(NULLIF(st.SiteName, ''), st.FacilityName)
                             FROM TestSessions s
                             LEFT JOIN Units u ON u.ID = s.UnitID
                             LEFT JOIN Sites st ON CAST(st.ID AS TEXT) = CAST(u.SiteID AS TEXT)
                             WHERE {TestManager.StoredStatus("s")}
                             ORDER BY s.TestDate, s.ID
                             """,
            r => (Id: r.Int(0) ?? 0, Type: r.Str(1), Make: r.Str(2), Model: r.Str(3), Unit: r.Str(4).NullIfBlank() ?? "Unit", Site: r.Str(5).NullIfBlank() ?? "No site"));
        var result = new List<LimitReplaySession>();
        foreach (var row in rows.Where(r => Modalities.Is(r.Type, modality)))
            if (TestManager.GetSession(row.Id) is { } session)
                result.Add(new LimitReplaySession(session, row.Site, row.Unit, row.Make, row.Model));
        return result;
    }

    /// <summary>The suite definition whose requirement mapping counts for a requirement set: the suite's draft, else its newest published version.</summary>
    public static SuiteDefinition? MappingFor(string? modality)
    {
        if (SuiteManager.GetSuiteByModality(modality) is not { } suite) return null;
        var version = SuiteManager.GetDraft(suite.Id) ?? SuiteManager.GetLatestPublished(suite.Id);
        return version?.ParseDefinition();
    }
}
