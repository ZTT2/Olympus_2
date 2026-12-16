using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services.Sync;

/// <summary>The scope reset of a client account's computer (§6.5, Q77).</summary>
public static partial class SyncEngine
{
    /// <summary>"1" while a client account's scope reset (§6.5) has begun on this computer and not ended: the next run does it again, whatever the service says.</summary>
    public const string ScopeResetPendingKey = "ScopeResetPending";

    /// <summary>
    /// A client account's scope reset (§6.5): pull the whole scope from <c>after=0</c>, then remove every local record the
    /// pull did not name (its children and files' registry entries with it), under <c>SyncApplying</c>. Records with an
    /// unsent change, local-only rows and the signed-in account's own row stay.
    /// </summary>
    private static async Task ScopeResetAsync(SyncContext context, SyncClient client, SyncApplier applier, string? ownUserUid, CancellationToken cancel)
    {
        context.Log.Info("Scope reset: pulling this account's whole scope");
        SetState(context, ScopeResetPendingKey, "1");   // the service counts it as done once it gave its last page, this computer once the rest is removed
        var seen = new HashSet<string>(StringComparer.Ordinal);
        await PullAllAsync(context, client, applier, cancel, from: 0, seen).ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        var removed = applier.RemoveOutsideScope(seen, ownUserUid);
        SetState(context, ScopeResetPendingKey, null);
        context.Log.Info($"Scope reset: {removed} records outside the scope removed");
    }
}
