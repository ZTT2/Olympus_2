using System.Globalization;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The expiring link (Q87, Q91): a secret address that staff give to a person without an account. One link is for one record and one
/// purpose, has an end date and can be revoked. The link itself is kept by the sync service only (never synced); the app makes, lists and
/// revokes links through the service. The secret stands after the # of the address, so no server and no log on the way ever sees it.
/// </summary>
public static class ExpiringLinks
{
    /// <summary>The practice setting that turns the feature on (<see cref="IsOnValue"/>); administrators only, off until one turns it on.</summary>
    public const string SettingKey = "ExpiringLinksEnabled";

    /// <summary>
    /// A value that turns the feature on, another one each time: off and on again before a sync then still reaches the service as a change, so
    /// every link from before has ended.
    /// </summary>
    public static string NewOnValue() => "1-" + Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));

    public static bool IsOnValue(string? value) => value is "1" || value?.StartsWith("1-", StringComparison.Ordinal) == true;

    /// <summary>One signed test report as a PDF (Q87), and one service engineer's fix of one follow-up (Q91).</summary>
    public const string Report = "Report", EngineerFix = "EngineerFix";

    /// <summary>The <c>AuditLog</c> entity of a link: made, opened, file opened, answered, revoked.</summary>
    public const string AuditEntity = "ExpiringLink";

    public const int DefaultDays = 14, MaxDays = 30;

    /// <summary>The most times a link opens its page or its file; after that it has ended.</summary>
    public const int MaxOpens = 200;

    /// <summary>The largest report PDF a link gives.</summary>
    public const long MaxReportBytes = 30L * 1024 * 1024;

    /// <summary>The longest problem text a physicist shows to an engineer.</summary>
    public const int MaxProblemLength = 2000;

    /// <summary>The path of the page every link opens; the secret follows after a #.</summary>
    public const string Path = "/link";

    public static bool IsPurpose(string? purpose) => purpose is Report or EngineerFix;

    /// <summary>The address to give to the person.</summary>
    public static string Address(Uri service, string token) => new Uri(service, Path).AbsoluteUri + "#" + token;
}

/// <summary>Why a link no longer works, as the link list says it (the person who opens it is never told).</summary>
public static class LinkEnd
{
    public const string Off = "Off", Revoked = "Revoked", Expired = "Expired", Answered = "Answered", OpenedTooOften = "OpenedTooOften", Restored = "Restored",
        MakerEnded = "MakerEnded", RecordGone = "RecordGone", ReportChanged = "ReportChanged", FollowUpResolved = "FollowUpResolved", FollowUpMoved = "FollowUpMoved", FileGone = "FileGone";

    /// <summary>The text for the list; null for a link that works.</summary>
    public static string? Text(string? reason) => reason switch
    {
        null => null,
        Off => "Links were turned off",
        Revoked => "Revoked",
        Expired => "Past its end date",
        Answered => "Answered",
        OpenedTooOften => "Opened too many times",
        Restored => "The sync server was restored",
        MakerEnded => "The account that made it can not sign in",
        RecordGone => "The record was deleted",
        ReportChanged => "The report was changed or is no longer signed",
        FollowUpResolved => "The follow-up is resolved",
        FollowUpMoved => "The follow-up is now about another test, unit or site",
        FileGone => "The file is gone",
        _ => "Ended"
    };
}

/// <summary>
/// Staff ask for a link. <see cref="FileSha256"/>: the report PDF, already in the file store. <see cref="Problem"/>: the text the engineer sees.
/// <see cref="RecordSeq"/>: the change number of the record that the PDF was made from; a report link needs it, and the service refuses another one.
/// </summary>
public sealed record CreateLinkRequest(string? Purpose, string? RecordUid, int? Days = null, string? FileSha256 = null, string? Problem = null, long? RecordSeq = null);

/// <summary>The new link. <see cref="Token"/> is given here only; the service keeps its hash.</summary>
public sealed record CreatedLink(string Uid, string Token, DateTimeOffset ExpiresAt);

/// <summary>A link in the list. <see cref="End"/> is null while it works (<see cref="LinkEnd"/>).</summary>
public sealed record LinkInfo(string Uid, string Purpose, string RecordUid, string Title, string MadeBy, DateTimeOffset MadeAt, DateTimeOffset ExpiresAt,
    int Opens, int FileOpens, DateTimeOffset? LastOpenedAt, string? End);

/// <summary>
/// The table of what service engineers answered through a link (Q91, <c>EngineerFixes</c>). Only the sync service writes a row. The answer
/// is a proposal: a staff account accepts or dismisses it once, and changes nothing else of it. It names its follow-up and unit by Uid as
/// text, so a delete of either leaves the answer as it was.
/// </summary>
public static class EngineerFixes
{
    public const string Table = "EngineerFixes", AuditEntity = "EngineerFix";

    /// <summary>The first catalogue with the table.</summary>
    public const int FirstCatalogue = 76;

    public const string New = "New", Accepted = "Accepted", Dismissed = "Dismissed";

    /// <summary>The columns a staff account sets when it decides; every other column stays as the engineer sent it.</summary>
    public static IReadOnlyList<string> DecisionColumns { get; } = ["State", "DecidedBy", "DecidedDate", "DecisionNote", "ServiceCallUid"];

    public const int MaxNameLength = 100, MaxWorkLength = 4000, MaxPartsLength = 1000, MaxNoteLength = 1000;

    /// <summary>The largest service report an engineer adds (one file inside a row, <see cref="SyncPayload.MaxBlobColumnBytes"/>).</summary>
    public const long MaxFileBytes = SyncPayload.MaxBlobColumnBytes;

    public static bool Covers(string? table) => string.Equals(table, Table, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The file name for the bytes, by what they are and not by the name that came with them: <c>service-report.pdf</c>, <c>.jpg</c> or
    /// <c>.png</c>; null for anything else.
    /// </summary>
    public static string? FileNameFor(ReadOnlySpan<byte> data) =>
        IsPdf(data) ? "service-report.pdf"
        : data.Length > 4 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF && data[^2] == 0xFF && data[^1] == 0xD9 ? "service-report.jpg"
        : data.Length > 20 && data[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) && data.Slice(12, 4).SequenceEqual("IHDR"u8) ? "service-report.png"
        : null;

    /// <summary>Starts as a PDF and has a PDF's end mark in its last 1,024 bytes.</summary>
    public static bool IsPdf(ReadOnlySpan<byte> data) =>
        data.Length > 20 && data[..5].SequenceEqual("%PDF-"u8) && data[^Math.Min(1024, data.Length)..].LastIndexOf("%%EOF"u8) >= 0;

    /// <summary>
    /// Text from outside as it is kept: no control or direction characters, line breaks as \n (or spaces on a one-line field), trimmed and cut
    /// at <paramref name="max"/>. It is always plain text.
    /// </summary>
    public static string Plain(string? text, int max, bool lines = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var kept = new System.Text.StringBuilder(Math.Min(text.Length, max));
        foreach (var rune in text.Replace("\r\n", "\n").Replace('\r', '\n').EnumerateRunes())
        {
            if (kept.Length + rune.Utf16SequenceLength > max) break;
            if (rune.Value == '\n') kept.Append(lines ? '\n' : ' ');
            else if (rune.Value == '\t') kept.Append(' ');
            else if (rune != System.Text.Rune.ReplacementChar && System.Text.Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format
                         or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
                kept.Append(rune.ToString());
        }

        return kept.ToString().Trim();
    }
}
