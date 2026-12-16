using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Files;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.Links;

/// <summary>What a working link shows. <see cref="Unit"/> and <see cref="Problem"/> for an engineer's link, <see cref="ReportTitle"/> for a report's.</summary>
public sealed record OpenedLink(ExpiringLinkRow Link, string Practice, string? ReportTitle, LinkUnit? Unit);

/// <summary>What a service engineer sent, already cleaned (<see cref="EngineerFixes.Plain"/>) and checked.</summary>
public sealed record FixAnswer(string Name, string Company, string Work, string Parts, DateOnly Date, byte[]? File, string? FileName);

public enum AnswerResult { Accepted, Ended, NoRoom }

/// <summary>
/// The expiring links (Q87, Q91): made, listed and revoked by staff, used by anyone who holds the secret. Each change of a link is one write
/// transaction with its <c>AuditLog</c> row, which numbers a change, so a restore of the service is seen (<see cref="ServiceMarker"/>) and
/// ends every older link. An engineer's answer, its file and the end of the link are one transaction too: one answer wins.
/// </summary>
public sealed class LinkService(IRowStore store, AccountStore accounts, BlobStore blobs, ServiceMarker marker, DataPaths paths, IOptions<SyncOptions> options, TimeProvider time, ILogger<LinkService> log)
{
    /// <summary>Who wrote a row that came through a link.</summary>
    public const string ChangedBy = "Expiring link";

    public const int MaxLinksPerAccount = 200, MaxLinks = 2000;

    /// <summary>The most answers, and bytes of their files, that wait for a decision in the whole service.</summary>
    public const int MaxWaiting = 200;
    public const long MaxWaitingBytes = 100L * 1024 * 1024;

    /// <summary>No answer is taken when the data volume would have less than this left, with the files that wait in the store and in each nightly copy.</summary>
    public long MinFreeBytes { get; set; } = 1024L * 1024 * 1024;

    /// <summary>Called each time an answer has taken its place and before its fields are read. Null in the service: a test waits for it instead of for a time.</summary>
    public Action? AnswerHasPlace { get; set; }

    /// <summary>How long an ended link stays in the list.</summary>
    private static readonly TimeSpan ListedFor = TimeSpan.FromDays(90);

    // ------------------------------------------------------------------ staff

    public (CreatedLink? Link, int Status, string? Error) Create(AuthContext auth, CreateLinkRequest request)
    {
        var now = time.GetUtcNow();
        var account = auth.Account;
        if (!LinkRules.MayMake(account, now)) return (null, 403, "forbidden");
        if (!LinkRules.IsOn(store.Find)) return (null, 403, "links_off");   // again in the transaction below
        if (!ExpiringLinks.IsPurpose(request.Purpose) || !SyncUid.IsValid(request.RecordUid)) return (null, 400, "invalid_request");
        var days = request.Days ?? ExpiringLinks.DefaultDays;
        if (days is < 1 or > ExpiringLinks.MaxDays) return (null, 400, "invalid_request");
        var isReport = request.Purpose == ExpiringLinks.Report;
        var problem = isReport ? null : EngineerFixes.Plain(request.Problem, ExpiringLinks.MaxProblemLength, lines: true);
        if (problem is { Length: 0 }) return (null, 400, "invalid_request");
        if (isReport)
        {
            if (request.RecordSeq is null) return (null, 400, "invalid_request");
            if (!BlobStore.IsValidHash(request.FileSha256) || blobs.Missing([request.FileSha256!]).Count > 0) return (null, 409, "missing_file");
            if (!IsReportFile(request.FileSha256!)) return (null, 400, "not_a_pdf");
        }

        var token = ExpiringLinkRow.NewToken();
        using var w = store.BeginWrite();
        if (LinkRules.OnSince(w.Find) is not { } onSince) return (null, 403, "links_off");
        if (LinkRules.RecordProblem(request.Purpose!, request.RecordUid!, null, w.Find) is { } refusal)
            return (null, 409, refusal switch { LinkEnd.RecordGone => "record_gone", LinkEnd.ReportChanged => "report_not_signed", _ => "follow_up_resolved" });
        // The PDF was made from another version of the test: its readings are not those of the report the link would stand for.
        if (request.RecordSeq is { } seq && seq != w.Find(request.RecordUid!)!.Seq) return (null, 409, "record_changed");
        // The service can't look into a PDF, but a file that a record names (a site's document) is no report made for this link.
        if (isReport && w.IsFileNamed(request.FileSha256!)) return (null, 409, "file_in_use");
        var working = w.LinksEndingAfter(now).Where(l => l.RevokedAt is null && l.UsedAt is null).ToList();
        if (working.Count >= MaxLinks || working.Count(l => l.MadeByAccount == account.AccountUid) >= MaxLinksPerAccount) return (null, 409, "too_many_links");

        var record = w.Find(request.RecordUid!)!;
        var link = new ExpiringLinkRow(SyncUid.New(), ExpiringLinkRow.Hash(token), request.Purpose!, record.Uid, LinkRules.MarkOf(request.Purpose!, record, w.Find),
            TitleOf(request.Purpose!, record, w.Find), isReport ? request.FileSha256 : null, problem, account.AccountUid, NameOf(account, w.Find), now, now.AddDays(days),
            marker.RestoreId, onSince);
        w.PutLink(link);
        Audit(w, link, "Created", null, $"{link.Title}; ends {ClientWrites.Stamp(link.ExpiresAt)}", account.Username, now);
        w.Commit();
        return (new CreatedLink(link.Uid, token, link.ExpiresAt), 200, null);
    }

