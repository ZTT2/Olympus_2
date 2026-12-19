using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>Why a whole push was refused (400), or null with a response.</summary>
public sealed record PushOutcome(PushResponse? Response, string? Error = null);

/// <summary>
/// <c>POST /sync/push</c> (design §6.2, §8): one serialised write transaction per batch. Per change, in order: access (§10.2),
/// catalogue version (§6.6), columns that must never arrive (local keys, local-only patient fields), parents (retry or
/// restore), the resolver (§8), natural keys (§8.5), then the write with a new <c>Seq</c>, its history, conflicts and the
/// side effects (accounts, scope resets, visibility). A delete group is judged whole (§8.4). A repeated batch gets its stored answer.
/// </summary>
public sealed class PushService(IRowStore store, TimeProvider time)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Floor map tables (D310): a marker move or a room note is worth too little to bring back a deleted unit, floor map or site, so
    /// a change of one whose parent was deleted is skipped, as an insert-only change is. So is the picture of a deleted site group (D378).
    /// </summary>
    public static readonly IReadOnlySet<string> SkipOnDeletedParent = new HashSet<string>(StringComparer.Ordinal) { "SiteFloorMaps", "UnitMapMarkers", "FloorMapNotes", SiteGroupImageRules.Table };

    public PushOutcome Push(AuthContext auth, PushRequest request)
    {
        if (request.Changes is not { } changes || string.IsNullOrWhiteSpace(request.BatchId) || request.BatchId.Length > 100
            || !request.BatchId.StartsWith(auth.DeviceUid + ":", StringComparison.Ordinal))
            return new PushOutcome(null, "invalid_batch");   // a batch id names its own device: another device's id can't replay anything
        if (request.CatalogueVersion > SyncSchema.Version) return new PushOutcome(null, "service_upgrade_required");
        if (changes.Count(c => c.Op == SyncOp.Upsert) > PushRequest.MaxUpserts || changes.Count(c => c.Op == SyncOp.Delete) > PushRequest.MaxDeleteMarkers)
            return new PushOutcome(null, "batch_too_large");

        using var w = store.BeginWrite();
        if (w.BatchResponse(auth.DeviceUid, request.BatchId) is { } replay)
            return new PushOutcome(JsonSerializer.Deserialize<PushResponse>(replay, Json));

        var now = time.GetUtcNow();
        if (!request.Founding) w.EndFounding();
        var run = new Run(w, auth, request, now);
        var results = new ChangeResult?[changes.Count];
        var groups = DeleteGroups(changes);
        var judged = new HashSet<string>(StringComparer.Ordinal);

        // A group is judged once. A record that still points at a member is judged first when the same batch deletes it too
        // (a shielding design with its verifications, each its own group), so the order of the markers doesn't matter.
        void Judge(string top)
        {
            if (!judged.Add(top)) return;
            var members = groups.Where(g => g.Value == top).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            var indexes = Enumerable.Range(0, changes.Count).Where(j => changes[j].Op == SyncOp.Delete && members.Contains(changes[j].Uid!)).ToList();
            foreach (var (index, result) in run.DeleteGroup(indexes.Select(j => (j, changes[j])).ToList(), top,
                         referrer => { if (groups.TryGetValue(referrer, out var other)) Judge(other); }))
                results[index] = result;
        }

        for (var i = 0; i < changes.Count; i++)
        {
            var change = changes[i];
            if (change.Op == SyncOp.Delete && change.Uid is { } uid && groups.TryGetValue(uid, out var top))
            {
                Judge(top);
                continue;
            }
            results[i] = change.Op == SyncOp.Upsert ? run.Upsert(change) : Invalid(change);
        }

        run.MoveUpWhatStayed();

        var response = new PushResponse(request.BatchId, results.Select((r, i) => r ?? Invalid(changes[i])).ToArray());
        w.SaveBatch(auth.DeviceUid, request.BatchId, auth.Account.AccountUid, JsonSerializer.Serialize(response, Json), now);
        w.Commit();
        return new PushOutcome(response);
    }

    /// <summary>Each delete marker's group: the top-most marker reached through <c>ParentUid</c> within the batch (§8.4).</summary>
    private static Dictionary<string, string> DeleteGroups(IReadOnlyList<PushChange> changes)
    {
        var markers = changes.Where(c => c.Op == SyncOp.Delete && SyncUid.IsValid(c.Uid))
            .GroupBy(c => c.Uid!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().ParentUid, StringComparer.Ordinal);
        var tops = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var uid in markers.Keys)
        {
            var at = uid;
            var seen = new HashSet<string>(StringComparer.Ordinal) { at };
            while (markers[at] is { } parent && markers.ContainsKey(parent) && seen.Add(parent)) at = parent;
            tops[uid] = at;
        }
        return tops;
    }

    /// <summary>
    /// A table whose every row stays on its installation (<see cref="TableDef.LocalOnlyRows"/> "1 = 1": SignInHistory,
    /// SimRadScanScores, simulated studies): a computer never pushes it, so a push of one is refused and a pull never gives one.
    /// </summary>
    public static bool IsLocalOnly(TableDef table) => table.LocalOnlyRows == "1 = 1";

    private static ChangeResult Invalid(PushChange change) => new(change.Uid ?? "", ChangeStatus.Rejected, Reason: ChangeReason.Invalid);

    /// <summary>The computed Uids of every synced setting, made once when the service starts.</summary>
    private static readonly FrozenSet<string> SettingUids =
        (SyncSchema.Find("AppSettings")?.SyncedKeys ?? []).Select(k => SyncUid.Deterministic("AppSettings", k)).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>One batch's work inside the write transaction.</summary>
    private sealed class Run(IRowWriter w, AuthContext auth, PushRequest request, DateTimeOffset now)
    {
        private int _savepoints;
        private readonly PastResultDeletes _imports = new(auth.Account, w);
        private readonly Lazy<ClientAreaFilter?> _area = new(() => ClientAreaFilter.For(auth.Account, w));
        private bool? _founding;

        /// <summary>True for a founding upload that can be one (Q93): read once, and only when a number depends on it.</summary>
        private bool IsFounding() => _founding ??= request.Founding && w.IsFounding(auth.DeviceUid);

        /// <summary>
        /// True for a row no answer gives this account or this app: another account's private row (D321), an imported test (Q37) or a reported
        /// unit change (Q29) to an older app, a record outside a client account's area (Q77).
        /// </summary>
        private bool IsKeptBack(StoredRow row) =>
            PullService.IsPrivateToAnother(row, auth.Account) || PastResultReadCheck.IsHidden(row, request.CatalogueVersion, w.Find)
            || PriceReadCheck.IsTooNew(row, request.CatalogueVersion) || PriceReadCheck.IsHidden(row, auth.Account, w.Find, w.FindHead)
            || EngineerFixWriteCheck.IsTooNew(row, request.CatalogueVersion) || UnitChangeReadCheck.IsHidden(row, request.CatalogueVersion) || _area.Value?.Allows(row) == false
            || ComplianceReadCheck.IsHidden(row, auth.Account, w.Find, ComplianceReadCheck.From(w));

        // ------------------------------------------------------------------ upserts

        public ChangeResult Upsert(PushChange change)
        {
            if (SyncSchema.Find(change.Table ?? "") is not { IsRecord: true } table || !SyncUid.IsValid(change.Uid) || change.Row is null)
                return Invalid(change);
            if (IsLocalOnly(table)) return Rejected(change.Uid!, ChangeReason.Forbidden);
            var savepoint = "c" + _savepoints++;
            w.Savepoint(savepoint);
            var (result, keep) = UpsertCore(table, change.Uid!, change);
            if (!keep) w.RollbackTo(savepoint);
            w.Release(savepoint);
            return result;
        }

        /// <summary>The row this push has for a record of <paramref name="table"/>, or null: a kept record may come after its duplicate (Q72).</summary>
        private JsonObject? InThisPush(TableDef table, string uid) => (request.Changes ?? []).FirstOrDefault(c => c.Uid == uid && c.Op == SyncOp.Upsert && c.Table == table.Name)?.Row;

        private bool DeletedInThisPush(string uid) => (request.Changes ?? []).Any(c => c.Op == SyncOp.Delete && c.Uid == uid);

        /// <summary>A unit marker (D310) sits on a floor map of its unit's own site: a marker left from before a site move is refused.</summary>
        private bool MarkerOnItsSite(JsonObject row)
        {
            string? SiteOf(string column) => SyncPayload.LinkUid(row, column) is { } parentUid ? w.Find(parentUid)?.SiteUid : null;
            var unitSite = SiteOf("UnitID");
            return unitSite is not null && string.Equals(unitSite, SiteOf("FloorMapID"), StringComparison.Ordinal);
        }

        /// <summary>
        /// The file belongs to a test session that another computer signed meanwhile (Q19): what was signed stays as it is. The computer
        /// that signed sends its own photos after the test, and the account that last changed the test may send its late ones from any
        /// computer, so neither is asked.
        /// </summary>
        private bool OnTestSignedElsewhere(JsonObject attachment) =>
            attachment["EntityTable"] is JsonValue t && t.TryGetValue<string>(out var owner) && owner == "TestSessions"
            && attachment["EntityUid"] is JsonValue u && u.TryGetValue<string>(out var ownerUid)
            && w.Find(ownerUid) is { Deleted: false } test && test.Table == owner && test.DeviceUid != auth.DeviceUid && test.ChangedBy != auth.Account.Username
            && ConflictResolver.IsLocked(SyncSchema.Find(owner)!, Parse(test.Payload));

        /// <summary>
        /// Puts the stored holders back into a merged test session, with the live accounts the push adds
        /// (<see cref="DraftHolders.Union"/>). True when the push left a stored holder out.
        /// </summary>
        private bool KeepHolders(JsonObject row, JsonObject? storedPayload)
        {
            var before = storedPayload is null ? null : SyncPayload.Row(storedPayload);
            var lacks = before is not null && DraftHolders.Of(before).Except(DraftHolders.Of(row), StringComparer.Ordinal).Any();
            DraftHolders.Union(row, before, uid => w.FindHead(uid) is { Table: "Users", Deleted: false });
            return lacks;
        }

        private (ChangeResult Result, bool Keep) UpsertCore(TableDef table, string uid, PushChange change)
        {
            if (!ColumnsAllowed(table, change.Row!, change.Children)) return (Rejected(uid, ChangeReason.Invalid), false);
            // A setting's Uid is computed from its key, so anybody knows it: no row of another table takes it first (Q14).
            if (table.Name != "AppSettings" && SettingUids.Contains(uid)) return (Rejected(uid, ChangeReason.Invalid), false);
            // A file inside the row (a calendar attachment) is capped (§9 item 5, D203); bigger files go by hash as blobs.
            if (SyncPayload.LargestBlobBytes(change.Row, change.Children) > SyncPayload.MaxBlobColumnBytes)
                return (Rejected(uid, ChangeReason.TooLarge), false);
            var stored = w.Find(uid);
            if (stored is not null && stored.Table != table.Name) return (Rejected(uid, ChangeReason.Invalid), false);
            var storedPayload = stored is null ? null : Parse(stored.Payload);
            var merged = SyncPayload.Merge(table, storedPayload, change.Row!, change.Children);
            var row = SyncPayload.Row(merged);
            // Before every check and the hash: the holders a push leaves out stay (Q69).
            var heldBefore = table.Name == DraftHolders.Table && KeepHolders(row, storedPayload) && stored is { Deleted: false } && change.BaseSeq == stored.Seq
                             && !ConflictResolver.IsLocked(table, storedPayload!);

            // So does a contact's limit (Q77), and the status that staff gave a unit when they answered its site (Q76).
            var keptColumns = KeptColumns.Restore(table.Name, row, stored, storedPayload, change.BaseSeq, w);
            // An edit made on an older version carries the merge and archive of that version: it neither undoes nor repeats them (Q72, Q75).
            // One that a person undid on that computer says so (D361).
            var undone = MergedRecords.Covers(table.Name) && stored is not null && change.BaseSeq != stored.Seq
                ? MergedRecords.KeepStates(w, uid, row, SyncPayload.Row(storedPayload!), change.Ended) : [];
            // It carries the place in the site groups of that version too: only a real move counts, and no site goes into a deleted group.
            var kept = stored is not null && SiteGroupNesting.KeepForOlderApp(w, Math.Min(request.CatalogueVersion, change.DataVersion ?? request.CatalogueVersion), table.Name, uid, row, SyncPayload.Row(storedPayload!), change.BaseSeq, DeletedInThisPush);
            var placed = kept || stored is not null && change.BaseSeq != stored.Seq && SiteGroupNesting.KeepPlace(w, table.Name, uid, row, SyncPayload.Row(storedPayload!), change.BaseSeq);
            placed |= SiteGroupNesting.LeaveDeletedGroup(w, table.Name, row);
            // The state and done columns of the compliance tables stay as they are when the edit is from an older version (Q43, Q45, Q95, Q96).
            placed |= StateKeptColumns.Restore(table.Name, row, stored, storedPayload, change.BaseSeq, w);
            placed |= stored is not null && SiteGroupNesting.PutRight(w, table.Name, uid, row, SyncPayload.Row(storedPayload!), target => InThisPush(table, target));

            // D3: an edit made on an older version never takes back that a quote or invoice was sent, paid, voided or accepted.
            keptColumns |= MoneyWriteCheck.KeepMarks(w, table.Name, merged, stored, storedPayload, change.BaseSeq);

            if (!AccessRules.CanUpsert(auth.Account, table, uid, merged, stored, storedPayload, w, now))
            {
                // A logbook line whose hours are not recorded yet (the time entry comes in this push or the next): it waits, it is not refused for good.
                if (ComplianceWriteCheck.WaitsForTime(auth.Account, table.Name, merged, stored, w) is { } waitingFor) return (new ChangeResult(uid, ChangeStatus.Retry, Reason: ChangeReason.MissingParent, OtherUid: waitingFor), false);
                // An administrator-only setting (D297): a staff computer gets the service's version back, so its own copy is not
                // left stale. A client account gets nothing more (it may not see every such row).
                if (AdministratorTables.Covers(table, uid) && AccessLevel.IsStaff(auth.Account.AccessLevel) && stored is { Deleted: false }
                    || (OwnRowsWriteCheck.Covers(table.Name) && AccessLevel.IsStaff(auth.Account.AccessLevel) && stored is { Deleted: false } && stored.OwnerUid == auth.Account.UserUid)
                    || (MoneyWriteCheck.Covers(table.Name) && AccessLevel.IsStaff(auth.Account.AccessLevel) && stored is { Deleted: false } && !IsKeptBack(stored))
                    // An engineer's answer that another computer decided first (Q91): that decision comes back.
                    || (EngineerFixes.Covers(table.Name) && AccessLevel.IsStaff(auth.Account.AccessLevel) && stored is { Deleted: false } && !IsKeptBack(stored))
                    // An imported test or import that an older app edited or signed (Q37): the version here puts that copy right.
                    || (PastResultWriteCheck.Concerns(table, merged, storedPayload) && AccessLevel.IsStaff(auth.Account.AccessLevel) && stored is { Deleted: false } && !IsKeptBack(stored)))
                    return (new ChangeResult(uid, ChangeStatus.Rejected, stored.Seq, ChangeReason.Forbidden, storedPayload), false);
                return (Rejected(uid, ChangeReason.Forbidden), false);
            }
            if (request.CatalogueVersion < SyncSchema.MinimumPushVersion(table.Name)) return (Rejected(uid, ChangeReason.UpgradeRequired), false);

            // Q11, Q40: an older app's save dropped result values it does not know. From the older app itself it is refused; sent by that
            // app after its update it is a conflict with the stored version, never a plain next version.
            var dropsValues = Math.Min(request.CatalogueVersion, change.DataVersion ?? request.CatalogueVersion) < NewerResultValues.Since
                              && NewerResultValues.Dropped(table, storedPayload, change.Children);
            if (dropsValues && request.CatalogueVersion < NewerResultValues.Since) return (Rejected(uid, ChangeReason.UpgradeRequired), false);

            // Required parents: missing → retry later in the run; deleted → an insert-only change skips, anything else brings them back.
            var deletedParents = new List<StoredRow>();
            foreach (var link in table.Columns.Where(c => c is { Kind: ColumnKind.Link, Optional: false } && SyncSchema.Find(c.Target!) is { IsRecord: true }))
            {
                if (SyncPayload.LinkUid(row, link.Name) is not { } parentUid) return (Rejected(uid, ChangeReason.Invalid), false);
                var parent = w.Find(parentUid);
                if (parent is null) return (new ChangeResult(uid, ChangeStatus.Retry, Reason: ChangeReason.MissingParent, OtherUid: parentUid), false);
                if (!string.Equals(parent.Table, SyncSchema.Find(link.Target!)!.Name, StringComparison.Ordinal)) return (Rejected(uid, ChangeReason.Invalid), false);
                if (parent.Deleted && (change.InsertOnly || SkipOnDeletedParent.Contains(table.Name))) return (new ChangeResult(uid, ChangeStatus.Skipped, Reason: ChangeReason.ParentDeleted), false);
                if (parent.Deleted) deletedParents.Add(parent);
            }

            var storedRow = stored is { Deleted: false } ? SyncPayload.Row(storedPayload!) : null;
            var mergeProblem = auth.Account.AccessLevel != AccessLevel.Administrator && MergedRecords.IsForAdministrators(w, table, uid, row, storedRow)
                ? ChangeReason.Forbidden
                : MergedRecords.Problem(w, table, uid, row, storedRow, target => InThisPush(table, target));
            if (mergeProblem is not null)
                return mergeProblem == ChangeReason.MissingParent
                    ? (new ChangeResult(uid, ChangeStatus.Retry, Reason: mergeProblem, OtherUid: MergedRecords.TargetOf(row)), false)
                    // The service's version goes back, so the computer that sent the merge does not keep one nobody else has (Q72).
                    : (stored is { Deleted: false } ? new ChangeResult(uid, ChangeStatus.Rejected, stored.Seq, mergeProblem, storedPayload) : Rejected(uid, mergeProblem), false);
            if (MergedRecords.Covers(table.Name) && MergedRecords.TargetOf(row) is { } mergedInto && w.Find(mergedInto) is { Deleted: true } gone) deletedParents.Add(gone);

            if (SiteGroupNesting.Problem(w, table.Name, uid, row, target => InThisPush(table, target)) is { } placeProblem)
                return placeProblem == ChangeReason.MissingParent
                    ? (new ChangeResult(uid, ChangeStatus.Retry, Reason: placeProblem, OtherUid: SyncPayload.LinkUid(row, SiteGroupNesting.Parent)), false)
                    : (stored is { Deleted: false } ? new ChangeResult(uid, ChangeStatus.Rejected, stored.Seq, placeProblem, storedPayload) : Rejected(uid, placeProblem), false);

            if (table.Name == "UnitMapMarkers" && !MarkerOnItsSite(row)) return (Rejected(uid, ChangeReason.Invalid), false);

            // D3: a locked quote or invoice, a visit that is billed already, and the number of an issued document.
            if (MoneyWriteCheck.Covers(table.Name))
            {
                if (MoneyWriteCheck.Problem(w, table.Name, uid, merged, stored, storedPayload) is { } money)
                    return money.Reason == ChangeReason.MissingParent
                        ? (new ChangeResult(uid, ChangeStatus.Retry, Reason: money.Reason, OtherUid: money.OtherUid), false)
                        : (stored is { Deleted: false } ? new ChangeResult(uid, ChangeStatus.Rejected, stored.Seq, money.Reason, storedPayload, OtherUid: money.OtherUid)
                            : Rejected(uid, money.Reason, money.OtherUid), false);
                if (MoneyWriteCheck.GiveNumber(w, table.Name, uid, merged, storedPayload, IsFounding) is { } refused) return (Rejected(uid, refused.Reason, otherUid: refused.OtherUid), false);
            }
            else if (MoneyWriteCheck.IsBadSetting(table.Name, uid, row))
                return (stored is { Deleted: false } ? new ChangeResult(uid, ChangeStatus.Rejected, stored.Seq, ChangeReason.Invalid, storedPayload) : Rejected(uid, ChangeReason.Invalid), false);

            var changedAt = ConflictResolver.ClampChangedAt(change.ChangedAt, now);
            var hash = SyncPayload.Hash(merged);
            var resolution = ConflictResolver.ResolveUpsert(table, new IncomingRecord(dropsValues ? null : change.BaseSeq, changedAt, merged, hash, change.InsertOnly),
                stored is null ? null : new StoredRecord(stored.Seq, stored.Deleted, stored.ChangedAt, storedPayload!, stored.PayloadHash));
            if (dropsValues && resolution is { Status: ChangeStatus.Accepted, Unchanged: false }) resolution = resolution with { Overwrites = true };
            // What is left of a change to a locked document only adds a mark to the stored one, so it never loses to it (D3).
            if (resolution.Status == ChangeStatus.Lost && stored is not null && MoneyWriteCheck.IsLocked(stored)) resolution = Resolution.Accept;
            if (table.Name == "RecordAttachments" && !resolution.Unchanged && OnTestSignedElsewhere(row))
                return (Rejected(uid, ChangeReason.SignedConflict), false);

            // Only the holders (or a kept column or mark, Q76, Q77, Q92, Q93) were missing: a new version all the same, or the computer that lacks them would never
            // pull them again. The same for a record whose place in the site groups was put right above: the computer that sent the other place pulls this one.
            if ((heldBefore || keptColumns || placed) && resolution.Unchanged) resolution = Resolution.Accept;

            if (resolution.Status == ChangeStatus.Skipped) return (new ChangeResult(uid, ChangeStatus.Skipped, Reason: resolution.Reason), false);
            if (resolution.Status == ChangeStatus.Accepted && resolution.Unchanged && deletedParents.Count == 0)
                return (new ChangeResult(uid, ChangeStatus.Accepted, stored!.Seq), true);

            // An edit beats a delete (§8.4): the record's delete group and every deleted ancestor come back first. Never for a
            // client account (D305) or a trainee (D306): its write is refused instead (ClientWriteCheck already refuses one that names a
            // deleted record).
            if ((resolution.Restores || deletedParents.Count > 0) && auth.Account.AccessLevel is AccessLevel.Client or AccessLevel.Trainee)
                return (Rejected(uid, ChangeReason.Forbidden), false);
            if (resolution.Restores || deletedParents.Count > 0)
            {
                var accepted = resolution.Status == ChangeStatus.Accepted && !resolution.Unchanged;
                var duplicate = Restore(resolution.Restores ? stored : null, deletedParents, excludeSelf: accepted ? uid : null);
                if (duplicate is not null) return (Rejected(uid, ChangeReason.Duplicate, otherUid: duplicate), false);
                if (!accepted) stored = w.Find(uid);   // the record came back with its old payload
                if (resolution.Unchanged) return (new ChangeResult(uid, ChangeStatus.Accepted, stored!.Seq), true);
            }

            var incomingVersion = Version(table, uid, row, merged, hash, changedAt, change.ChangedAt, 0, false);
            if (resolution.Status == ChangeStatus.Lost || resolution.Status == ChangeStatus.Rejected)
            {
                var current = stored!;
                // The values of the change lose against a newer edit, but that edit did not decide the merge or archive: the undo counts.
                if (resolution.Status == ChangeStatus.Lost && undone.Count > 0 && !current.Deleted)
                {
                    var without = Parse(current.Payload);
                    foreach (var columns in undone) RecordStates.Copy(columns, new JsonObject(), SyncPayload.Row(without));
                    if (RowDerivation.NaturalKey(table, SyncPayload.Row(without)) is { } ownKey && w.LiveWithKey(table.Name, ownKey, uid) is { } holder)
                        return (Rejected(uid, ChangeReason.Duplicate, otherUid: holder.Uid), false);
                    w.AddHistory(current, "replaced", now);
                    var apart = Write(table, uid, without, SyncPayload.Hash(without), current.ChangedAt, current.ChangedAt);
                    if (!AfterWrite(table, apart, without, current)) return (Rejected(uid, ChangeReason.Invalid), false);
                    current = apart;
                }
                if (resolution.Status == ChangeStatus.Lost || resolution.Reason is ChangeReason.SignedConflict or ChangeReason.AmendmentConflict)
                {
                    var kind = resolution.Status == ChangeStatus.Lost ? "lost" : resolution.Reason!;
                    w.AddHistory(incomingVersion, kind, now);
                    w.AddConflict(Conflict(current, incomingVersion, kind));
                }
                return (new ChangeResult(uid, resolution.Status, current.Seq, resolution.Reason,
                    IsKeptBack(current) ? null : Parse(current.Payload)), true);
            }

            // Accepted: a new record, a fast-forward, a conflict this change won, or a restore.
            if (RowDerivation.NaturalKey(table, row) is { } key && w.LiveWithKey(table.Name, key, uid) is { } other)
                return (Rejected(uid, ChangeReason.Duplicate, otherUid: other.Uid), false);
            if (stored is not null)
            {
                w.AddHistory(stored, resolution.Overwrites ? "conflict" : "replaced", now);
                if (resolution.Overwrites) w.AddConflict(Conflict(incomingVersion, stored, "lost"));
            }

            var written = Write(table, uid, merged, hash, changedAt, change.ChangedAt);
            if (!AfterWrite(table, written, merged, stored)) return (Rejected(uid, ChangeReason.Invalid), false);
            // The computer takes the place that was put right, or the mark or column that was kept, with this answer: its next edit does not undo it before a pull.
            return (new ChangeResult(uid, ChangeStatus.Accepted, written.Seq, Payload: (placed || keptColumns) && AccessLevel.IsStaff(auth.Account.AccessLevel) ? Parse(written.Payload) : null), true);
        }

        /// <summary>
        /// Brings back the deleted record's delete group (or the record alone) and each deleted ancestor chain (§8.4): an
        /// ancestor in another delete group comes back alone with its own ancestors, never with the rest of its group. Every
        /// restored row gets a new <c>Seq</c>, parents first. Returns the Uid of a live record whose natural key a restored
        /// record would take, and then restores nothing.
        /// </summary>
        private string? Restore(StoredRow? deletedSelf, IReadOnlyList<StoredRow> deletedParents, string? excludeSelf)
        {
            var set = new Dictionary<string, StoredRow>(StringComparer.Ordinal);
            if (deletedSelf is { Deleted: true })
                foreach (var r in deletedSelf.DeleteGroup is { } g ? w.InDeleteGroup(g).Where(r => r.Deleted) : [deletedSelf])
                    set[r.Uid] = r;
            foreach (var p in deletedParents) set[p.Uid] = p;
            var pending = new Queue<StoredRow>(set.Values);
            while (pending.TryDequeue(out var r))
                if (r.ParentUid is { } parentUid && !set.ContainsKey(parentUid) && w.Find(parentUid) is { Deleted: true } parent)
                {
                    set[parent.Uid] = parent;
                    pending.Enqueue(parent);
                }

            foreach (var r in set.Values)
                if (r.NaturalKey is { } key && w.LiveWithKey(r.Table, key, r.Uid) is { } existing) return existing.Uid;

            foreach (var r in ParentsFirst(set.Values))
            {
                if (r.Uid == excludeSelf) continue;   // the accepted edit itself is written with its new payload
                w.AddHistory(r, "restored", now);
                // The account that brings a record back is its last writer: who deleted it says nothing about who vouches for it now.
                var back = r with { Seq = w.AllocateSeq(), Deleted = false, DeleteGroup = null, ChangedBy = auth.Account.Username };
                if (SiteGroupNesting.BackFrom(w, back, set.ContainsKey) is { } placed) back = back with { Payload = SyncPayload.Canonical(placed), PayloadHash = SyncPayload.Hash(placed) };
                back = back with { ClientVisible = SyncSchema.Find(back.Table) is { } t && RowDerivation.ClientVisible(w, t, SyncPayload.Row(Parse(back.Payload))) };
                w.Put(back, null);
                AfterRestoreOrDelete(back);
            }
            return null;
        }

        // ------------------------------------------------------------------ delete groups

        /// <param name="judgeFirst">Judges the delete group a record belongs to in this batch, if it has one and isn't judged yet.</param>
        public IEnumerable<(int Index, ChangeResult Result)> DeleteGroup(IReadOnlyList<(int Index, PushChange Change)> markers, string topUid,
            Action<string> judgeFirst)
        {
            var members = new List<DeleteMember>();
            var forbidden = false;
            var deletedWith = markers.Select(m => m.Change.Uid!).ToHashSet(StringComparer.Ordinal);
            foreach (var (_, change) in markers.OrderBy(m => m.Change.Uid == topUid ? 0 : 1))
            {
                if (SyncSchema.Find(change.Table ?? "") is not { IsRecord: true } table) return markers.Select(m => (m.Index, Invalid(m.Change))).ToList();
                if (IsLocalOnly(table)) return markers.Select(m => (m.Index, Rejected(m.Change.Uid!, ChangeReason.Forbidden))).ToList();
                var stored = w.Find(change.Uid!);
                if (stored is not null && stored.Table != table.Name) return markers.Select(m => (m.Index, Invalid(m.Change))).ToList();
                // A comment may go with its record (D321): the record's own delete in this batch is judged first, so the check
                // sees whether the service really deleted it. Not for an imported test: its comments hold its delete up, so they go first (Q37).
                if (RecordCommentWriteCheck.Covers(table.Name) && stored is { Deleted: false } && RecordCommentWriteCheck.EntityOf(stored) is { } entity
                    && !(w.Find(entity) is { } record && PastResultWriteCheck.IsImportedTest(record)))
                    judgeFirst(entity);
                if (!forbidden && !AccessRules.CanDelete(auth.Account, table, stored, deletedWith, w))
                {
                    // An undo of imported past results comes back on the computer that tried (Q37), so it gets the full answer below. Only to
                    // staff, who pull these rows, and only when the group is nothing else: the answer is no way to read another record.
                    // So does a draft invoice or quote that another computer issued meanwhile (D3).
                    forbidden = AccessLevel.IsStaff(auth.Account.AccessLevel) && markers.All(m => w.Find(m.Change.Uid!) is { } row && (PastResultDeletes.Covers(row) || (MoneyWriteCheck.IsLocked(row) && !IsKeptBack(row))));
                    if (!forbidden) return markers.Select(m => (m.Index, Rejected(m.Change.Uid!, ChangeReason.Forbidden))).ToList();
                }
                if (request.CatalogueVersion < SyncSchema.MinimumPushVersion(table.Name))
                    return markers.Select(m => (m.Index, Rejected(m.Change.Uid!, ChangeReason.UpgradeRequired))).ToList();
                members.Add(new DeleteMember(table, change.Uid!, SiteGroupImageCheck.GoesWith(stored, deletedWith) ? stored!.Seq : change.BaseSeq, stored is null ? null : Record(stored)));
            }

            foreach (var (_, change) in markers.Where(m => m.Change.Table == SiteGroupNesting.Groups))
                if (w.Find(change.Uid!) is { Deleted: false } group)
                    foreach (var (site, payload) in SiteGroupNesting.ClearedWith(w, request.CatalogueVersion, group, auth.DeviceUid, change.ChangedAt)) PutPlace(site, payload);

            var inGroup = members.Select(m => m.Uid).ToHashSet(StringComparer.Ordinal);
            // Imported past results (Q37): judged before the rest of the group, since what uses them may go in this batch too.
            var importRefusal = members.Select(m => w.Find(m.Uid) is { } live ? _imports.Refusal(live, inGroup, judgeFirst) : null).FirstOrDefault(r => r is not null);
            var outside = new List<DeleteMember>();
            // An account's private rows (reminders, watches, queued sends, QoL B1) go with its Users row. No other account ever pulled them, so
            // the deleting administrator's group can not name them: the service deletes them in the same group and does not count them as outside.
            var withAccount = new List<StoredRow>();
            var queue = new Queue<string>(members.Where(m => m.Stored is { Deleted: false }).Select(m => m.Uid));
            var visited = new HashSet<string>(queue, StringComparer.Ordinal);
            while (queue.TryDequeue(out var at))
                foreach (var child in w.Children(at).Where(c => !c.Deleted && visited.Add(c.Uid)))
                {
                    if ((OwnRowsWriteCheck.Covers(child.Table) || ComplianceWrites.GoesWithAccount(child.Table)) && members.Any(m => m.Uid == at && m.Table.Name == "Users"))
                        withAccount.Add(child);
                    // A row of a table this app does not know (a down mark, a visit rating): it can't name it, so it goes along too.
                    // So does a picture that another computer gave the site group since: it never keeps a group (D378).
                    else if (NewerTables.IsUnknownTo(child.Table, request.CatalogueVersion) || SiteGroupImageCheck.GoesWith(child, deletedWith)) withAccount.Add(child);
                    else if (!inGroup.Contains(child.Uid)) outside.Add(new DeleteMember(SyncSchema.Find(child.Table)!, child.Uid, null, Record(child)));
                    queue.Enqueue(child.Uid);
                }

            // A right, a skill, credentials and credits name the account through a required link: when an app that does not know them deletes the account, they go with it (a logbook does not).
            foreach (var account in members.Where(m => m.Table.Name == "Users" && m.Stored is { Deleted: false }))
                foreach (var referrer in w.LiveReferrers(account.Uid, [.. SyncSchema.RequiredLinksTo("Users")]).Where(r => ComplianceWrites.GoesWithAccount(r.Table) && !inGroup.Contains(r.Uid) && visited.Add(r.Uid)))
                    withAccount.Add(referrer);

            // A live record outside the group that points at a member through a required link (a verification made elsewhere
            // against a design) keeps the group: deleting would leave it pointing at nothing (§8.4, D189).
            var stillLinked = false;
            foreach (var member in members.Where(m => m.Stored is { Deleted: false }))
                foreach (var referrer in w.LiveReferrers(member.Uid, [.. SyncSchema.RequiredLinksTo(member.Table.Name), .. MergedRecords.LinksTo(member.Table.Name), .. MoneyWriteCheck.LinksTo(member.Table.Name)]))
                {
                    if (inGroup.Contains(referrer.Uid) || visited.Contains(referrer.Uid)) continue;
                    judgeFirst(referrer.Uid);
                    if (w.Find(referrer.Uid) is { Deleted: false }) stillLinked = true;
                }

            var resolution = ConflictResolver.ResolveDeleteGroup(members, outside);
            if (resolution is { Status: ChangeStatus.Accepted, Unchanged: false } && stillLinked)
                resolution = Resolution.Reject(ChangeReason.StillLinked);
            // Refused here and not earlier, so the answer brings the import back on the computer that deleted it.
            if (importRefusal is not null) resolution = Resolution.Reject(importRefusal);
            if (forbidden) resolution = Resolution.Reject(ChangeReason.Forbidden);
            var byUid = markers.ToDictionary(m => m.Change.Uid!, StringComparer.Ordinal);
            var results = new List<(int, ChangeResult)>();
            if (resolution.Status == ChangeStatus.Accepted)
            {
                var deleteGroup = topUid + ":" + request.BatchId;
                foreach (var member in members)
                {
                    var (index, change) = byUid[member.Uid];
                    if (resolution.Unchanged || w.Find(member.Uid) is not { Deleted: false } live)
                    {
                        results.Add((index, new ChangeResult(member.Uid, ChangeStatus.Accepted, w.Find(member.Uid)?.Seq)));
                        continue;
                    }
                    w.AddHistory(live, "deleted", now);
                    var gone = live with
                    {
                        Seq = w.AllocateSeq(), Deleted = true, DeleteGroup = deleteGroup, ClientVisible = false,
                        ChangedAt = ConflictResolver.ClampChangedAt(change.ChangedAt, now), DeviceChangedAt = change.ChangedAt,
                        ChangedBy = auth.Account.Username, DeviceUid = auth.DeviceUid
                    };
                    w.Put(gone, null);
                    AfterRestoreOrDelete(gone);
                    if (gone.Table == SiteGroupNesting.Groups)
                    {
                        _deletedGroups.Add(gone);
                        MoveUp(gone, all: false);
                    }
                    results.Add((index, new ChangeResult(member.Uid, ChangeStatus.Accepted, gone.Seq)));
                }
                if (!resolution.Unchanged)
                    foreach (var child in withAccount.Where(c => w.Find(c.Uid) is { Deleted: false }))
                    {
                        w.AddHistory(child, "deleted", now);
                        w.Put(OwnRowsWriteCheck.CancelledWithAccount(child) with { Seq = w.AllocateSeq(), Deleted = true, DeleteGroup = deleteGroup, ClientVisible = false, ChangedAt = now, DeviceChangedAt = now,
                            ChangedBy = auth.Account.Username, DeviceUid = auth.DeviceUid }, null);
                    }

                return results;
            }

            // Refused: nothing is deleted. The answer carries the group as the server holds it, so the deleting installation
            // re-inserts it at once (§6.2, §8.4); the conflicts list shows "Not deleted".
            var top = w.Find(topUid);
            // Never a row kept back from this account or app, in the group or as a member's current version.
            var restoredGroup = top is { Deleted: false }
                ? Subtree(top).Where(r => !IsKeptBack(r)).Select(Pulled).ToList()
                : [];
            if (top is not null)
                w.AddConflict(new ConflictEntry(now, top.Table, top.Uid, resolution.Reason!, top.Seq, top.ChangedBy, top.DeviceUid, top.Payload,
                    ConflictResolver.ClampChangedAt(byUid[topUid].Change.ChangedAt, now), auth.Account.Username, auth.DeviceUid));
            foreach (var member in members)
            {
                var current = w.Find(member.Uid);
                results.Add((byUid[member.Uid].Index, new ChangeResult(member.Uid, ChangeStatus.Rejected, current?.Seq, resolution.Reason,
                    current is null || IsKeptBack(current) ? null : Parse(current.Payload),
                    member.Uid == topUid ? restoredGroup : null)));
            }
            return results;
        }

        /// <summary>
        /// The sites and groups that another computer put in a site group deleted here go up to the group it was in, as the app does with
        /// those it knows. Not yet one this push deletes too (<paramref name="all"/>): it may go.
        /// </summary>
        private void MoveUp(StoredRow group, bool all)
        {
            foreach (var member in SiteGroupNesting.MembersOf(w, group.Uid).Where(m => all || !DeletedInThisPush(m.Uid)))
                PutPlace(member, SiteGroupNesting.MovedUp(w, member, group.Uid));
        }

        private readonly List<StoredRow> _deletedGroups = [];

        /// <summary>After every delete of the push is judged: what stayed of it goes up too (a site with a signed test, a group changed elsewhere).</summary>
        public void MoveUpWhatStayed()
        {
            foreach (var group in _deletedGroups) MoveUp(group, all: true);
        }

        /// <summary>Writes a site or group with another place. Its change time stays: the move is no edit that beats a person's.</summary>
        private void PutPlace(StoredRow member, JsonObject payload)
        {
            w.AddHistory(member, "replaced", now);
            w.Put(member with { Seq = w.AllocateSeq(), Payload = SyncPayload.Canonical(payload), PayloadHash = SyncPayload.Hash(payload) }, null);
        }

        private List<StoredRow> Subtree(StoredRow top)
        {
            var rows = new List<StoredRow> { top };
            var queue = new Queue<string>([top.Uid]);
            var seen = new HashSet<string>(StringComparer.Ordinal) { top.Uid };
            while (queue.TryDequeue(out var at))
                foreach (var child in w.Children(at).Where(c => !c.Deleted && seen.Add(c.Uid)))
                {
                    rows.Add(child);
                    queue.Enqueue(child.Uid);
                }
            return rows;
        }

        // ------------------------------------------------------------------ writing

        private StoredRow Write(TableDef table, string uid, JsonObject payload, string hash, DateTimeOffset changedAt, DateTimeOffset deviceChangedAt)
        {
            var version = Version(table, uid, SyncPayload.Row(payload), payload, hash, changedAt, deviceChangedAt, w.AllocateSeq(), false);
            w.Put(version, RowDerivation.FileHashes(payload));
            return version;
        }

        private StoredRow Version(TableDef table, string uid, JsonObject row, JsonObject payload, string hash, DateTimeOffset changedAt,
            DateTimeOffset deviceChangedAt, long seq, bool deleted) =>
            new(table.Name, uid, seq, RowDerivation.SiteUid(w, table, uid, row), RowDerivation.ParentUid(table, row),
                AccessRules.OwnerOf(table, uid, row), RowDerivation.VisibleVia(table, row), RowDerivation.NaturalKey(table, row),
                !deleted && RowDerivation.ClientVisible(w, table, row), deleted, null, hash, SyncPayload.Canonical(payload), changedAt, deviceChangedAt,
                auth.Account.Username, auth.DeviceUid);

        /// <summary>Accounts, scope resets and visibility that follow from a written record. False refuses the change.</summary>
        private bool AfterWrite(TableDef table, StoredRow written, JsonObject payload, StoredRow? before)
        {
            // A comment's role (D338), fixed by the account that writes it now.
            if (RecordCommentWriteCheck.Covers(table.Name))
            {
                var comment = SyncPayload.Row(payload);
                w.MarkComment(written.Uid, written.Seq, RecordCommentWriteCheck.ItemOf(comment), RecordCommentWriteCheck.RoleOnWrite(auth.Account, comment));
            }
            if (table.Name == "Users")
            {
                var row = SyncPayload.Row(payload);
                if (Text(row, "Username") is not { Length: > 0 } username || AccessLevel.FromPayload(row["AccessLevel"]) is not { } level) return false;
                // A suspended account (ADM.03) is disabled and signed out everywhere, as a deleted one is; its last day (ADM.10) is kept.
                if (!w.SyncAccount(written.Uid, username, level, disabled: IsSuspended(row), Account.ParseDay(Text(row, "ActiveUntil")), now)) return false;
                var sitesBefore = before is null ? null : SyncPayload.Children(Parse(before.Payload))?["ClientSites"];
                if (before is null || before.Deleted || SyncPayload.Canonical(sitesBefore) != SyncPayload.Canonical(SyncPayload.Children(payload)?["ClientSites"])
                    || SyncPayload.Canonical(SyncPayload.Row(Parse(before.Payload))[ClientAreas.Column]) != SyncPayload.Canonical(row[ClientAreas.Column]))   // its area (Q77)
                    w.RequireScopeReset(written.Uid);
            }
            // What ties a record to its area changed (a unit's modality, a message's unit): the accounts with an area pull again (Q77).
            else if (before is not null && ClientAreas.TieOf(table.Name) is { } tie
                     && ClientAreas.Signature(tie, payload) != ClientAreas.Signature(tie, Parse(before.Payload)))
                w.RequireAreaReset();

            if (MergedRecords.Covers(table.Name))
            {
                if (MergedRecords.Follow(w, written, before)) w.RequireScopeReset(null);
            }
            else if (before is not null && before.SiteUid != written.SiteUid)
            {
                w.MoveDescendants(written.Uid, written.SiteUid);
                w.RequireScopeReset(null);
            }

            // D-NEW-B3G2a: patient details turned off: the stored requests lose their patient too.
            if (string.Equals(table.Name, AppSettingScope.Table, StringComparison.OrdinalIgnoreCase))
                FetalDoseWriteCheck.ClearPatients(w, written, before, now, auth.Account.Username);

            if (before is null || before.Deleted || before.ClientVisible != written.ClientVisible) Propagate(written.Uid);
            return true;
        }

        /// <summary>A Users record with a <c>SuspendedDate</c> (ADM.03): its account may not sign in.</summary>
        private static bool IsSuspended(JsonObject row) => !string.IsNullOrWhiteSpace(Text(row, "SuspendedDate"));

        private void AfterRestoreOrDelete(StoredRow row)
        {
            if (row.Table == "Users" && SyncPayload.Row(Parse(row.Payload)) is var r && Text(r, "Username") is { } username && AccessLevel.FromPayload(r["AccessLevel"]) is { } level)
                w.SyncAccount(row.Uid, username, level, row.Deleted || IsSuspended(r), Account.ParseDay(Text(r, "ActiveUntil")), now);
            if (row.Table is "Sites" or "Units") w.RequireScopeReset(null);   // a client's scope changed shape: it pulls its whole scope again (§6.5)
            Propagate(row.Uid);
        }

        /// <summary>
        /// Re-judges the records whose client visibility follows this one (a series after its test session became Complete),
        /// with a new <c>Seq</c> when it changes, so client accounts pull the record or a delete for it (§10.2).
        /// </summary>
        private void Propagate(string uid)
        {
            var queue = new Queue<string>([uid]);
            var seen = new HashSet<string>(StringComparer.Ordinal) { uid };
            while (queue.TryDequeue(out var at))
                foreach (var dependent in w.VisibleVia(at))
                {
                    if (SyncSchema.Find(dependent.Table) is not { } table || dependent.Deleted || !seen.Add(dependent.Uid)) continue;
                    var visible = RowDerivation.ClientVisible(w, table, SyncPayload.Row(Parse(dependent.Payload)));
                    if (visible == dependent.ClientVisible) continue;
                    w.Put(dependent with { Seq = w.AllocateSeq(), ClientVisible = visible }, null);
                    queue.Enqueue(dependent.Uid);
                }
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>
        /// Patient fields and local keys must never reach the server (D-1 = A, U3): a change naming a local key, local-only or
        /// derived column, of the root or a child, or a transformed column with more than its reduced value (a full exam date), is refused. Unknown columns (a newer app) are kept (§6.6).
        /// </summary>
        private static bool ColumnsAllowed(TableDef table, JsonObject row, JsonObject? children)
        {
            // A child row may carry its own Uid (catalogue 14, D200); a root's is the change's own and never in the row.
            static bool Allowed(TableDef t, JsonObject r) =>
                r.All(p => t.Column(p.Key) is not { Kind: ColumnKind.LocalKey or ColumnKind.LocalOnly or ColumnKind.Derived }
                           && (t.IsChild || t.Column(p.Key) is not { Kind: ColumnKind.Uid })
                           && (t.Column(p.Key) is not { Transform: { } transform } || SyncTransform.IsValidWire(transform, p.Value)));

            if (!Allowed(table, row)) return false;
            if (children is null) return true;
            var childTables = SyncSchema.ChildrenOf(table.Name);
            foreach (var (name, value) in children)
            {
                if (childTables.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal)) is not { } child || value is not JsonArray rows)
                    return false;
                if (rows.Any(r => r is not JsonObject o || !Allowed(child, o))) return false;
            }
            return true;
        }

        private ConflictEntry Conflict(StoredRow winner, StoredRow loser, string kind) =>
            new(now, loser.Table, loser.Uid, kind, winner.Seq == 0 ? null : winner.Seq, winner.ChangedBy, winner.DeviceUid,
                loser.Payload, loser.ChangedAt, loser.ChangedBy, loser.DeviceUid);

        private static string? Text(JsonObject row, string column) =>
            row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

        private static ChangeResult Rejected(string uid, string reason, string? otherUid = null) =>
            new(uid, ChangeStatus.Rejected, Reason: reason, OtherUid: otherUid);

        private static StoredRecord Record(StoredRow row) => new(row.Seq, row.Deleted, row.ChangedAt, Parse(row.Payload), row.PayloadHash);

        private static JsonObject Parse(string payload) => JsonNode.Parse(payload)!.AsObject();

        private static IEnumerable<StoredRow> ParentsFirst(IEnumerable<StoredRow> rows)
        {
            var byUid = rows.ToDictionary(r => r.Uid, StringComparer.Ordinal);
            int Depth(StoredRow r)
            {
                var depth = 0;
                for (var at = r; at.ParentUid is { } p && byUid.TryGetValue(p, out var parent) && depth < 64; at = parent) depth++;
                return depth;
            }
            return byUid.Values.OrderBy(Depth).ThenBy(r => r.Seq).ToList();
        }
    }

    /// <summary>A stored record as a pull would send it.</summary>
    public static PulledChange Pulled(StoredRow row)
    {
        if (row.Deleted) return new PulledChange(row.Table, row.Uid, row.Seq, SyncOp.Delete, row.ChangedAt, row.ChangedBy);
        var payload = JsonNode.Parse(row.Payload)!.AsObject();
        return new PulledChange(row.Table, row.Uid, row.Seq, SyncOp.Upsert, row.ChangedAt, row.ChangedBy,
            (JsonObject)SyncPayload.Row(payload).DeepClone(), SyncPayload.Children(payload)?.DeepClone() as JsonObject);
    }
}
