namespace Olympus.SyncService;

/// <summary>The folders under <see cref="SyncOptions.DataFolder"/>.</summary>
public sealed class DataPaths
{
    public DataPaths(string root)
    {
        Root = Path.GetFullPath(root);
        RowStore = Path.Combine(Root, "rows.db");
        Blobs = Path.Combine(Root, "blobs");
        Backups = Path.Combine(Root, "backups");
        RefreshKey = Path.Combine(Root, "refresh.key");
        RestoreMarker = Path.Combine(Root, "restore-marker");
        AccessLog = Path.Combine(Root, "access-log");
    }

    public string Root { get; }
    public string RowStore { get; }
    public string Blobs { get; }
    public string Backups { get; }

    /// <summary>File holding the secret for refresh-token chains.</summary>
    public string RefreshKey { get; }

    /// <summary>The restore marker file (<see cref="Data.ServiceMarker"/>, D213): not in any backup, on purpose.</summary>
    public string RestoreMarker { get; }

    /// <summary>The access-log exports (D227), copied to the bucket by the backup sidecar, which stamps them in <c>copied/</c>.</summary>
    public string AccessLog { get; }
}