    /// <summary>The links of the practice, newest first: the working ones and those that ended in the last 90 days.</summary>
    public IReadOnlyList<LinkInfo> List(string? recordUid)
    {
        var now = time.GetUtcNow();
        var makers = new Dictionary<string, Account?>(StringComparer.Ordinal);
        return store.LinksEndingAfter(now - ListedFor).Where(l => recordUid is null || l.RecordUid == recordUid).Select(l =>
        {
            if (!makers.TryGetValue(l.MadeByAccount, out var maker)) makers[l.MadeByAccount] = maker = accounts.FindByUid(l.MadeByAccount);
            return new LinkInfo(l.Uid, l.Purpose, l.RecordUid, l.Title, l.MadeByName, l.MadeAt, l.ExpiresAt, l.Opens, l.FileOpens, l.LastOpenedAt,
                LinkRules.EndOf(l, store.Find, maker, marker.RestoreId, now));
        }).ToList();
    }

    /// <summary>Ends a link at once. Any staff account may: it takes access away, and the maker may be on leave. False for one that does not exist.</summary>
    public bool Revoke(Account account, string uid)
    {
        var now = time.GetUtcNow();
        using var w = store.BeginWrite();
        if (w.FindLink(uid) is not { } link) return false;
        if (link.RevokedAt is not null) return true;
        w.PutLink(link with { RevokedAt = now, RevokedBy = account.AccountUid });
        Audit(w, link, "Deleted", link.Title, "Revoked", account.Username, now);
        w.Commit();
        return true;
    }

    // ------------------------------------------------------------------ whoever holds the secret

    /// <summary>The working link with this secret, or null for every other case alike. Counts nothing.</summary>
    public OpenedLink? Find(string? token)
    {
        if (!ExpiringLinkRow.IsTokenShape(token)) return null;
        var hash = ExpiringLinkRow.Hash(token!);
        return store.FindLinkByHash(hash) is { } link && SameHash(link.TokenHash, hash) ? Working(link, store.Find) : null;
    }

    /// <summary>True when the secret is one of a link, also an ended one: only an unknown one counts as a guess.</summary>
    public bool IsKnown(string? token) => ExpiringLinkRow.IsTokenShape(token) && store.FindLinkByHash(ExpiringLinkRow.Hash(token!)) is not null;

    /// <summary>How long after an answer a second send is told that one was received: a double click on Send is no refused answer.</summary>
    private static readonly TimeSpan JustNow = TimeSpan.FromMinutes(2);

    /// <summary>True when the engineer's link with this secret took its answer a moment ago. Only who holds the secret can ask.</summary>
    public bool WasAnsweredJustNow(string? token) =>
        ExpiringLinkRow.IsTokenShape(token) && store.FindLinkByHash(ExpiringLinkRow.Hash(token!)) is { RevokedAt: null, UsedAt: { } used } && time.GetUtcNow() - used < JustNow;

