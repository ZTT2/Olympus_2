using System.Diagnostics;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// <c>GET /sync/pull?after=&amp;limit=</c> (design §6.3, §10.2): the latest version of each record changed after the cursor, in
/// <c>Seq</c> order. Staff accounts get everything. A client account gets its scope (<see cref="ClientScopes"/>): records its
/// filters let through, and a delete for a record of its scope that is deleted or no longer passes them (a session taken back
/// to draft), so its copy never keeps what it may no longer see. Patient fields never reach the service (U3), so none leave it.
/// Client-hidden columns and children (the client-dashboard decision) are left out of every record a client gets but does not own.
/// A private row (<see cref="TableDef.PrivateRows"/>: a private CBT note, D321) goes only to its owner's account; every other
/// account, staff included, gets a delete for it that names nobody. Rows of a local-only table (<see cref="PushService.IsLocalOnly"/>)
/// are left out, and imported tests and reported unit changes for an app that does not know them (<see cref="PastResultReadCheck"/>, Q37; <see cref="UnitChangeReadCheck"/>, Q29).
/// A client account with an area (Q77, <see cref="ClientAreaFilter"/>) gets nothing of a record outside it, not even a delete: its computer
/// drops what it held through the scope reset. A trainee (D338) also gets the CBT library read-only and the staff answers on the CBT items it asked about.
/// </summary>
public sealed class PullService(IRowStore store, ClientScopes scopes, AccountStore accounts)
{
    public const int DefaultLimit = 500;
    public const int MaxLimit = 500;

    /// <summary>A page stops before the row that takes its payloads over this (always at least one row): 500 receipt photos or files would fill the server's memory.</summary>
    public const long MaxPageBytes = 20 * 1024 * 1024;
    /// <summary>The first catalogue whose app says that a pull is its scope reset, and goes on after an empty page that has more after it.</summary>
    public const int SaysResetSince = 71;

    /// <summary>How long one pull of an app from <see cref="SaysResetSince"/> on looks for a row that it may have, before it gives its cursor back.</summary>
    public TimeSpan ReadOnFor { get; set; } = TimeSpan.FromSeconds(20);

    /// <param name="table">Only this table's records (a computer whose account changed reads the tables with private rows again), read alone from the store: the others' payloads, files included, are not loaded.</param>
    /// <param name="catalogueVersion">The app's catalogue version; null (an app from before the parameter) is old (<see cref="PastResultReadCheck"/>).</param>
    /// <param name="deviceUid">The computer that pulls: its own scope reset ends with the last page of a pull from the start.</param>
    /// <param name="reset">The app says that this pull is its scope reset: only then does it drop what the pull does not name. An older app can't say it, so each pull from the start counts for it.</param>
    public PullResponse Pull(Account account, long after, int? limit, string? table = null, int? catalogueVersion = null, string? deviceUid = null,
        bool reset = false, CancellationToken cancel = default)
    {
        var resets = table is null && (reset || catalogueVersion is null or < SaysResetSince);
        // Before the page is read: a change that asks for a reset while it is read asks again.
        if (resets && after <= 0 && deviceUid is not null && account.AccessLevel == AccessLevel.Client) accounts.BeginScopeReset(deviceUid);
        var response = ReadPage(account, after, limit, out var scope, catalogueVersion, table is null ? null : SyncSchema.Find(table)?.Name ?? table, cancel);
        if (!resets) return response;

        // A client account that pulls from the start has begun its scope reset (§6.5).
        if (scope is not null && after <= 0 && account.ScopeResetRequired) accounts.ClearScopeReset(account.AccountUid);
        if (!response.More && deviceUid is not null && account.AccessLevel == AccessLevel.Client) accounts.EndScopeReset(deviceUid);
        return response;
    }

    /// <summary>
    /// One page exactly as <see cref="Pull"/> gives it (scope, row filters, private rows, client-hidden columns, local-only tables), with
    /// no side effect: for the service's read endpoints (<see cref="ClientReadService"/>), which must show an account what its pull
    /// would and nothing more.
    /// </summary>
    public PullResponse Read(Account account, long after, int? limit) => ReadPage(account, after, limit, out _, SyncSchema.Version);

