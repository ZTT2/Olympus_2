using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Reporting;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>One failed item a service desk email can be about: what was found, the readings behind it, and its follow-up when there is one.</summary>
public sealed record ServiceDeskFinding(string Title, string? Found, IReadOnlyList<string> Readings, string? Note, int? IssueId);

/// <summary>A photo of the test or the follow-up that can go with the email, written anew as a JPEG without the camera's notes (place, device, time).</summary>
public sealed record ServiceDeskPhoto(string Name, string From, byte[] Jpeg);

/// <summary>What a service desk email is drafted from (Q90).</summary>
public sealed record ServiceDeskSource(
    Units Unit, string SiteName, string? SiteAddress, DateTime TestDate, IReadOnlyList<ServiceDeskFinding> Findings,
    IReadOnlyList<ServiceDeskPhoto> Photos, IReadOnlyList<string> UnreadablePhotos, string? Vendor, string? Address, string? Physicist)
{
    /// <summary>The unit's service contact names no email address yet, so the one typed can be kept there.</summary>
    public bool CanKeepAddress => ServiceDeskEmail.AddressIn(Unit.ServiceContact) is null;
}

/// <summary>
/// The service desk email (Q90): a draft to the unit's vendor about a failed test or a follow-up, with the unit, its serial number, the
/// finding, the readings and the photos the user picks. Olympus sends nothing itself: the draft opens in the mail app
/// (<see cref="EmailDraftFile"/>) or the user queues it with Send later. <see cref="Log"/> then keeps it in the unit's service log.
/// No patient data may go out: <see cref="PatientDataProblem"/> refuses the plain signs of it, and the dialog asks the user to check the rest.
/// </summary>
public static partial class ServiceDeskEmail
{
    private const int PhotoQuality = 85;

    /// <summary>The source for a saved test's failed items (with their follow-ups when the test is complete).</summary>
    public static ServiceDeskSource ForSession(int sessionId)
    {
        ClientAccess.EnsureCanEdit();
        var session = TestManager.GetSession(sessionId)?.Counted() ?? throw new InvalidOperationException("That test no longer exists.");
        var unit = EquipmentManager.GetUnit(session.UnitId) ?? throw new InvalidOperationException("The unit of that test no longer exists.");
        var failed = session.Results.Where(r => r.Status == TestStatus.Fail).ToList();
        if (failed.Count == 0) throw new InvalidOperationException("This test has no failed items.");
        var issues = TestIssues.Get(unit.id).Where(i => i.SessionId == sessionId).ToList();
        return Build(unit, session.TestDate, Findings(session, failed, r => issues.FirstOrDefault(i => SameTest(i.TestId, r.TestId))?.Id), PhotosOf(session, failed));
    }

    /// <summary>The source for one follow-up: its failed result when a test raised it, else what the follow-up itself says.</summary>
    public static ServiceDeskSource ForFollowUp(int issueId)
    {
        ClientAccess.EnsureCanEdit();
        var issue = TestIssues.Get(includeResolved: true).FirstOrDefault(i => i.Id == issueId) ?? throw new InvalidOperationException("That follow-up no longer exists.");
        var unit = EquipmentManager.GetUnit(issue.UnitId) ?? throw new InvalidOperationException("The unit of that follow-up no longer exists.");
        var own = RecordAttachments.For("TestIssues", issueId).Where(f => f.IsImage).Select(f => (File: f, From: "This follow-up")).ToList();
        var session = issue.SessionId > 0 ? TestManager.GetSession(issue.SessionId)?.Counted() : null;
        var results = session?.UnitId == unit.id ? session!.Results.Where(r => SameTest(r.TestId, issue.TestId)).OrderBy(r => r.Status == TestStatus.Fail ? 0 : 1).Take(1).ToList() : [];
        if (session is not null && results.Count > 0)
            return Build(unit, session.TestDate, Findings(session, results, _ => issue.Id), own.Concat(PhotosOf(session, results)));

        var found = TestIssues.VerificationShortfall(issueId) ?? QcFound(issueId);
        return Build(unit, issue.OpenedDate.ToLocalTime(), [new ServiceDeskFinding(issue.TestName, found, [], null, issue.Id)], own);
    }

