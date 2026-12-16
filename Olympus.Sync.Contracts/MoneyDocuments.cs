using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>The tables of agreements and money (QoL D3) and who may have them, the same for the app and the sync service.</summary>
public static class MoneyTables
{
    public const string Agreements = "ServiceAgreements", Prices = "AgreementPrices", Quotes = "Quotes", Invoices = "Invoices",
        OutsideWork = "OutsideWork", Expenses = "VisitExpenses", ReplacementPlans = "UnitReplacementPlans";

    /// <summary>The first catalogue version with these tables: an older app gets none of their rows.</summary>
    public const int FirstCatalogue = 72;

    /// <summary>The practice setting (an administrator's) that lets physicists see prices, quotes and invoices; off when not set.</summary>
    public const string PhysicistsSeePricesKey = "MoneyPhysicistsSeePrices";

    /// <summary>The first number of a series when none was given out yet (a practice that moves over from other software).</summary>
    public const string FirstInvoiceNumberKey = "MoneyFirstInvoiceNumber", FirstCreditNumberKey = "MoneyFirstCreditNumber", FirstQuoteNumberKey = "MoneyFirstQuoteNumber";

    /// <summary>The practice's own text about payment on an invoice.</summary>
    public const string PaymentTextKey = "MoneyPaymentText";

    /// <summary>Every practice setting of money: administrators change them; no client account ever gets one.</summary>
    public static IReadOnlyList<string> SettingKeys { get; } =
    [
        PhysicistsSeePricesKey, "MoneyCurrency", "MoneyTaxLabel", "MoneyTaxRate", PaymentTextKey, "MoneyPaymentDays",
        FirstInvoiceNumberKey, FirstCreditNumberKey, FirstQuoteNumberKey
    ];

    public static IReadOnlyList<string> All { get; } = [Agreements, Prices, Quotes, Invoices, OutsideWork, Expenses, ReplacementPlans];

    /// <summary>The tables with prices: administrators, and physicists while the practice allows it.</summary>
    public static IReadOnlyList<string> WithPrices { get; } = [Prices, Quotes, Invoices];

    private static readonly FrozenSet<string> AllSet = All.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    private static readonly FrozenSet<string> PriceSet = WithPrices.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static bool Covers(string table) => AllSet.Contains(table);

    public static bool HasPrices(string table) => PriceSet.Contains(table);

    /// <summary>The <c>AuditLog</c> entities that tell about prices, quotes and invoices; their history goes to the same accounts as they do.</summary>
    public static IReadOnlyList<string> AuditEntitiesWithPrices { get; } = ["AgreementPrice", "Quote", "Invoice"];

    /// <summary>The <c>AuditLog</c> entity of a visit expense: its history names a person, so it goes to that person, the one who wrote it and administrators.</summary>
    public const string ExpenseAuditEntity = "VisitExpense";
}

/// <summary>
/// Quotes and invoices as both the app and the sync service judge them (Q92, Q93): the kinds, the states, what is locked once a document
/// is issued and which marks may still come, and what a whole document must look like.
/// </summary>
public static class MoneyDocuments
{
    public const string Draft = "Draft", Issued = "Issued", Void = "Void", Accepted = "Accepted", Declined = "Declined", Withdrawn = "Withdrawn";
    public const string InvoiceKind = "Invoice", CreditKind = "Credit";

    /// <summary>The most lines of one document.</summary>
    public const int MostLines = 500;

    private static bool IsQuote(string table) => string.Equals(table, MoneyTables.Quotes, StringComparison.OrdinalIgnoreCase);

    public static bool Covers(string table) => IsQuote(table) || string.Equals(table, MoneyTables.Invoices, StringComparison.OrdinalIgnoreCase);

    public static string LinesOf(string table) => IsQuote(table) ? "QuoteLines" : "InvoiceLines";

    /// <summary>
    /// The marks that may come after a document is issued, in groups that belong together. The first column of a group says whether it is
    /// set. Everything else of the document is locked.
    /// </summary>
    public static IReadOnlyList<string[]> MarksOf(string table) => IsQuote(table) ? QuoteMarks : InvoiceMarks;

    private static readonly string[][] QuoteMarks = [["DecidedDate", "DecidedBy", "DecisionNote"], ["PlannedDate"]];
    private static readonly string[][] InvoiceMarks = [["SentDate"], ["PaidDate", "PaidReference"], ["VoidedDate", "VoidedBy", "VoidReason"]];

    /// <summary>The columns of a document that a person types freely.</summary>
    private static readonly string[] FreeTexts = ["BillTo", "Notes", "PaymentText", "Reason", "PaidReference", "VoidReason", "DecisionNote"];

    /// <summary>Columns that no comparison of two versions looks at.</summary>
    private static readonly string[] Ignored = ["ModifiedDate"];

    public static string StateOf(JsonObject row) => Text(row, "State") ?? Draft;

    public static bool IsIssued(JsonObject row) => StateOf(row) != Draft;

    /// <summary>The highest number of a series.</summary>
    public const int LastNumber = 99_999_999;

