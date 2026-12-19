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
        Revocations = Path.Combine(Root, "revocations");
        AccessLog = Path.Combine(Root, "access-log");
        Commons = Path.Combine(Root, "commons.db");
    }

    public string Root { get; }
    public string RowStore { get; }
    public string Blobs { get; }
    public string Backups { get; }

    /// <summary>File holding the secret for refresh-token chains.</summary>
    public string RefreshKey { get; }

    /// <summary>The restore marker file (<see cref="Data.ServiceMarker"/>, D213): not in any backup, on purpose.</summary>
    public string RestoreMarker { get; }

    /// <summary>The sign-outs kept across a restore (<see cref="Data.RevocationJournal"/>, D299): not in any backup, on purpose.</summary>
    public string Revocations { get; }

    /// <summary>The access-log exports (D228), copied to the bucket by the backup sidecar, which stamps them in <c>copied/</c>.</summary>
    public string AccessLog { get; }

    /// <summary>The benchmark commons (B3.34): a database of its own, so it never touches the row store or the access log.</summary>
    public string Commons { get; }
}
