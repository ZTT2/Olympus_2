using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services.Sync;

namespace Olympus_2.Services;

/// <summary>A link as it was just made: its full address, which is shown once, and when it ends (local time).</summary>
public sealed record NewLink(string Address, DateTime EndsAt);

/// <summary>What the app asks of the sync service about expiring links; tests use their own.</summary>
public interface IExpiringLinkCalls
{
    /// <summary>Makes a link; for a report, <paramref name="pdf"/> goes to the service's file store first and the link names its hash.</summary>
    Task<NewLink> CreateAsync(CreateLinkRequest request, byte[]? pdf, CancellationToken cancel);

    Task<IReadOnlyList<LinkInfo>> ListAsync(CancellationToken cancel);
    Task RevokeAsync(string uid, CancellationToken cancel);
}

/// <summary>
/// Expiring links in the app (Q87, Q91): the practice setting and the calls to the sync service, which keeps the links. The address of a
/// link is a secret: it is shown once, never stored and never logged here.
/// </summary>
public sealed class ExpiringLinkCalls(SyncContext context) : IExpiringLinkCalls
{
    public const string OffText = "Expiring links are turned off. An administrator turns them on in Multi-user Sync.";
    public const string NoServiceText = "An expiring link needs the sync server. Connect in Settings › Multi-user Sync.";

    /// <summary>The calls for the signed-in account, or null when this computer does not sync.</summary>
    public static IExpiringLinkCalls? Current() =>
        AppSyncSetup.IsSetUpFor(GlobalConfig.currentUser, GlobalConfig.ConnectionString)
        && AppSyncSetup.ContextFor(GlobalConfig.currentUser, GlobalConfig.ConnectionString, GlobalConfig.assetsRoot) is { } context ? new ExpiringLinkCalls(context) : null;

    /// <summary>The practice setting as this computer last synced it; the service decides with its own copy.</summary>
    public static bool IsOn => ExpiringLinks.IsOnValue(AppSettings.Get(ExpiringLinks.SettingKey));

    /// <summary>
    /// The change number under which the sync service has the record as it is here; null when the record was never synced or has a change
    /// that waits for the sync.
    /// </summary>
    public static long? SyncedSeq(string table, string uid)
    {
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "SyncRowState") || !Db.TableExists(connection, "SyncOutbox")) return null;
        return Db.Query(connection, """
                                    SELECT s.Seq FROM SyncRowState s WHERE s.TableName = $t AND s.RowUid = $u
                                       AND NOT EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = s.TableName AND o.RowUid = s.RowUid)
                                    """, r => (long?)r.GetInt64(0), ("$t", table), ("$u", uid)).FirstOrDefault();
    }

    /// <summary>Turns the feature on or off for the practice (administrators; audited). Off ends every open link for good, also when it goes on again.</summary>
    public static void Turn(bool on)
    {
        if (GlobalConfig.currentUser is not { IsAdministrator: true }) throw new UnauthorizedAccessException("Only an administrator turns expiring links on or off.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = ExpiringLinks.IsOnValue(AppSettings.Get(transaction, ExpiringLinks.SettingKey));
        if (before == on) return;
        AppSettings.Set(transaction, ExpiringLinks.SettingKey, on ? ExpiringLinks.NewOnValue() : "0");
        AuditTrail.Record(transaction, "Setting", ExpiringLinks.SettingKey, AuditTrail.Changed, "Expiring links", before ? "On" : "Off", on ? "On" : "Off");
        transaction.Commit();
    }

    public async Task<NewLink> CreateAsync(CreateLinkRequest request, byte[]? pdf, CancellationToken cancel)
    {
        var root = context.Http.BaseAddress ?? throw new SyncRefusedException("invalid_response", "The sync service address is not set.");
        var client = new SyncClient(context);
        if (pdf is not null)
        {
            var sha = Convert.ToHexStringLower(SHA256.HashData(pdf));
            if ((await client.MissingFilesAsync([sha], cancel).ConfigureAwait(false)).Count > 0)
                await client.UploadFileAsync(sha, () => new MemoryStream(pdf, writable: false), cancel).ConfigureAwait(false);
            request = request with { FileSha256 = sha };
        }

        var link = await client.CreateLinkAsync(request, cancel).ConfigureAwait(false);
        return new NewLink(ExpiringLinks.Address(root, link.Token), link.ExpiresAt.LocalDateTime);
    }

    public Task<IReadOnlyList<LinkInfo>> ListAsync(CancellationToken cancel) => new SyncClient(context).LinksAsync(cancel);

    public Task RevokeAsync(string uid, CancellationToken cancel) => new SyncClient(context).RevokeLinkAsync(uid, cancel);
}
