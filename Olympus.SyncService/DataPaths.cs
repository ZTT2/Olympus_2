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
    }

    public string Root { get; }
    public string RowStore { get; }
    public string Blobs { get; }
    public string Backups { get; }
}
