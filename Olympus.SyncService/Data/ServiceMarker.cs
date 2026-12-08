using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Olympus.SyncService.Data;

/// <summary>
/// The restore marker (D213): an id the backups don't carry, so the computers can tell that the service was restored.
/// It is a small JSON file beside the row store (<c>restore-marker</c>), never inside it: Litestream copies only
/// <c>rows.db</c> and the nightly rclone copy only <c>blobs/</c> and <c>backups/</c>. At start-up a new id is made when the
/// file is missing (a new or lost volume) or when the row store's <c>Seq</c> is below the highest <c>Seq</c> the file has
/// seen committed (the row store was restored onto the same volume). <see cref="RestoredSeq"/> is the <c>Seq</c> the new id
/// started at: every change above it that a computer saw accepted or pulled before the restore is gone from the service.
/// <c>/sync/hello</c> returns both; a computer that sees a different id sends its own accepted changes above
/// <see cref="RestoredSeq"/> again, re-checks its files and pulls from 0.
/// </summary>
public sealed class ServiceMarker
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string _path;
    private readonly object _gate = new();
    private State _state;

    private ServiceMarker(string path, State state)
    {
        _path = path;
        _state = state;
    }

    /// <summary>The id of this service's data since its last restore (or since it was set up).</summary>
    public string RestoreId => _state.RestoreId;

    /// <summary>The row store's <c>Seq</c> when <see cref="RestoreId"/> was made.</summary>
    public long RestoredSeq => _state.RestoredSeq;

    /// <summary>
    /// When <see cref="RestoreId"/> was made (D299): a device last seen before it may have refreshed its sign-in after the
    /// restored point, so it may resume with its resume key. Null for a marker written before D299 (no resume).
    /// </summary>
    public DateTimeOffset? MadeAt => _state.MadeAt;

    /// <summary>Reads the marker, or makes a new id when the file is missing, unreadable or ahead of the row store.</summary>
    public static ServiceMarker Load(string path, long currentSeq, ILogger? log = null, DateTimeOffset? now = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        State? stored = null;
        try
        {
            if (File.Exists(path)) stored = JsonSerializer.Deserialize<State>(File.ReadAllText(path), Json);
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            log?.LogWarning(e, "The restore marker could not be read; a new one is made.");
        }

        if (stored is { RestoreId.Length: > 0 } && currentSeq >= stored.HighestSeq)
            return new ServiceMarker(path, stored with { HighestSeq = Math.Max(stored.HighestSeq, currentSeq) });

        var state = new State(NewId(), currentSeq, currentSeq, now ?? DateTimeOffset.UtcNow);
        if (stored is not null)
            log?.LogWarning("The row store is at Seq {Current}, below the {Highest} this service had committed: it was restored. " +
                            "New restore marker {Id}; the computers send their newer changes again.", currentSeq, stored.HighestSeq, state.RestoreId);
        else
            log?.LogInformation("New restore marker {Id} at Seq {Seq}.", state.RestoreId, currentSeq);
        var marker = new ServiceMarker(path, state);
        marker.Write(state);
        return marker;
    }

    /// <summary>
    /// Records that changes up to <paramref name="seq"/> are committed. Called by the row store's single writer after each
    /// commit that numbered changes, so the file is never behind what Litestream can have copied.
    /// </summary>
    public void Committed(long seq)
    {
        lock (_gate)
        {
            if (seq <= _state.HighestSeq) return;
            _state = _state with { HighestSeq = seq };
            Write(_state);
        }
    }

    private void Write(State state)
    {
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state, Json));
        File.Move(temp, _path, overwrite: true);
    }

    private static string NewId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    private sealed record State(string RestoreId, long RestoredSeq, long HighestSeq, DateTimeOffset? MadeAt = null);
}