    /// <summary>Every live record of <paramref name="tables"/> that <paramref name="account"/> may pull, page by page through <see cref="Read"/>.</summary>
    public IEnumerable<PulledChange> ReadAll(Account account, IReadOnlySet<string> tables)
    {
        long after = 0;
        while (true)
        {
            var page = Read(account, after, MaxLimit);
            foreach (var change in page.Changes)
                if (change.Op == SyncOp.Upsert && change.Row is not null && tables.Contains(change.Table)) yield return change;
            if (!page.More) yield break;
            after = page.LastSeq;
        }
    }

    private PullResponse ReadPage(Account account, long after, int? limit, out RowScope? scope, int? catalogueVersion, string? table = null, CancellationToken cancel = default)
    {
        var started = Stopwatch.GetTimestamp();
        var take = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        scope = scopes.For(account);
        var pageScope = scope;
        var area = ClientAreaFilter.For(account, store);
        // A local-only table's row (one stored before pushes of them were refused) never leaves the service. The cursor passes a row that
        // is left out. An app up to catalogue 70 ends its pull at an empty page, so a page with none of its rows left reads on: for it an
        // empty page always means that nothing more waits. A newer app goes on from the cursor, so it gets an empty page after ReadOnFor.
        var cursor = Math.Max(after, 0);
        var changes = new List<PulledChange>();
        for (var batch = take; ; batch = MaxLimit)
        {
            var (rows, more) = store.ReadPage(cursor, batch, MaxPageBytes, scope, table);   // a page of receipts ends at a size too: more can wait after few rows
            foreach (var row in rows)
            {
                if (changes.Count == take) return new PullResponse(changes, true, cursor);
                cursor = row.Seq;
                if (!Shows(row)) continue;
                var change = Change(row, account, pageScope);
                changes.Add(area?.Trimmed(change) ?? change);
            }

            if (changes.Count > 0 || !more) return new PullResponse(changes, more, cursor);
            cancel.ThrowIfCancellationRequested();   // nobody waits for the answer any more
            if (catalogueVersion >= SaysResetSince && Stopwatch.GetElapsedTime(started) >= ReadOnFor) return new PullResponse(changes, true, cursor);
        }

        bool Shows(StoredRow row) => (SyncSchema.Find(row.Table) is not { } def || !PushService.IsLocalOnly(def))
                                     && !PastResultReadCheck.IsHidden(row, catalogueVersion, store.Find) && !UnitChangeReadCheck.IsHidden(row, catalogueVersion)
                                     && !PriceReadCheck.IsTooNew(row, catalogueVersion) && !EngineerFixWriteCheck.IsTooNew(row, catalogueVersion)
                                     && area?.Allows(row) != false;
    }

    /// <summary>
    /// What <paramref name="account"/> gets for <paramref name="row"/>. A trainee (D338) gets the CBT
    /// library whole (<see cref="RowScope.ReadTables"/>) and the staff answers on the CBT items it asked about, by the role their author
    /// gave them when writing (<see cref="CommentMark"/>): an answer made private or moved since gets a delete that names nobody.
    /// </summary>
    private PulledChange Change(StoredRow row, Account account, RowScope? scope)
    {
        if (scope is not null && !IsOwn(row, account))
        {
            if (scope.ReadsWhole(row.Table)) return row.Deleted ? Gone(row) : WithoutClientHidden(PushService.Pulled(row));
            if (scope.StaffAnswers && RecordCommentWriteCheck.Covers(row.Table) && !row.ClientVisible
                && store.FindCommentMark(row.Uid) is { Role: CommentRole.StaffAnswer or CommentRole.WithdrawnAnswer } mark)
                // The mark is read after the row: the row itself must still be an answer (never a private version of it).
                return mark.Role == CommentRole.WithdrawnAnswer || IsPrivateToAnother(row, account) || (!row.Deleted && !IsCbtAnswerShape(row)) ? GoneUnnamed(row)
                    : row.Deleted ? Gone(row) : WithoutClientHidden(PushService.Pulled(row));
        }
        // A price list, a quote, an invoice or the history of one, for a physicist while the practice keeps prices to administrators (D3).
        if (scope is null && PriceReadCheck.IsHidden(row, account, store.Find, store.FindHead)) return GoneUnnamed(row);
        return IsPrivateToAnother(row, account) || ComplianceReadCheck.IsHidden(row, account, store.Find, ComplianceReadCheck.From(store)) ? GoneUnnamed(row)
            : !Visible(row, account, scope) ? Gone(row)
            : scope is null ? PushService.Pulled(row)
            // A client's own fetal dose row still leaves out what is staff's (DoseReportID, B3.08).
            : IsOwn(row, account) && !string.Equals(row.Table, FetalDoseWrites.Table, StringComparison.OrdinalIgnoreCase) ? PushService.Pulled(row)
            : WithoutClientHidden(PushService.Pulled(row));
    }

