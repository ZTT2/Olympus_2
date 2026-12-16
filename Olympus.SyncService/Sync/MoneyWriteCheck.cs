using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to the tables of agreements and money (QoL D3). Agreements, price lists, quotes and invoices are
/// written by administrators only. A quote or an invoice gets its number here, when the service accepts it as issued
/// (<see cref="GiveNumber"/>): pushes are one after the other, so two computers never get the same number. A number that a
/// computer sends with an issued document is kept or refused, never replaced: the client may have the document already. An issued
/// document is locked (<see cref="MoneyDocuments"/>): a mark (sent, paid, void, accepted) comes once, a correction is a credit note or a
/// void with a reason, and an edit made on an older version never takes a mark back (<see cref="MoneyDocuments.KeepMarks"/>). A visit is on one live
/// invoice only. A visit's expenses are written by their own account or an administrator. Work outside an agreement and replacement plans
/// are written by every staff account. No client or trainee account writes any of these.
/// </summary>
public static class MoneyWriteCheck
{
    /// <summary>The longest free text of a reason or a note.</summary>
    public const int MaxText = 4000;

    private static readonly string[] ExpenseKinds = ["Parking", "Hotel", "Meal", "Other"];

    public static bool Covers(string table) => MoneyTables.Covers(table);

    private static bool Is(string table, string name) => string.Equals(table, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Who may write the row at all, whatever it says (the document rules are <see cref="Problem"/>'s).</summary>
    public static bool Allows(Account account, string table, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows)
    {
        // The first administrator of a service has no Users row until the founding computer sends it, so only its own expenses need one.
        if (!AccessLevel.IsStaff(account.AccessLevel) || rows is null) return false;
        var administrator = account.AccessLevel == AccessLevel.Administrator;
        var row = SyncPayload.Row(merged);
        if (Is(table, MoneyTables.OutsideWork)) return Text(row, "Reason") is { Length: <= MaxText } && Text(row, "Kind") is "Visit" or "Test" && MoneyMath.IsDay(Text(row, "VisitDate"));
        if (Is(table, MoneyTables.ReplacementPlans)) return PlanIsSound(row);
        if (!Is(table, MoneyTables.Expenses)) return administrator;

        var owner = SyncPayload.LinkUid(row, "UserID");
        if (!ExpenseIsSound(row)) return false;
        if (owner is not null && owner == account.UserUid) return stored is null || stored.OwnerUid == owner || administrator;
        if (!administrator) return false;
        // An administrator corrects anybody's, keeps the cost of an account that goes (no owner), and never moves one to another account.
        if (owner is null) return stored is not null || Text(row, "PersonName") is not null;
        return (stored is null || stored.OwnerUid == owner) && rows.FindHead(owner) is { Deleted: false, Table: "Users" };
    }

    /// <summary>True when the delete is an administrator's, or of the account's own expense, or of a row any staff account writes.</summary>
    public static bool MayDelete(Account account, string table, StoredRow stored, IReadOnlySet<string>? deletedWith)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel)) return false;
        if (IsLocked(stored)) return false;
        if (account.AccessLevel == AccessLevel.Administrator || Is(table, MoneyTables.OutsideWork)) return true;
        if (Is(table, MoneyTables.ReplacementPlans)) return stored.ParentUid is { } unit && deletedWith?.Contains(unit) == true;
        return Is(table, MoneyTables.Expenses) && account.UserUid is { } me && stored.OwnerUid == me;
    }

    /// <summary>An issued quote or invoice: nobody deletes it, administrators included.</summary>
    public static bool IsLocked(StoredRow stored) =>
        MoneyDocuments.Covers(stored.Table) && !stored.Deleted && MoneyDocuments.IsIssued(RowOf(stored));

    /// <summary>The links that hold a site or health system in place: its agreements, quotes and invoices stay on record (archive it instead).</summary>
    public static IReadOnlyList<RequiredLink> LinksTo(string table) => table switch
    {
        "Sites" =>
        [
            new RequiredLink(MoneyTables.Agreements, null, "SiteID"), new RequiredLink(MoneyTables.Quotes, null, "SiteID"), new RequiredLink(MoneyTables.Quotes, "QuoteLines", "SiteID"),
            new RequiredLink(MoneyTables.Invoices, null, "SiteID"), new RequiredLink(MoneyTables.Invoices, "InvoiceLines", "SiteID")
        ],
        "HealthSystems" =>
        [
            new RequiredLink(MoneyTables.Agreements, null, "HealthSystemID"), new RequiredLink(MoneyTables.Quotes, null, "HealthSystemID"),
            new RequiredLink(MoneyTables.Invoices, null, "HealthSystemID")
        ],
        _ => []
    };

    /// <summary>
    /// Before the rules and the hash: a mark on an issued document keeps its locked columns, links and lines as they are stored, also when a linked record
    /// is gone or merged on the sending computer. An edit made on an older version keeps the marks the service holds, and the renewal of an agreement:
    /// true when the push would have changed one, so the sender gets the record back with its next pull (as <see cref="KeptColumns"/>).
    /// </summary>
    public static bool KeepMarks(IRowWriter w, string table, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, long? baseSeq)
    {
        if (stored is not { Deleted: false } || storedPayload is null) return false;
        var before = SyncPayload.Row(storedPayload);
        var older = baseSeq != stored.Seq;
        var renewal = false;
        // A renewal moves the end date; an edit that still has the date from before it does not undo the renewal.
        if (older && Is(table, MoneyTables.Agreements) && Text(SyncPayload.Row(merged), "EndDate") is { } end && end != Text(before, "EndDate") && w.HadValue(stored.Uid, "EndDate", end))
        {
            SyncPayload.Row(merged)["EndDate"] = before["EndDate"]?.DeepClone();
            renewal = true;
        }

        if (!MoneyDocuments.Covers(table) || !MoneyDocuments.IsIssued(before)) return renewal;
        var sent = older ? merged.DeepClone() : null;
        MoneyDocuments.KeepContent(table, merged, storedPayload);
        if (older) MoneyDocuments.KeepMarks(table, SyncPayload.Row(merged), before);
        return sent is not null && !JsonNode.DeepEquals(sent, merged);
    }

    /// <summary>
    /// Why the service can't take the quote or invoice (<see cref="ChangeReason"/>), or null: a locked document that changed, a mark taken
    /// back, a document that is not whole, a visit that is on another invoice, or a credit for more than is left of its invoice.
    /// </summary>
    public static (string Reason, string? OtherUid)? Problem(IRowWriter w, string table, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload)
    {
        if (Is(table, MoneyTables.Agreements) || Is(table, MoneyTables.Prices)) return AgreementIsSound(table, merged) ? null : (ChangeReason.Invalid, null);
        if (!MoneyDocuments.Covers(table)) return null;
        var row = SyncPayload.Row(merged);
        var before = storedPayload is null ? null : SyncPayload.Row(storedPayload);
        if (before is not null && MoneyDocuments.IsIssued(before))
        {
            if (!MoneyDocuments.SameContent(table, merged, storedPayload!) || !MarksAllowed(table, row, before)) return (ChangeReason.Forbidden, null);
            if (MoneyDocuments.NumberOf(row) is { } sent && sent != MoneyDocuments.NumberOf(before)) return (ChangeReason.Forbidden, null);
        }

        if (MoneyDocuments.Problem(table, merged) is not null) return (ChangeReason.Invalid, null);
        if (Is(table, MoneyTables.Quotes)) return null;
        if (MoneyDocuments.StateOf(row) != MoneyDocuments.Void && BillsArchivedSite(w, merged, storedPayload)) return (ChangeReason.Invalid, null);
        return Text(row, "Kind") == MoneyDocuments.CreditKind ? CreditProblem(w, uid, merged, row, before) : InvoiceProblem(w, uid, merged, row, before);
    }

    /// <summary>True when the document has a line for a visit at an archived site that it did not have before (Q75): the archive closed the client.</summary>
    private static bool BillsArchivedSite(IRowWriter w, JsonObject merged, JsonObject? storedPayload)
    {
        var known = storedPayload is null ? [] : VisitsOf(w, storedPayload);
        return VisitsOf(w, merged).Any(v => !known.Contains(v) && ArchivedSites.Is(w.Find, v.Site));
    }

    /// <summary>
    /// The state goes forward only, and what a void, a decision or the planned work says stays as it is. The sent day and the payment mark may
    /// be corrected or taken off by an administrator who saw the latest version (<see cref="KeepMarks"/> covers every other).
    /// </summary>
    private static bool MarksAllowed(string table, JsonObject row, JsonObject before)
    {
        var (was, now) = (MoneyDocuments.StateOf(before), MoneyDocuments.StateOf(row));
        if (was != now && (was != MoneyDocuments.Issued || now == MoneyDocuments.Draft)) return false;
        foreach (var group in MoneyDocuments.MarksOf(table))
        {
            if (group[0] is "VoidedDate" or "DecidedDate" or "PlannedDate" && Text(before, group[0]) is not null && group.Any(c => Text(row, c) != Text(before, c))) return false;
        }
        return true;
    }

    private static (string, string?)? InvoiceProblem(IRowWriter w, string uid, JsonObject merged, JsonObject row, JsonObject? before)
    {
        if (MoneyDocuments.StateOf(row) == MoneyDocuments.Void)
            return before is null || MoneyDocuments.StateOf(before) == MoneyDocuments.Void || CreditsOf(w, uid).All(c => c.Uid == uid) ? null : (ChangeReason.Forbidden, null);
        // Only a mark: what the document bills was checked when it was issued, and a merge of sites or a new invoice after a credit came later.
        if (before is not null && MoneyDocuments.IsIssued(before)) return null;
        return BilledElsewhere(w, uid, merged) is { } other ? (ChangeReason.Duplicate, other) : null;
    }

    /// <summary>Another live invoice (not void, not credited in full) that bills one of the same visits; a merged site counts as the one it went into (Q72).</summary>
    private static string? BilledElsewhere(IRowWriter w, string uid, JsonObject merged)
    {
        var visits = VisitsOf(w, merged);
        if (visits.Count == 0) return null;
        foreach (var candidate in w.LiveNaming(MoneyTables.Invoices, "InvoiceLines", "VisitDate", visits.Select(v => v.Day).Distinct(StringComparer.Ordinal).ToList()))
        {
            if (candidate == uid || w.Find(candidate) is not { Deleted: false } other) continue;
            var payload = JsonNode.Parse(other.Payload)!.AsObject();
            var fields = SyncPayload.Row(payload);
            if (Text(fields, "Kind") != MoneyDocuments.InvoiceKind || MoneyDocuments.StateOf(fields) == MoneyDocuments.Void) continue;
            if (!VisitsOf(w, payload).Overlaps(visits)) continue;
            if (MoneyDocuments.IsIssued(fields) && CreditedInFull(w, candidate, payload)) continue;
            return candidate;
        }
        return null;
    }

    private static HashSet<(string Site, string Day)> VisitsOf(IRowWriter w, JsonObject payload) =>
        MoneyDocuments.VisitsOf(payload).Select(v => (MergedRecords.Resolve(w.Find, v.SiteUid), v.Day)).ToHashSet();

    private static bool CreditedInFull(IRowWriter w, string invoice, JsonObject payload)
    {
        var credits = CreditsOf(w, invoice);
        return credits.Count > 0 && credits.Sum(c => MoneyDocuments.TotalOf(MoneyTables.Invoices, c.Payload)) >= MoneyDocuments.TotalOf(MoneyTables.Invoices, payload);
    }

    /// <summary>The issued credit notes of an invoice that are not void.</summary>
    private static List<(string Uid, JsonObject Payload)> CreditsOf(IRowWriter w, string invoice) =>
        w.LiveNaming(MoneyTables.Invoices, null, "CreditsID", [invoice]).Select(u => w.Find(u)).OfType<StoredRow>()
            .Select(r => (r.Uid, Payload: JsonNode.Parse(r.Payload)!.AsObject()))
            .Where(c => MoneyDocuments.StateOf(SyncPayload.Row(c.Payload)) == MoneyDocuments.Issued).ToList();

    private static (string, string?)? CreditProblem(IRowWriter w, string uid, JsonObject merged, JsonObject row, JsonObject? before)
    {
        // Without this credit its invoice bills its visits again: not while another invoice has them.
        if (MoneyDocuments.StateOf(row) == MoneyDocuments.Void)
            return before is not null && MoneyDocuments.StateOf(before) == MoneyDocuments.Issued && SyncPayload.LinkUid(row, "CreditsID") is { } credited && w.Find(credited) is { Deleted: false } billed
                   && BilledElsewhere(w, credited, JsonNode.Parse(billed.Payload)!.AsObject()) is { } other ? (ChangeReason.Duplicate, other) : null;
        if (MoneyDocuments.StateOf(row) != MoneyDocuments.Issued || (before is not null && MoneyDocuments.IsIssued(before))) return null;
        var target = SyncPayload.LinkUid(row, "CreditsID")!;
        if (w.Find(target) is not { } invoice) return (ChangeReason.MissingParent, target);
        var payload = JsonNode.Parse(invoice.Payload)!.AsObject();
        var fields = SyncPayload.Row(payload);
        if (invoice.Deleted || !Is(invoice.Table, MoneyTables.Invoices) || Text(fields, "Kind") != MoneyDocuments.InvoiceKind || MoneyDocuments.StateOf(fields) != MoneyDocuments.Issued
            || Text(fields, "Currency") != Text(row, "Currency")) return (ChangeReason.Invalid, null);
        var others = CreditsOf(w, target).Where(c => c.Uid != uid).Sum(c => MoneyDocuments.TotalOf(MoneyTables.Invoices, c.Payload));
        return others + MoneyDocuments.TotalOf(MoneyTables.Invoices, merged) > MoneyDocuments.TotalOf(MoneyTables.Invoices, payload) ? (ChangeReason.Invalid, null) : null;
    }

    /// <summary>
    /// Gives an issued document its number. One the service holds as issued keeps its own. One that comes with a number had it before this service lost
    /// it (a restore from a backup) or got it on a computer that worked alone: it keeps that number when nobody has it and it is at most
    /// <see cref="MoneyDocuments.NumberReach"/> above the last one, so that no computer can use up the series; <paramref name="founding"/> takes this limit
    /// off. One without a number gets the next of its series. A draft has none. Returns why it can't have one, or null.
    /// </summary>
    public static (string Reason, string? OtherUid)? GiveNumber(IRowWriter w, string table, string uid, JsonObject merged, JsonObject? storedPayload, Func<bool> founding)
    {
        if (!MoneyDocuments.Covers(table)) return null;
        var row = SyncPayload.Row(merged);
        if (!MoneyDocuments.IsIssued(row))
        {
            row["Number"] = null;
            return null;
        }

        if (storedPayload is not null && MoneyDocuments.NumberOf(SyncPayload.Row(storedPayload)) is { } kept)
        {
            row["Number"] = kept;
            return null;
        }

        var series = MoneyDocuments.SeriesOf(table, row);
        var given = w.NumbersOf(table, Is(table, MoneyTables.Quotes) ? null : series).Where(n => n.Uid != uid).ToList();
        var first = w.Find(SyncUid.Deterministic("AppSettings", MoneyDocuments.FirstNumberKey(series))) is { Deleted: false } setting ? FirstNumber(RowOf(setting)) ?? 1 : 1;
        var next = given.Count == 0 ? first : Math.Max(first, given.Max(n => n.Number) + 1);
        if (MoneyDocuments.NumberOf(row) is { } own)
        {
            if (given.FirstOrDefault(n => n.Number == own).Uid is { } taken) return (ChangeReason.Duplicate, taken);
            return own >= next + MoneyDocuments.NumberReach && !founding() ? (ChangeReason.NumberTooHigh, null) : null;
        }

        if (next > MoneyDocuments.LastNumber) return (ChangeReason.Invalid, null);
        row["Number"] = next;
        return null;
    }

    private static long? FirstNumber(JsonObject setting) =>
        long.TryParse(Text(setting, "Value"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= MoneyDocuments.LastNumber ? n : null;

    private static readonly Dictionary<string, bool> CheckedSettings =
        new (string Key, bool Number)[] { (MoneyTables.FirstInvoiceNumberKey, true), (MoneyTables.FirstCreditNumberKey, true), (MoneyTables.FirstQuoteNumberKey, true), (MoneyTables.PaymentTextKey, false) }
            .ToDictionary(s => SyncUid.Deterministic("AppSettings", s.Key), s => s.Number, StringComparer.Ordinal);

    /// <summary>True for a practice setting that the app would not save: a first number outside its range, or a payment text with a card number.</summary>
    public static bool IsBadSetting(string table, string uid, JsonObject row) =>
        Is(table, "AppSettings") && CheckedSettings.TryGetValue(uid, out var number) && row["Value"] is not null
        && (number ? FirstNumber(row) is null : CardNumbers.IsIn(Text(row, "Value")));

    private static bool AgreementIsSound(string table, JsonObject merged)
    {
        var row = SyncPayload.Row(merged);
        if (Is(table, MoneyTables.Prices))
            return MoneyMath.IsCurrency(Text(row, "Currency")) && Lines(merged, "AgreementPriceLines").All(l => Text(l, "LineKey") is not null && MoneyMath.Parse(Text(l, "Price")) is not null);
        return Text(row, "Title") is not null && !CardNumbers.IsIn(Text(row, "Notes")) && !CardNumbers.IsIn(Text(row, "Reference")) && MoneyMath.IsDay(Text(row, "StartDate")) && MoneyMath.IsDay(Text(row, "EndDate"))
               && string.CompareOrdinal(Text(row, "StartDate"), Text(row, "EndDate")) <= 0
               && Lines(merged, "ServiceAgreementLines").All(l => Text(l, "LineKey") is not null && Text(l, "Covers") is "Unit" or "Modality" or "Any" && !CardNumbers.IsIn(Text(l, "Description")));
    }

    private static IEnumerable<JsonObject> Lines(JsonObject payload, string child) => (SyncPayload.Children(payload)?[child] as JsonArray ?? []).OfType<JsonObject>();

    private static bool ExpenseIsSound(JsonObject row) =>
        MoneyMath.IsDay(Text(row, "VisitDate")) && MoneyMath.Parse(Text(row, "Amount")) is >= 0 && MoneyMath.IsCurrency(Text(row, "Currency"))
        && ExpenseKinds.Contains(Text(row, "Kind")) && (Text(row, "Note")?.Length ?? 0) <= MaxText && !CardNumbers.IsIn(Text(row, "Note")) && ReceiptIsSound(row["Receipt"]);

    /// <summary>No receipt, or one JPEG without metadata (<see cref="ReceiptRules"/>): the place a photo was taken never reaches the service.</summary>
    private static bool ReceiptIsSound(JsonNode? value)
    {
        if (value is null) return true;
        if (value is not JsonObject { Count: 1 } file || file["blob"] is not JsonValue blob || !blob.TryGetValue<string>(out var text) || text.Length > ReceiptRules.MaxBytes / 3 * 4 + 8) return false;
        var bytes = new byte[text.Length];
        return Convert.TryFromBase64String(text, bytes, out var length) && ReceiptRules.Problem(bytes[..length]) is null;
    }

    private static bool PlanIsSound(JsonObject row) =>
        (SyncPayload.Integer(row, "ReplaceByYear") is not { } year || (year is >= 1950 and <= 2200 && Text(row, "ReplaceByReason") is { Length: <= MaxText }))
        && (Text(row, "EndOfSupport") is not { } day || MoneyMath.IsDay(day));

    private static JsonObject RowOf(StoredRow row) => SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject());

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null;
}
