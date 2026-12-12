using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to the per-account training tables (D318, <see cref="TrainingWrites"/>): a sign-off is added
/// only, in the pushing physicist's or administrator's own name, for another account; a drill result is added only, by the account
/// that took the drill; flashcard boxes are written by their own account. A trainee writes its own drill results and flashcards
/// only; a client account none. Sending back the stored row unchanged is no change. On accept, a new sign-off's
/// <c>SignedBy</c> holds the signer's display name. Deletes are in <see cref="AccessRules.CanDelete"/>.
/// </summary>
public static class TrainingWriteCheck
{
    public static bool Allows(Account account, TableDef table, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows)
    {
        if (account.UserUid is not { } me || rows is null) return false;
        var administrator = account.AccessLevel == AccessLevel.Administrator;
        var trainee = account.AccessLevel == AccessLevel.Trainee;
        if (!AccessLevel.IsStaff(account.AccessLevel) && !(trainee && TrainingWrites.TraineeMayWrite(table.Name))) return false;

        if (stored is not null && storedPayload is not null)
        {
            if (!stored.Deleted && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload)) return true;
            // A deleted row comes back only from an administrator (restore by edit, §8.4).
            if (stored.Deleted && !administrator) return false;
        }

        var row = SyncPayload.Row(merged);
        var before = storedPayload is null ? null : SyncPayload.Row(storedPayload);
        if (TrainingWrites.Problem(table.Name, row, before, me, AccessLevel.IsStaff(account.AccessLevel), administrator) is not null) return false;

        if (before is null && string.Equals(table.Name, TrainingWrites.SignOffs, StringComparison.OrdinalIgnoreCase))
        {
            if (rows.Find(me) is not { Deleted: false } user) return false;
            row[TrainingWrites.SignerNameColumn] = ClientWrites.DisplayName(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject()));
        }
        return true;
    }
}