    /// <summary>Counts one view of the page (or of the file) and gives what it shows; null when the link has ended meanwhile.</summary>
    public OpenedLink? Open(string? token, bool file)
    {
        if (Find(token) is not { } found || (file && found.Link.Purpose != ExpiringLinks.Report)) return null;
        var now = time.GetUtcNow();
        using var w = store.BeginWrite();
        if (w.FindLink(found.Link.Uid) is not { } link || Working(link, w.Find) is not { } opened) return null;
        link = link with { Opens = link.Opens + (file ? 0 : 1), FileOpens = link.FileOpens + (file ? 1 : 0), LastOpenedAt = now };
        w.PutLink(link);
        Audit(w, link, "Opened", null, file ? "PDF opened" : "Page opened", ChangedBy, now);
        w.Commit();
        return opened with { Link = link };
    }

    /// <summary>The report PDF of an opened link; null when the store lost it.</summary>
    public Stream? ReportFile(OpenedLink opened) => opened.Link is { Purpose: ExpiringLinks.Report, FileSha256: { } sha } ? blobs.OpenRead(sha) : null;

    /// <summary>
    /// Keeps the engineer's answer as a row of <c>EngineerFixes</c> with its file, and ends the link. The follow-up and the unit do not
    /// change. A second answer, also one sent at the same moment, finds the link answered.
    /// </summary>
    public AnswerResult Answer(string? token, FixAnswer answer)
    {
        if (Find(token) is not { Link.Purpose: ExpiringLinks.EngineerFix } found) return AnswerResult.Ended;
        var now = time.GetUtcNow();
        using var w = store.BeginWrite();
        if (w.FindLink(found.Link.Uid) is not { } link || Working(link, w.Find) is not { } opened) return AnswerResult.Ended;
        var waiting = w.WaitingLinkAnswers();
        var bytes = answer.File?.LongLength ?? 0;
        if (waiting.Count >= MaxWaiting || waiting.Bytes + bytes > MaxWaitingBytes || FreeBytes() - Needed(waiting.Bytes + bytes) < MinFreeBytes)
        {
            log.LogWarning("An answer through an expiring link was not taken: {Count} answers with {Bytes} bytes wait, or the volume is nearly full.", waiting.Count, waiting.Bytes);
            return AnswerResult.NoRoom;
        }

        var issue = w.Find(link.RecordUid)!;
        var uid = SyncUid.New();
        Put(w, EngineerFixes.Table, uid, new JsonObject
        {
            ["TestIssueUid"] = issue.Uid,
            ["UnitUid"] = opened.Unit?.Uid,
            ["LinkUid"] = link.Uid,
            ["FollowUp"] = LinkRules.Text(LinkRules.RowOf(issue), "TestName") ?? "",
            ["UnitLabel"] = opened.Unit?.Label ?? "",
            ["ProblemText"] = link.Problem,
            ["AskedBy"] = link.MadeByName,
            ["EngineerName"] = answer.Name,
            ["Company"] = answer.Company,
            ["WorkDone"] = answer.Work,
            ["Parts"] = answer.Parts,
            ["FixDate"] = answer.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["FileName"] = answer.File is null ? null : answer.FileName,
            ["ReceivedDate"] = ClientWrites.Stamp(now),
            ["State"] = EngineerFixes.New,
            ["DecidedBy"] = null,
            ["DecidedDate"] = null,
            ["DecisionNote"] = null,
            ["ServiceCallUid"] = null
        }, now);
        if (answer.File is { } file)
            Put(w, "RecordAttachments", SyncUid.New(), new JsonObject
            {
                ["EntityTable"] = EngineerFixes.Table,
                ["EntityUid"] = uid,
                ["FileName"] = answer.FileName,
                ["Data"] = new JsonObject { ["blob"] = Convert.ToBase64String(file) },
                ["AddedDate"] = now.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ["AddedBy"] = ChangedBy
            }, now);
        w.PutLink(link with { UsedAt = now, AnswerUid = uid, AnswerBytes = bytes });
        Audit(w, link, "Changed", null, "Answered" + (answer.File is null ? "" : " with a file"), ChangedBy, now);
        AuditRow(w, EngineerFixes.AuditEntity, uid, "Created", null, $"{answer.Name}{(answer.Company.Length == 0 ? "" : ", " + answer.Company)}", ChangedBy, now);
        w.Commit();
        return AnswerResult.Accepted;
    }

    // ------------------------------------------------------------------ shared