    private static bool SameTest(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>"measured 7.2 HU on 2026-12-08" for a follow-up that a QC value raised, else null.</summary>
    private static string? QcFound(int issueId) => Db.Query("""
        SELECT q.ResultValue, c.Units, q.PerformedDate FROM TestIssues i JOIN QcRecords q ON q.ID = i.QcRecordID JOIN QcChecks c ON c.ID = q.CheckID WHERE i.ID = $id
        """, r => r.Real(0) is { } value ? $"measured {value.ToString(CultureInfo.CurrentCulture)} {r.Str(1)}".TrimEnd() + (r.Date(2) is { } day ? $" on {day.ToIsoDay()}" : "") : null,
        ("$id", issueId)).FirstOrDefault();

    private static List<ServiceDeskFinding> Findings(TestSession session, IReadOnlyList<TestResult> results, Func<TestResult, int?> issueOf)
    {
        TestProtocol? protocol = null;
        ResolvedSuite? suite = null;
        try
        {
            protocol = TestReportService.ProtocolFor(session);
            if (session.SuiteVersionId is not null) suite = ReleaseManager.AssignmentFor(session)?.Resolved;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogService.Warn("The suite of the test could not be read; the service desk email shows the stored readings.", ex);
        }

        return results.Select(r =>
        {
            var facts = new FollowUpResultFacts(r.ResultValue, r.ResultUnit, r.LimitMin, r.LimitMax, r.Decimals, session.TestDate, session.TestType);
            var found = facts.MeasuredText is { } measured ? $"measured {measured}" + (facts.LimitText is { } limit ? $"; the limit is {limit}" : "") : null;
            var readings = Reporting.Blocks.TableBlocks.ReadingRows(r, protocol?.Find(r.TestId), suite).Where(x => x.Value is not ("—" or ""))
                .Select(x => $"{x.Label}: {x.Value}" + (x.Target is "" or "—" ? "" : $" (set {x.Target})")).ToList();
            return new ServiceDeskFinding(r.TestName, found, readings, r.Notes.NullIfBlank()?.Trim(), issueOf(r));
        }).ToList();
    }

    private static IEnumerable<(RecordAttachment File, string From)> PhotosOf(TestSession session, IEnumerable<TestResult> results)
    {
        if (session.Id is not { } id) return [];
        var byTest = TestPhotos.For(id);
        return results.SelectMany(r => (byTest.GetValueOrDefault(TestPhotos.KeyOf(r.TestId)) ?? []).Where(f => f.IsImage).Select(f => (f, r.TestName))).ToList();
    }

    private static ServiceDeskSource Build(Units unit, DateTime day, IReadOnlyList<ServiceDeskFinding> findings, IEnumerable<(RecordAttachment File, string From)> files)
    {
        var photos = new List<ServiceDeskPhoto>();
        var unreadable = new List<string>();
        foreach (var (file, from) in files)
        {
            var name = TestPhotos.DisplayName(file.FileName);
            if (RecordAttachments.Data(file.Id) is { } data && Clean(data) is { } jpeg) photos.Add(new ServiceDeskPhoto(name, from, jpeg));
            else unreadable.Add(name);
        }

        var site = unit.SiteID is { } siteId ? EquipmentManager.GetSite(siteId) : null;
        var address = AddressIn(unit.ServiceContact) ?? AddressOfSameMake(unit);
        return new ServiceDeskSource(unit, site?.Name.NullIfBlank() ?? "Site", AddressOf(site), day, findings, photos, unreadable,
            CompanyIn(unit.ServiceContact) ?? unit.Make.NullIfBlank()?.Trim(), address, GlobalConfig.currentUser?.DisplayName);
    }

    private static string? AddressOf(Sites? site) => site is null ? null
        : string.Join(", ", new[] { site.AddressLine1, site.AddressLine2, site.City, $"{site.State} {site.ZIP}".Trim() }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim())).NullIfBlank();

