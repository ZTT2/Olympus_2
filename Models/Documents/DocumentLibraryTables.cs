using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Records;

namespace Olympus_2.Models.Documents;

/// <summary>
/// The tables of the Resources page's document features (ideas wave RES): bookmarks and citations (shared block #23), pins and recent
/// reads (RES.01), collections (RES.03), client shares (RES.14) and a reference model's software versions (RES.13). Created with
/// the Resources tables (<see cref="ReferenceDataManager.CreateTables"/>); every row goes with its document, site or model.
/// </summary>
public static class DocumentLibraryTables
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        foreach (var sql in new[]
                 {
                     """
                     CREATE TABLE IF NOT EXISTS DocumentBookmarks (
                         ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                         ResourceID  INTEGER NOT NULL,
                         Page  INTEGER,
                         Label  TEXT,
                         CreatedBy  TEXT,
                         CreatedAt  TEXT);
                     """,
                     """
                     CREATE TABLE IF NOT EXISTS DocumentCitations (
                         ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                         ResourceID  INTEGER NOT NULL,
                         Page  INTEGER,
                         OwnerKind  TEXT NOT NULL,
                         OwnerKey  TEXT NOT NULL,
                         OwnerLabel  TEXT,
                         CreatedAt  TEXT);
                     """,
                     """
                     CREATE TABLE IF NOT EXISTS ResourcePins (
                         ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                         UserID  INTEGER NOT NULL,
                         ResourceID  INTEGER NOT NULL,
                         Kind  TEXT NOT NULL,
                         At  TEXT);
                     """,
                     """
                     CREATE TABLE IF NOT EXISTS ResourceCollections (
                         ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                         Name  TEXT NOT NULL,
                         CreatedBy  TEXT,
                         ModifiedAt  TEXT);
                     """,
                     """
                     CREATE TABLE IF NOT EXISTS ResourceCollectionItems (
                         CollectionID  INTEGER NOT NULL,
                         ResourceID  INTEGER NOT NULL,
                         SortOrder  INTEGER NOT NULL DEFAULT 0,
                         PRIMARY KEY (CollectionID, ResourceID));
                     """,
                     """
                     CREATE TABLE IF NOT EXISTS ResourceShares (
                         ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                         ResourceID  INTEGER NOT NULL,
                         SiteID  INTEGER NOT NULL,
                         SharedBy  TEXT,
                         SharedAt  TEXT);
                     """,
                     """
                     CREATE TABLE IF NOT EXISTS ReferenceSoftwareVersions (
                         ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                         ModelID  INTEGER NOT NULL,
                         Version  TEXT NOT NULL,
                         ReleaseDate  TEXT,
                         Notes  TEXT,
                         CreatedAt  TEXT);
                     """,
                     "CREATE INDEX IF NOT EXISTS IX_DocumentBookmarks_Resource ON DocumentBookmarks(ResourceID);",
                     "CREATE INDEX IF NOT EXISTS IX_DocumentCitations_Resource ON DocumentCitations(ResourceID);",
                     "CREATE INDEX IF NOT EXISTS IX_DocumentCitations_Owner ON DocumentCitations(OwnerKind, OwnerKey);",
                     "CREATE INDEX IF NOT EXISTS IX_ResourcePins_User ON ResourcePins(UserID, Kind);",
                     "CREATE INDEX IF NOT EXISTS IX_ResourceShares_Site ON ResourceShares(SiteID);",
                     "CREATE INDEX IF NOT EXISTS IX_ReferenceSoftwareVersions_Model ON ReferenceSoftwareVersions(ModelID);"
                 })
            Db.Execute(connection, sql);
    }

    /// <summary>Removes everything that hangs off a document, inside the caller's delete transaction.</summary>
    public static void DeleteForResource(SqliteTransaction transaction, int resourceId)
    {
        foreach (var table in new[] { "DocumentBookmarks", "DocumentCitations", "ResourcePins", "ResourceCollectionItems", "ResourceShares" })
            Db.Execute(transaction, $"DELETE FROM {table} WHERE ResourceID = $id", ("$id", resourceId));
        Db.Execute(transaction, "UPDATE Resources SET SupersededByID = NULL WHERE SupersededByID = $id", ("$id", resourceId));
        RecordTags.DeleteAll(transaction, DocumentEntity, resourceId);
        RecordComments.DeleteAll(transaction, DocumentEntity, resourceId);
    }

    /// <summary>Removes a deleted site's document shares, inside the site's delete transaction.</summary>
    public static void DeleteForSite(SqliteTransaction transaction, int siteId)
    {
        var documents = Db.Query(transaction, "SELECT DISTINCT ResourceID FROM ResourceShares WHERE SiteID = $id", reader => reader.GetInt32(0), ("$id", siteId));
        Db.Execute(transaction, "DELETE FROM ResourceShares WHERE SiteID = $id", ("$id", siteId));
        foreach (var document in documents) DocumentShares.UpdateFlag(transaction, document);
    }

    /// <summary>Removes a deleted reference model's software versions, inside its delete transaction.</summary>
    public static void DeleteForModel(SqliteTransaction transaction, int modelId) =>
        Db.Execute(transaction, "DELETE FROM ReferenceSoftwareVersions WHERE ModelID = $id", ("$id", modelId));

    /// <summary>The audit entity name of a resource document: tags and notes on a document are filed under it.</summary>
    public const string DocumentEntity = "Resource";
}