    private OpenedLink? Working(ExpiringLinkRow link, Func<string, StoredRow?> find)
    {
        if (LinkRules.EndOf(link, find, accounts.FindByUid(link.MadeByAccount), marker.RestoreId, time.GetUtcNow()) is not null) return null;
        var record = find(link.RecordUid)!;
        return link.Purpose == ExpiringLinks.Report
            ? new OpenedLink(link, PracticeName(), link.Title, null)
            : new OpenedLink(link, PracticeName(), null, LinkRules.UnitOf(record, find));
    }

    private static bool SameHash(string stored, string given) =>
        System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(stored), System.Text.Encoding.ASCII.GetBytes(given));

    private bool IsReportFile(string sha256)
    {
        using var stream = blobs.OpenRead(sha256);
        if (stream is null || stream.Length is < 100 or > ExpiringLinks.MaxReportBytes) return false;
        // The start and the end say whether it is a PDF; the rest is not read.
        var ends = new byte[16 + 1024];
        stream.ReadExactly(ends, 0, 16);
        var tail = (int)Math.Min(1024, stream.Length - 16);
        stream.Seek(-tail, SeekOrigin.End);
        stream.ReadExactly(ends, 16, tail);
        return EngineerFixes.IsPdf(ends.AsSpan(0, 16 + tail));
    }

    private string PracticeName() =>
        store.LiveRows("PracticeBrand").Select(r => LinkRules.Text(LinkRules.RowOf(r), "Name")).FirstOrDefault(n => n is not null) ?? "Medical physics";

    /// <summary>"Providence · GE Revolution CT · S/N 1 · Annual · 2026-11-08" for a report; the follow-up's name before the unit for an engineer.</summary>
    private static string TitleOf(string purpose, StoredRow record, Func<string, StoredRow?> find)
    {
        var row = LinkRules.RowOf(record);
        var unit = LinkRules.UnitOf(record, find)?.Label;
        var date = LinkRules.Text(row, "TestDate");
        string?[] parts = purpose == ExpiringLinks.Report
            ? [unit, LinkRules.Text(row, "TestType"), date is { Length: >= 10 } ? date[..10] : date]
            : [LinkRules.Text(row, "TestName"), unit];
        return EngineerFixes.Plain(string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p))), 300);
    }

    private static string NameOf(Account account, Func<string, StoredRow?> find) =>
        account.UserUid is { } uid && find(uid) is { Deleted: false } user ? ClientWrites.DisplayName(LinkRules.RowOf(user)) : account.Username;

    /// <summary>The space files take as text in the row store, and again in each nightly copy of it on the same volume.</summary>
    private long Needed(long fileBytes) => fileBytes * 4 / 3 * (1 + Math.Max(1, options.Value.BackupsToKeep));

    private long FreeBytes()
    {
        try
        {
            return new DriveInfo(Path.GetFullPath(paths.Root)).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            log.LogWarning(e, "The free space of the data volume could not be read.");
            return long.MaxValue;
        }
    }

    private static void Audit(IRowWriter w, ExpiringLinkRow link, string action, string? before, string? after, string by, DateTimeOffset now) =>
        AuditRow(w, ExpiringLinks.AuditEntity, null, action, before, after, by, now, link.Purpose + " link " + link.Uid);

    private static void AuditRow(IRowWriter w, string entity, string? uid, string action, string? before, string? after, string by, DateTimeOffset now, string? field = null) =>
        Put(w, "AuditLog", SyncUid.New(), new JsonObject
        {
            ["At"] = now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            ["UserName"] = by,
            ["Entity"] = entity,
            ["Action"] = action,
            ["Field"] = field,
            ["OldValue"] = before,
            ["NewValue"] = after,
            ["EntityUid"] = uid
        }, now);

    /// <summary>Writes a new row as a push would: the derived columns and a new <c>Seq</c>.</summary>
    private static void Put(IRowWriter w, string tableName, string uid, JsonObject row, DateTimeOffset now)
    {
        var table = SyncSchema.Find(tableName)!;
        var payload = SyncPayload.Compose(table, row, null);
        w.Put(new StoredRow(table.Name, uid, w.AllocateSeq(), RowDerivation.SiteUid(w, table, uid, row), RowDerivation.ParentUid(table, row), AccessRules.OwnerOf(table, uid, row),
            RowDerivation.VisibleVia(table, row), RowDerivation.NaturalKey(table, row), RowDerivation.ClientVisible(w, table, row), false, null, SyncPayload.Hash(payload),
            SyncPayload.Canonical(payload), now, now, ChangedBy, "link"), null);
    }
}
