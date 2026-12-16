using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// What the service log says about an email that Send later holds (Q90): "queued" until the sync service said what became of it. The service can
/// refuse the address or fail, and the sender can cancel, so the log says "Emailed" only after the send is marked Sent.
/// </summary>
public static partial class ServiceDeskEmail
{
    /// <summary>The time the send was made names it in the log: the sender can move the time it goes out.</summary>
    private static string QueuedKey(string address, DateTime made) => $"Email to {address} queued on {made.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}";

    /// <summary>"Email to desk@example.com queued on 2026-12-15 17:06:31 for 2026-12-16 08:00, not sent yet".</summary>
    public static string QueuedText(int sendId, string address, DateTime goesOut)
    {
        var made = Db.Query("SELECT CreatedAt FROM ScheduledSends WHERE ID = $id", r => Local(r.Str(0)), ("$id", sendId)).FirstOrDefault() ?? DateTime.Now;
        return $"{QueuedKey(address, made)} for {goesOut.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}, not sent yet";
    }

    private static DateTime? Local(string? utc) =>
        DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? at.ToLocalTime() : null;

    /// <summary>
    /// Writes into the service log what became of the signed-in account's queued emails: sent, not sent and why, or cancelled. Returns how many
    /// service calls changed.
    /// </summary>
    public static int SettleQueued()
    {
        if (GlobalConfig.currentUser is not { UserId: { } me } user || ClientAccess.IsClient(user) || !user.CanUsePhysicistApplications) return 0;
        var calls = Db.Query("SELECT ID, Description FROM ServiceCalls WHERE Description LIKE '%, not sent yet%'", r => (Id: r.GetInt32(0), Text: r.Str(1) ?? ""));
        if (calls.Count == 0) return 0;
        var done = Db.Query("SELECT Recipients, CreatedAt, State, SentAt, Problem FROM ScheduledSends WHERE UserID = $u AND Kind = 'Email' AND State <> 'Queued'",
            r => (To: r.Str(0) ?? "", Made: Local(r.Str(1)), State: r.Str(2), Sent: Local(r.Str(3)), Problem: r.Str(4)), ("$u", me)).Where(s => s.Made is not null).ToList();
        var changed = 0;
        foreach (var (id, text) in calls)
        {
            var now = done.Aggregate(text, (t, s) => Regex.Replace(t, Regex.Escape(QueuedKey(s.To, s.Made!.Value)) + @" for [\d\- :]+, not sent yet", _ => s.State switch
            {
                ScheduledSends.Sent => $"Emailed {s.To} on {(s.Sent ?? s.Made.Value).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}",
                ScheduledSends.Cancelled => $"Email to {s.To} cancelled, not sent",
                _ => $"Email to {s.To} not sent{(s.Problem.NullIfBlank() is { } why ? $" ({why.TrimEnd('.')})" : "")}"
            }));
            if (now == text || ServiceCalls.GetByIds([id]).GetValueOrDefault(id) is not { } call) continue;
            ServiceCalls.Update(id, call.OpenedDate, call.ClosedDate, call.Vendor, now);
            changed++;
        }
        return changed;
    }

    /// <summary>After a sync run: <see cref="SettleQueued"/>; a failure is logged and the next run tries again.</summary>
    public static void SettleAfterSync()
    {
        try
        {
            SettleQueued();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn("The service log could not be updated with the state of queued emails.", e);
        }
    }
}