    /// <summary>How far above the last number of its series a number that a computer sends may be: a service restored from a backup gets its lost documents in any order.</summary>
    public const int NumberReach = 500;

    /// <summary>The document's number, or null: a whole number from 1 to <see cref="LastNumber"/>. Anything else is no number (<see cref="HasBadNumber"/>).</summary>
    public static long? NumberOf(JsonObject row) =>
        row["Number"] is JsonValue v && v.ToJsonString() is { Length: <= 8 } text && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;

    public static bool HasBadNumber(JsonObject row) => row["Number"] is not null && NumberOf(row) is null;

    /// <summary>The series a document takes its number from.</summary>
    public static string SeriesOf(string table, JsonObject row) => IsQuote(table) ? "Quote" : Text(row, "Kind") ?? InvoiceKind;

    public static string FirstNumberKey(string series) => series switch
    {
        "Quote" => MoneyTables.FirstQuoteNumberKey,
        CreditKind => MoneyTables.FirstCreditNumberKey,
        _ => MoneyTables.FirstInvoiceNumberKey
    };

    /// <summary>What may differ between two versions of an issued document: the marks, the state and the number.</summary>
    private static HashSet<string> Free(string table) =>
        MarksOf(table).SelectMany(g => g).Concat(Ignored).Append("State").Append("Number").ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsLink(string table, string column) => SyncSchema.Find(table)?.Column(column)?.Kind == ColumnKind.Link;