    /// <summary>The picture turned upright, scaled to fit and written anew as a JPEG, so nothing the camera wrote into the file goes out; null when it can't be read.</summary>
    internal static byte[]? Clean(byte[] picture)
    {
        try
        {
            using var bitmap = Imaging.PhonePhoto.Decode(picture);
            if (bitmap is null) return null;
            using var image = SKImage.FromBitmap(bitmap);
            using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, PhotoQuality);
            return encoded?.ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogService.Warn("A photo could not be read for the service desk email.", ex);
            return null;
        }
    }

    // ------------------------------------------------------------------ The vendor's address

    [GeneratedRegex(@"[A-Z0-9._%+\-]+@[A-Z0-9.\-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AddressPattern();

    /// <summary>The first email address in a unit's service contact ("Example Service, 555 0100, desk@example.com"), or null.</summary>
    public static string? AddressIn(string? serviceContact) =>
        serviceContact is not null && AddressPattern().Match(serviceContact) is { Success: true } m && SiteContacts.IsEmail(m.Value) ? m.Value : null;

    /// <summary>The company a service contact starts with, or null when it starts with an address or a phone number.</summary>
    public static string? CompanyIn(string? serviceContact) =>
        serviceContact?.Split([',', ';', '\n', '·'], 2)[0].Trim() is { Length: > 0 } first && !first.Contains('@') && first.Any(char.IsLetter) ? first : null;

    /// <summary>
    /// The address kept for another unit of the same make at the same site. Never one from another site: a service contact is often the
    /// hospital's own biomedical department, and this client's readings must not go to another client.
    /// </summary>
    private static string? AddressOfSameMake(Units unit) => string.IsNullOrWhiteSpace(unit.Make) || RecordMerges.KeptSite(unit.SiteID) is not { } site ? null
        : EquipmentManager.GetUnitsOfSite(site).Where(u => u.id != unit.id && string.Equals(u.Make?.Trim(), unit.Make.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => u.id).Select(u => AddressIn(u.ServiceContact)).FirstOrDefault(a => a is not null);

    /// <summary>Adds the address to the unit's service contact (read again first), when it names none yet.</summary>
    public static void KeepAddress(int unitId, string vendor, string address)
    {
        ClientAccess.EnsureCanEdit();
        var unit = EquipmentManager.GetUnit(unitId) ?? throw new InvalidOperationException("The unit no longer exists.");
        if (AddressIn(unit.ServiceContact) is not null) return;
        unit.ServiceContact = $"{unit.ServiceContact.NullIfBlank()?.Trim() ?? vendor.Trim()}, {address.Trim()}";
        if (!EquipmentManager.EditUnit(unit)) throw new InvalidOperationException("The unit could not be saved.");
    }

    // ------------------------------------------------------------------ The text

    /// <summary>"Example Optima 660, serial SN-1".</summary>
    private static string UnitText(Units unit) => ExportService.UnitLabel(unit) + (unit.SerialNumber.NullIfBlank() is { } serial ? $", serial {serial.Trim()}" : "");

    /// <summary>"Service request: Example Optima 660, serial SN-1: kVp accuracy" (or "3 findings").</summary>
    public static string Subject(ServiceDeskSource source, IReadOnlyList<ServiceDeskFinding> findings) =>
        $"Service request: {UnitText(source.Unit)}: {(findings.Count == 1 ? findings[0].Title : $"{findings.Count} findings")}";

    /// <summary>The message: the unit and where it is, each finding with its readings, and how many photos are attached.</summary>
    public static string Body(ServiceDeskSource source, IReadOnlyList<ServiceDeskFinding> findings, int photos)
    {
        var unit = source.Unit;
        var lines = new List<string> { "Hello,", "", $"We ask for service on the unit below. It did not pass {(findings.Count == 1 ? "a test" : $"{findings.Count} tests")} on {source.TestDate.ToIsoDay()}.", "" };
        void Fact(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) lines.Add($"{label}: {value.Trim()}");
        }

        Fact("Unit", ExportService.UnitLabel(unit));
        Fact("Serial number", unit.SerialNumber);
        Fact("Model number", unit.ModelNumber);
        Fact("Tube serial number", unit.TubeSerial);
        Fact("Detector serial number", unit.DetectorSerial);
        Fact("Software version", unit.SoftwareVersion);
        Fact("Site", source.SiteAddress is null ? source.SiteName : $"{source.SiteName}, {source.SiteAddress}");
        Fact("Room", string.Join(", ", new[] { unit.Location, unit.Room }.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim())));
        foreach (var finding in findings)
        {
            lines.Add("");
            lines.Add($"Finding: {finding.Title}{(finding.Found is null ? "" : $": {finding.Found}")}.");
            if (finding.Readings.Count > 0)
            {
                lines.Add("Readings:");
                lines.AddRange(finding.Readings.Select(r => "- " + r));
            }
            if (finding.Note is { } note) lines.Add($"Note: {note}");
        }

        if (photos > 0)
        {
            lines.Add("");
            lines.Add($"{photos.Plural("photo")} attached.");
        }

        lines.AddRange(["", "Please tell us when an engineer can come and what you need from us.", "", "Kind regards,"]);
        if (source.Physicist.NullIfBlank() is { } name) lines.Add(name);
        return string.Join(Environment.NewLine, lines);
    }

    [GeneratedRegex(@"\b(MRN|DOB|date of birth|accession|medical record|patient'?s?\s+(?:name|id|number|no\.?|identifier))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PatientWords();

    /// <summary>What in the subject or message looks like patient data, as the message to show, or null. It finds only the plain words; the user checks the rest.</summary>
    public static string? PatientDataProblem(params string?[] texts) =>
        texts.Select(t => PatientWords().Match(t ?? "")).FirstOrDefault(m => m.Success) is { } found
            ? $"The text has \"{found.Value}\". Take patient data out: it must not go to a vendor."
            : null;

    /// <summary>The photos under neutral names ("Photo 1.jpg"): a file's own name can hold a patient's name.</summary>
    public static IReadOnlyList<EmailAttachment> Attachments(IEnumerable<ServiceDeskPhoto> photos) =>
        photos.Select((p, i) => new EmailAttachment($"Photo {i + 1}.jpg", p.Jpeg, "image/jpeg")).ToList();

    /// <summary>The photos as one PDF, for Send later (an email it queues carries one PDF or CSV, no pictures).</summary>
    public static (string Name, byte[] Data) PhotoPdf(ServiceDeskSource source, LetterDraft draft, IReadOnlyList<ServiceDeskPhoto> photos, DateTime day) =>
        (LetterDrafts.FileName("Service request", day, source.SiteName, ExportService.UnitLabel(source.Unit)),
            LetterDrafts.Pdf(draft, day, PracticeBrandManager.LoadLetterhead(), photos.Select((p, i) => ($"Photo {i + 1}", p.Jpeg)).ToList()));

    // ------------------------------------------------------------------ The service log

    /// <summary>
    /// Keeps the email in the unit's service log. A finding whose follow-up already has an open service call gets a line in that call;
    /// the others share one new call, opened today and linked to their follow-ups. Returns the calls written.
    /// </summary>
    public static IReadOnlyList<int> Log(ServiceDeskSource source, IReadOnlyList<ServiceDeskFinding> findings, string vendor, string how, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        var unitId = source.Unit.id!.Value;
        var issues = TestIssues.Get(unitId, includeResolved: true).ToDictionary(i => i.Id);
        var calls = ServiceCalls.GetByIds(issues.Values.Where(i => i.ServiceCallId is not null).Select(i => i.ServiceCallId!.Value));
        ServiceCall? OpenCall(ServiceDeskFinding f) => f.IssueId is { } id && issues.GetValueOrDefault(id)?.ServiceCallId is { } callId && calls.GetValueOrDefault(callId) is { IsOpen: true } call ? call : null;

        var written = new List<int>();
        foreach (var group in findings.Select(f => (Finding: f, Call: OpenCall(f))).Where(x => x.Call is not null).GroupBy(x => x.Call!.Id))
        {
            var call = group.First().Call!;
            ServiceCalls.Update(call.Id, call.OpenedDate, null, call.Vendor, $"{call.Description.NullIfBlank()}\n{Entry(group.Select(x => x.Finding).ToList(), how)}".Trim());
            written.Add(call.Id);
        }

        var fresh = findings.Where(f => OpenCall(f) is null).ToList();
        if (fresh.Count > 0)
            written.Add(ServiceCalls.Add(unitId, now.Date, null, vendor, Entry(fresh, how), fresh.Select(f => f.IssueId).OfType<int>().Where(issues.ContainsKey).Distinct().ToList()));
        return written;
    }

    private static string Entry(IReadOnlyList<ServiceDeskFinding> findings, string how) =>
        $"{how}: {string.Join("; ", findings.Select(f => f.Found is null ? f.Title : $"{f.Title} ({f.Found})"))}";
}
