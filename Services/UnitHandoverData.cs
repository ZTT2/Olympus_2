using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>What a unit handover is made from (read by <see cref="UnitHandoverData.Read"/>). <see cref="Results"/> is the CSV of every stored result.</summary>
public sealed record UnitHandoverSources(Sites Site, Units Unit, IReadOnlyList<TestSession> Tests, IReadOnlyList<UnitReport> AttachedReports, IReadOnlyList<TestIssue> FollowUps,
    IReadOnlyList<ServiceCall> ServiceCalls, IReadOnlyList<ImageSeries> Images, string Results)
{
    /// <summary>Whether the follow-ups say how each was closed. It is free text that can name a person or a price, so it is off until the person ticks it.</summary>
    public bool WithResolutions { get; init; }
}

/// <summary>How the handover's larger files are made. <see cref="UnitHandoverContent"/> makes the real ones; tests pass a stand-in.</summary>
public interface IUnitHandoverContent
{
    Task<byte[]> TestReportPdf(Sites site, Units unit, int sessionId, CancellationToken ct);
    Task<byte[]> AttachedFile(UnitReport report, CancellationToken ct);
}

/// <summary>The real content: client copies of the test reports, and the attached files as they are. Call it on the UI thread.</summary>
public sealed class UnitHandoverContent : IUnitHandoverContent
{
    public Task<byte[]> TestReportPdf(Sites site, Units unit, int sessionId, CancellationToken ct) =>
        TestReportService.GeneratePdfAsync(site, unit, TestManager.GetSession(sessionId) ?? throw new InvalidOperationException("The test no longer exists."),
            new Reporting.RenderOptions(ClientCopy: true), ct);

    public Task<byte[]> AttachedFile(UnitReport report, CancellationToken ct) =>
        report.ResolvedFile is { } file ? File.ReadAllBytesAsync(file, ct) : throw new InvalidOperationException("The file is not on this computer.");
}

/// <summary>The database reads behind a unit handover. Any thread; staff only.</summary>
public static class UnitHandoverData
{
    /// <summary>The unit's history, or null when the unit is gone. Its images are the test series only: an artifact record started as a patient's image.</summary>
    public static UnitHandoverSources? Read(int unitId)
    {
        ClientAccess.EnsureCanEdit();
        if (EquipmentManager.GetUnit(unitId) is not { } unit || EquipmentManager.GetSites().FirstOrDefault(s => s.SiteID == unit.SiteID) is not { } site) return null;
        return new UnitHandoverSources(site, unit, TestManager.GetSessions(unitId), UnitReportManager.GetReports(unitId), TestIssues.Get(unitId, includeResolved: true),
            ServiceCalls.Get(unitId), ImageSeriesManager.ForUnit(unitId).Where(i => i.Kind == SeriesKinds.Test).ToList(), CsvWriter.Results(new[] { unitId }));
    }
}