    /// <summary>
    /// True when the two versions of an issued document differ in nothing but the marks, the state and the number. The links are not compared:
    /// an app sends none for a record that is gone (a deleted agreement or unit) and another one after a merge of two sites, and neither
    /// changes the document. <see cref="KeepContent"/> puts the stored ones back.
    /// </summary>
    public static bool SameContent(string table, JsonObject payload, JsonObject stored)
    {
        var free = Free(table);
        JsonObject Fixed(JsonObject from)
        {
            var copy = new JsonObject();
            foreach (var (name, value) in SyncPayload.Row(from))
                if (!free.Contains(name) && value is not null && !IsLink(table, name)) copy[name] = value.DeepClone();
            return copy;
        }

        static JsonArray Lines(JsonObject from, string child)
        {
            var copy = new JsonArray();
            foreach (var line in SyncPayload.Children(from)?[child] as JsonArray ?? [])
                if (line is JsonObject o) copy.Add(new JsonObject(o.Where(p => p.Value is not null && !IsLink(child, p.Key)).Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone()))));
            return copy;
        }

        var child = LinesOf(table);
        return SyncPayload.Canonical(Fixed(payload)) == SyncPayload.Canonical(Fixed(stored))
               && SyncPayload.Canonical(new JsonObject { ["l"] = Lines(payload, child) }) == SyncPayload.Canonical(new JsonObject { ["l"] = Lines(stored, child) });
    }

    /// <summary>For a change of an issued document with the same content: every locked column, the links and the lines are the stored ones again.</summary>
    public static void KeepContent(string table, JsonObject payload, JsonObject stored)
    {
        if (!SameContent(table, payload, stored)) return;
        var free = Free(table);
        var (row, before) = (SyncPayload.Row(payload), SyncPayload.Row(stored));
        foreach (var column in row.Select(p => p.Key).Union(before.Select(p => p.Key), StringComparer.Ordinal).Where(c => !free.Contains(c)).ToList()) Copy(row, before, column);
        if (SyncPayload.Children(payload) is { } children && SyncPayload.Children(stored)?[LinesOf(table)] is { } lines) children[LinesOf(table)] = lines.DeepClone();
    }

    /// <summary>
    /// For a change of an issued document made on an older version than the stored one: every mark the service holds stays, and so does a final
    /// state. The change can only add a mark that is not there yet. So an ordinary offline edit never takes back that a document was sent,
    /// paid, voided or accepted.
    /// </summary>
    public static void KeepMarks(string table, JsonObject row, JsonObject stored)
    {
        foreach (var group in MarksOf(table))
            if (Text(stored, group[0]) is not null || Text(row, group[0]) is null)
                foreach (var column in group) Copy(row, stored, column);
        if (StateOf(stored) != Issued || StateOf(row) == Draft) Copy(row, stored, "State");
        Copy(row, stored, "Number");
        // The marks of one state: a void or a decision that did not win takes its state with it.
        if (Text(row, MarkOfState(table)) is null) row["State"] = Issued;
    }

    private static string MarkOfState(string table) => IsQuote(table) ? "DecidedDate" : "VoidedDate";

    private static void Copy(JsonObject row, JsonObject stored, string column)
    {
        if (stored.ContainsKey(column)) row[column] = stored[column]?.DeepClone();
        else row.Remove(column);
    }

    /// <summary>
    /// Why a whole quote or invoice can't be taken, or null. A draft may be unfinished (no prices yet); what it holds must still be readable.
    /// The amounts of an issued one are those of <see cref="MoneyMath"/> to the last digit.
    /// </summary>
    public static string? Problem(string table, JsonObject payload)
    {
        var row = SyncPayload.Row(payload);
        var lines = (SyncPayload.Children(payload)?[LinesOf(table)] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var state = StateOf(row);
        var quote = IsQuote(table);
        if (quote ? state is not (Draft or Issued or Accepted or Declined or Withdrawn) : state is not (Draft or Issued or Void)) return "The state is not known.";
        if (!quote && Text(row, "Kind") is not (InvoiceKind or CreditKind)) return "The kind is not known.";
        if (HasBadNumber(row)) return $"A number is a whole number from 1 to {LastNumber}.";
        if (FreeTexts.Any(c => CardNumbers.IsIn(Text(row, c))) || lines.Any(l => CardNumbers.IsIn(Text(l, "Description")))) return CardNumbers.Refusal;
        if (lines.Count > MostLines) return $"A document has at most {MostLines} lines.";
        if (Text(row, "TaxRate") is { } rateText && (MoneyMath.Parse(rateText) is not { } r || r is < 0 or > 100)) return "The tax rate is not a percentage.";
        var rate = MoneyMath.Parse(Text(row, "TaxRate")) ?? 0m;
        if (Text(row, "Currency") is not { } currency || !MoneyMath.IsCurrency(currency)) return "The currency is not known.";
        foreach (var column in new[] { "SentDate", "PaidDate", "VoidedDate", "DecidedDate", "PlannedDate", "InvoiceDate", "DueDate", "QuoteDate", "ValidUntil", "IssuedDate" })
            if (Text(row, column) is { } day && !MoneyMath.IsDay(day)) return $"{column} is not a day.";
        foreach (var line in lines)
            if (Text(line, "VisitDate") is { } visit && (!MoneyMath.IsDay(visit) || SyncPayload.LinkUid(line, "SiteID") is null)) return "A line's visit has no day or no site.";
        if (state == Draft)
            return MarksOf(table).Any(g => Text(row, g[0]) is not null) ? "A draft is not sent, paid or decided yet." : null;

        if (lines.Count == 0) return "An issued document has at least one line.";
        if (string.IsNullOrWhiteSpace(Text(row, "ClientName"))) return "An issued document names the client.";
        if (Text(row, quote ? "QuoteDate" : "InvoiceDate") is null) return "An issued document has a date.";
        var total = 0m;
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(Text(line, "Description"))) return "Every line says what it is for.";
            if (MoneyMath.Parse(Text(line, "Quantity")) is not { } quantity || MoneyMath.Parse(Text(line, "UnitPrice")) is not { } price) return "Every line has a quantity and a price.";
            var noTax = Flag(line, "NoTax");
            var (amount, tax) = MoneyMath.Line(quantity, price, noTax, rate, currency);
            if (MoneyMath.Parse(Text(line, "Amount")) != amount || MoneyMath.Parse(Text(line, "TaxAmount")) != tax) return "A line's amount is not its quantity times its price.";
            total += amount + tax;
        }

        if (total < 0) return "The total is below zero.";
        if (quote) return state is Accepted or Declined or Withdrawn == (Text(row, "DecidedDate") is not null) ? null : "A decision has a date.";
        var voided = Text(row, "VoidedDate") is not null;
        if (voided != (state == Void)) return "A void document has the day it was voided.";
        if (voided && string.IsNullOrWhiteSpace(Text(row, "VoidReason"))) return "A void document has a reason.";
        if (voided && Text(row, "PaidDate") is not null) return "A paid invoice is not voided.";
        if (Text(row, "Kind") != CreditKind) return null;
        if (SyncPayload.LinkUid(row, "CreditsID") is null) return "A credit note names its invoice.";
        if (string.IsNullOrWhiteSpace(Text(row, "Reason"))) return "A credit note has a reason.";
        return Text(row, "PaidDate") is null ? null : "A credit note is not paid.";
    }

    /// <summary>The total of a document, tax included: the sum of its rounded lines.</summary>
    public static decimal TotalOf(string table, JsonObject payload) =>
        (SyncPayload.Children(payload)?[LinesOf(table)] as JsonArray ?? []).OfType<JsonObject>()
        .Sum(l => (MoneyMath.Parse(Text(l, "Amount")) ?? 0m) + (MoneyMath.Parse(Text(l, "TaxAmount")) ?? 0m));

    /// <summary>The visits an invoice bills: each site (its Uid) and day once.</summary>
    public static IReadOnlyList<(string SiteUid, string Day)> VisitsOf(JsonObject payload) =>
        (SyncPayload.Children(payload)?["InvoiceLines"] as JsonArray ?? []).OfType<JsonObject>()
        .Select(l => (Site: SyncPayload.LinkUid(l, "SiteID"), Day: Text(l, "VisitDate")))
        .Where(v => v.Site is not null && v.Day is not null).Select(v => (v.Site!, v.Day!)).Distinct().ToList();

    /// <summary>By its JSON text: a value made in code (an int) does not read as a long, and one from a push does.</summary>
    private static bool Flag(JsonObject row, string column) =>
        row[column] is JsonValue v && v.ToJsonString() is { } text && (text == "true" || (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) && n != 0));

    /// <summary>A text column's value, or null when it is empty or no text.</summary>
    public static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null;
}
