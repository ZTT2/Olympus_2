using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>One test of a unit tested on a visit: where a photo can be filed.</summary>
public sealed record VisitTest(int SessionId, string UnitLabel, string TestId, string TestName, bool IsSigned)
{
    public string Label => $"{TestName} · {UnitLabel}";
}

/// <summary>A stretch in which a test was the one being worked on in the testing dialog (this computer's clock).</summary>
public sealed record OpenTestSpan(VisitTest Test, DateTime Start, DateTime End, string? By);

/// <summary>
/// The tests of a site's visit day and when each was open (Q19, glossary "Open test"): a photo taken while a test was open belongs to it.
/// When a test was open is kept as time entries (shared block 20) whose part starts with <see cref="OpenPart"/>; they are not time
/// spent, so every total leaves them out.
/// </summary>
public sealed record VisitTests(DateTime Day, IReadOnlyList<VisitTest> Tests, IReadOnlyList<OpenTestSpan> Spans)
{
    /// <summary>Starts the part of a time entry that says when a test was open ("open:kvp"); <see cref="TimeEntries.Worked"/> leaves these out.</summary>
    public const string OpenPart = TimeEntries.OpenTestPrefix;

    /// <summary>The tests with results of the site's sessions of <paramref name="day"/>, and of earlier drafts worked on that day.</summary>
    public static VisitTests Read(int siteId, DateTime day)
    {
        day = day.Date;
        var units = EquipmentManager.GetUnitsOfSite(siteId).Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
        var tests = new List<VisitTest>();
        var spans = new List<OpenTestSpan>();
        foreach (var head in TestManager.GetSessionsForSite(siteId).Where(s => s.TestDate.Date <= day && s.TestDate.Date >= day.AddDays(-31)).OrderBy(s => s.Id))
        {
            if (head.Id is not { } id || !units.TryGetValue(head.UnitId, out var unit)) continue;
            var open = TimeEntries.For(TestPhotos.Table, id).Where(e => e.Part?.StartsWith(OpenPart, StringComparison.Ordinal) == true)
                .Select(e => (Test: e.Part![OpenPart.Length..], Start: Local(e.StartedDate), End: Local(e.StartedDate).AddSeconds(e.Seconds + 1), e.AddedBy))
                .Where(e => e.Start.Date == day || e.End.Date == day).ToList();
            if (head.TestDate.Date != day && open.Count == 0) continue;
            if (TestManager.GetSession(id) is not { } session) continue;
            var label = Units.MakeModelLabel(unit) + (string.IsNullOrWhiteSpace(unit.Room) ? "" : $", room {unit.Room.Trim()}");
            var own = session.CountedResults.Select(r => new VisitTest(id, label, r.TestId, r.TestName, session.IsSigned)).ToList();
            tests.AddRange(own);
            spans.AddRange(open.Select(o => (Test: own.FirstOrDefault(t => t.TestId == o.Test), o)).Where(x => x.Test is not null)
                .Select(x => new OpenTestSpan(x.Test!, x.o.Start, x.o.End, x.o.AddedBy)));
        }
        return new VisitTests(day, tests, spans);
    }

    private static DateTime Local(DateTime utc) => (utc.Kind == DateTimeKind.Local ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToLocalTime();

    /// <summary>
    /// The test a photo taken at <paramref name="taken"/> belongs to, or null with why not. Two people testing at the same time: the test
    /// <paramref name="user"/> had open is taken, otherwise the photo is left to the user.
    /// </summary>
    public (VisitTest? Test, string? Why) At(DateTime? taken, string? user)
    {
        if (taken is not { } at) return (null, "The photo does not say when it was taken");
        if (at.Date != Day) return (null, $"Taken on {at.ToIsoDay()}, not on the day of the visit");
        var open = Spans.Where(s => s.Start <= at && at <= s.End).ToList();
        if (open.Count == 0) return (null, $"No test was open at {at.ToString("t", CultureInfo.CurrentCulture)}");
        if (open.Select(s => s.Test).Distinct().Count() > 1 && open.Where(s => s.By is not null && s.By == user).ToList() is { Count: > 0 } mine) open = mine;
        // One person's stretches touch at the moment of the change: the later one is the test that was opened then.
        var latest = open.Max(s => s.Start);
        var tests = open.Select(s => s.Test).Distinct().ToList();
        var test = tests.Select(t => t.SessionId).Distinct().Count() == 1 ? open.First(s => s.Start == latest).Test : null;
        if (test is null) return (null, "Open then: " + string.Join(" and ", tests.Select(t => t.Label)));
        return test.IsSigned ? (null, $"{test.Label} was open, but it is signed") : (test, null);
    }
}

/// <summary>A photo ready to file: written anew without the camera's notes.</summary>
public sealed record VisitPhotoFile(VisitTest Test, string FileName, byte[] Data);

/// <summary>Files a visit's photos under its tests (Q19): test photos like those added on a test's card.</summary>
public static class VisitPhotos
{
    /// <summary>The name a photo gets: its own, as a JPEG.</summary>
    public static string NameOf(string path) => Path.GetFileNameWithoutExtension(path) + ".jpg";

    /// <summary>
    /// Adds the photos in the order given and returns the new files' ids. A test signed since the dialog opened refuses them all; nothing is added
    /// then. <paramref name="added"/> hears each id as it is stored, so a failure half-way can be told and undone.
    /// </summary>
    public static IReadOnlyList<int> File(IReadOnlyList<VisitPhotoFile> photos, DateTime now, Action<VisitPhotoFile, int>? added = null)
    {
        ClientAccess.EnsureCanEdit();
        var names = new Dictionary<int, HashSet<string>>();
        foreach (var sessionId in photos.Select(p => p.Test.SessionId).Distinct())
        {
            var session = TestManager.GetSession(sessionId) ?? throw new InvalidOperationException("A test of this visit no longer exists.");
            if (session.IsSigned)
                throw new InvalidOperationException($"{photos.First(p => p.Test.SessionId == sessionId).Test.UnitLabel}: the test is signed, so no photos can be added to it.");
            names[sessionId] = RecordAttachments.For(TestPhotos.Table, sessionId).Select(f => f.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        var ids = new List<int>();
        foreach (var photo in photos)
        {
            var used = names[photo.Test.SessionId];
            var name = TestPhotos.NameFor(photo.Test.TestId, photo.FileName);
            for (var n = 2; !used.Add(name); n++)
                name = TestPhotos.NameFor(photo.Test.TestId, $"{Path.GetFileNameWithoutExtension(photo.FileName)} ({n}){Path.GetExtension(photo.FileName)}");
            var id = RecordAttachments.Add(TestPhotos.Table, photo.Test.SessionId, name, photo.Data, now);
            ids.Add(id);
            added?.Invoke(photo, id);
        }
        return ids;
    }

    /// <summary>Undo: takes the photos off again, except on a test signed since.</summary>
    public static void Remove(IEnumerable<(VisitPhotoFile Photo, int Id)> filed)
    {
        ClientAccess.EnsureCanEdit();
        var signed = 0;
        foreach (var group in filed.GroupBy(f => f.Photo.Test.SessionId))
        {
            if (TestManager.GetSession(group.Key) is not { } session) continue;
            if (session.IsSigned) signed += group.Count();
            else foreach (var (_, id) in group) RecordAttachments.Delete(id);
        }
        if (signed > 0) throw new InvalidOperationException($"{signed.Plural("photo")} stayed: the test was signed since.");
    }
}