    /// <summary>True when the stored version is a comment or pinned comment on a CBT item: what a staff answer looks like.</summary>
    private static bool IsCbtAnswerShape(StoredRow row)
    {
        var comment = SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject());
        return RecordCommentWriteCheck.ItemOf(comment) is not null
               && comment[RecordCommentWriteCheck.KindColumn] is JsonValue v && v.TryGetValue<string>(out var kind) && kind is "Comment" or "Pinned";
    }

    private static bool Visible(StoredRow row, Account account, RowScope? scope) =>
        !row.Deleted && (scope is null || row.ClientVisible || (row.OwnerUid is not null && row.OwnerUid == account.UserUid));

    private static bool IsOwn(StoredRow row, Account account) => row.OwnerUid is not null && row.OwnerUid == account.UserUid;

    /// <summary>A record as a client account may have it: without the catalogue's client-hidden columns and children.</summary>
    public static PulledChange WithoutClientHidden(PulledChange change)
    {
        if (SyncSchema.Find(change.Table) is not { } table) return change;
        if (change.Row is { } row)
            foreach (var column in table.Columns.Where(c => c.ClientHidden)) row.Remove(column.Name);
        if (change.Children is { } children)
            foreach (var child in SyncSchema.ChildrenOf(table.Name))
            {
                if (child.HiddenFromClients) { children.Remove(child.Name); continue; }
                // B4.13: a child row is sent without its client-hidden columns (the recycled image guard's fingerprints).
                var hidden = child.Columns.Where(c => c.ClientHidden).Select(c => c.Name).ToList();
                if (hidden.Count > 0 && children[child.Name] is JsonArray childRows)
                    foreach (var childRow in childRows.OfType<JsonObject>())
                        foreach (var column in hidden) childRow.Remove(column);
            }
        return change;
    }

    private static PulledChange Gone(StoredRow row) => new(row.Table, row.Uid, row.Seq, SyncOp.Delete, row.ChangedAt, row.ChangedBy);

    /// <summary>A delete for another account's private row: it does not name who changed or deleted it.</summary>
    private static PulledChange GoneUnnamed(StoredRow row) => new(row.Table, row.Uid, row.Seq, SyncOp.Delete, row.ChangedAt, null);

    /// <summary>
    /// True when <paramref name="row"/> (live or deleted) is a private row (<see cref="TableDef.PrivateFilter"/>) of an account other
    /// than <paramref name="account"/>'s: neither a pull nor a push answer gives it, or who changed it, to that account.
    /// </summary>
    public static bool IsPrivateToAnother(StoredRow row, Account account)
    {
        if (SyncSchema.Find(row.Table)?.PrivateFilter is not { } filter) return false;
        if (row.OwnerUid is not null && row.OwnerUid == account.UserUid) return false;
        if (account.AccessLevel == AccessLevel.Administrator && SyncSchema.Find(row.Table)!.AdministratorsReadPrivate) return false;
        if (filter.Text == "1 = 1") return true;   // every row of the table: a receipt photo is not read for it
        return filter.Matches(SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject()));
    }
}
