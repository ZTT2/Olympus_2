using System.Globalization;

namespace Olympus.SyncService.Data;

/// <summary>
/// Every device and account sign-out the service made, appended to a small text file beside the row store (<c>revocations</c>),
/// never inside it (D299). A restore rolls <c>rows.db</c> back, revocations included; this file is not in any backup, like the
/// restore marker, so a device revoked after the restored point still can't resume with its key. Lines:
/// <c>device &lt;uid&gt; &lt;unix seconds&gt;</c> and <c>account &lt;uid&gt; &lt;unix seconds&gt;</c>. On a new volume the file is
/// gone too; the runbook's "revoke again" step covers that case.
/// </summary>
public sealed class RevocationJournal(string path)
{
    private readonly Lock _gate = new();

    public string Path { get; } = path;

    public void Device(string deviceUid, DateTimeOffset at) => Append("device", deviceUid, at);

    /// <summary>All of an account's devices were signed out at <paramref name="at"/> (its user was deleted).</summary>
    public void Account(string accountUid, DateTimeOffset at) => Append("account", accountUid, at);

    /// <summary>
    /// True when the device was revoked, or its account's devices were signed out after <paramref name="lastSeen"/>; also true
    /// when the file can't be read (a resume is refused rather than allowed on an unknown state).
    /// </summary>
    public bool Blocks(string deviceUid, string accountUid, DateTimeOffset lastSeen)
    {
        lock (_gate)
        {
            if (!File.Exists(Path)) return false;
            try
            {
                foreach (var line in File.ReadLines(Path))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 3) continue;
                    if (parts[0] == "device" && parts[1] == deviceUid) return true;
                    if (parts[0] == "account" && parts[1] == accountUid
                        && long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                        && DateTimeOffset.FromUnixTimeSeconds(seconds) > lastSeen) return true;
                }
            }
            catch (IOException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }

        return false;
    }

    // The revocation in rows.db is what signs the device out now; this line only keeps it across a restore, so a write that
    // fails doesn't undo the sign-out (the runbook's "revoke again" step is the fallback).
    private void Append(string kind, string uid, DateTimeOffset at)
    {
        lock (_gate)
        {
            try
            {
                File.AppendAllText(Path, $"{kind} {uid} {at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)}\n");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                WriteFailed?.Invoke(e);
            }
        }
    }

    /// <summary>Told when a line could not be written (the service logs it).</summary>
    public Action<Exception>? WriteFailed { get; set; }
}
