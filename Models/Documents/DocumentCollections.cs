using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Records;

namespace Olympus_2.Models.Documents;

/// <summary>A named, ordered set of Resources documents ("Annual ACR packet"): its documents' IDs in reading order (RES.03).</summary>
public sealed record DocumentCollection(int Id, string Name, IReadOnlyList<int> ResourceIds)
{
    public int Count => ResourceIds.Count;

    /// <summary>"Annual ACR packet · 4 documents".</summary>
    public string Display => $"{Name} · {Count.Plural("document", "documents")}";
}

/// <summary>
/// Document collections (RES.03; glossary: document collection): named lists of Resources documents in an order the user sets, opened
/// one after another in the document viewer. Tables <c>ResourceCollections</c> and <c>ResourceCollectionItems</c> (synced, staff
/// only, created by <see cref="DocumentLibraryTables"/>). Every write needs an account that can edit; a document's delete removes its
/// items (<see cref="DocumentLibraryTables.DeleteForResource"/>).
/// </summary>
public static class DocumentCollections
{
    public const int MaxNameLength = 80;

    /// <summary>Every collection, by name, with its documents in order.</summary>
    public static List<DocumentCollection> All()
    {
        var items = Db.Query("SELECT CollectionID, ResourceID FROM ResourceCollectionItems ORDER BY CollectionID, SortOrder, ResourceID",
                reader => (Collection: reader.GetInt32(0), Resource: reader.GetInt32(1)))
            .GroupBy(i => i.Collection)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<int>)g.Select(i => i.Resource).ToList());
        return Db.Query("SELECT ID, Name FROM ResourceCollections ORDER BY Name COLLATE NOCASE, ID",
                reader => (Id: reader.GetInt32(0), Name: reader.Str(1) ?? ""))
            .Select(c => new DocumentCollection(c.Id, c.Name, items.GetValueOrDefault(c.Id) ?? Array.Empty<int>()))
            .ToList();
    }

    /// <summary>One collection, or null when it is gone.</summary>
    public static DocumentCollection? Get(int collectionId) => All().FirstOrDefault(c => c.Id == collectionId);

    /// <summary>Adds an empty collection and returns its ID. The name is required and unique (case ignored).</summary>
    public static int Create(string name)
    {
        ClientAccess.EnsureCanEdit();
        var clean = CleanName(name);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        EnsureUnique(transaction, clean, null);
        var id = (int)Db.Insert(transaction, "INSERT INTO ResourceCollections (Name, CreatedBy, ModifiedAt) VALUES ($n, $by, $at)",
            ("$n", clean), ("$by", GlobalConfig.currentUser?.DisplayName), ("$at", DateTime.UtcNow));
        transaction.Commit();
        return id;
    }

    public static void Rename(int collectionId, string name)
    {
        ClientAccess.EnsureCanEdit();
        var clean = CleanName(name);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        EnsureUnique(transaction, clean, collectionId);
        Db.Execute(transaction, "UPDATE ResourceCollections SET Name = $n, ModifiedAt = $at WHERE ID = $id",
            ("$n", clean), ("$at", DateTime.UtcNow), ("$id", collectionId));
        transaction.Commit();
    }

    /// <summary>Deletes a collection and its list (never the documents).</summary>
    public static void Delete(int collectionId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM ResourceCollectionItems WHERE CollectionID = $id", ("$id", collectionId));
        Db.Execute(transaction, "DELETE FROM ResourceCollections WHERE ID = $id", ("$id", collectionId));
        transaction.Commit();
    }

    /// <summary>Puts a document at the end of a collection; false when it is there already.</summary>
    public static bool Add(int collectionId, int resourceId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var ids = IdsOf(transaction, collectionId);
        if (ids.Contains(resourceId)) return false;
        Db.Execute(transaction, "INSERT INTO ResourceCollectionItems (CollectionID, ResourceID, SortOrder) VALUES ($c, $r, $o)",
            ("$c", collectionId), ("$r", resourceId), ("$o", ids.Count));
        Touch(transaction, collectionId);
        transaction.Commit();
        return true;
    }

    /// <summary>Takes a document out of a collection (the document stays in Resources).</summary>
    public static void Remove(int collectionId, int resourceId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var ids = IdsOf(transaction, collectionId);
        if (!ids.Remove(resourceId)) return;
        Db.Execute(transaction, "DELETE FROM ResourceCollectionItems WHERE CollectionID = $c AND ResourceID = $r", ("$c", collectionId), ("$r", resourceId));
        Renumber(transaction, collectionId, ids);
        transaction.Commit();
    }

    /// <summary>Moves a document up (negative) or down (positive) in its collection; false at either end.</summary>
    public static bool Move(int collectionId, int resourceId, int offset)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var ids = IdsOf(transaction, collectionId);
        var from = ids.IndexOf(resourceId);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= ids.Count || offset == 0) return false;
        ids.RemoveAt(from);
        ids.Insert(to, resourceId);
        Renumber(transaction, collectionId, ids);
        transaction.Commit();
        return true;
    }

    /// <summary>The collection's documents in order among <paramref name="documents"/> (a deleted or hidden document is left out).</summary>
    public static List<ResourceItem> Resolve(DocumentCollection collection, IReadOnlyList<ResourceItem> documents) =>
        DocumentShelf.Resolve(collection.ResourceIds, documents);

    private static string CleanName(string? name)
    {
        var clean = (name ?? string.Empty).Trim();
        if (clean.Length == 0) throw new InvalidOperationException("Enter a name for the collection.");
        return clean.Length > MaxNameLength ? clean[..MaxNameLength] : clean;
    }

    private static void EnsureUnique(SqliteTransaction transaction, string name, int? self)
    {
        var taken = Db.Query(transaction, "SELECT ID FROM ResourceCollections WHERE Name = $n COLLATE NOCASE", r => r.GetInt32(0), ("$n", name));
        if (taken.Any(id => id != self)) throw new InvalidOperationException($"There is already a collection named \"{name}\".");
    }

    private static List<int> IdsOf(SqliteTransaction transaction, int collectionId) =>
        Db.Query(transaction, "SELECT ResourceID FROM ResourceCollectionItems WHERE CollectionID = $c ORDER BY SortOrder, ResourceID",
            r => r.GetInt32(0), ("$c", collectionId));

    private static void Renumber(SqliteTransaction transaction, int collectionId, IReadOnlyList<int> ids)
    {
        for (var i = 0; i < ids.Count; i++)
            Db.Execute(transaction, "UPDATE ResourceCollectionItems SET SortOrder = $o WHERE CollectionID = $c AND ResourceID = $r AND SortOrder <> $o",
                ("$o", i), ("$c", collectionId), ("$r", ids[i]));
        Touch(transaction, collectionId);
    }

    private static void Touch(SqliteTransaction transaction, int collectionId) =>
        Db.Execute(transaction, "UPDATE ResourceCollections SET ModifiedAt = $at WHERE ID = $id", ("$at", DateTime.UtcNow), ("$id", collectionId));
}

/// <summary>
/// Free tags on Resources documents (RES.03; glossary: document tag), kept by the shared record tags (block #3, <see cref="RecordTags"/>)
/// under the entity <see cref="DocumentLibraryTables.DocumentEntity"/>. Staff set them; every change is audited.
/// </summary>
public static class DocumentTags
{
    /// <summary>The tags of every document, by resource ID; empty when there is no table.</summary>
    public static Dictionary<int, List<string>> All()
    {
        try
        {
            return RecordTags.AllOf(DocumentLibraryTables.DocumentEntity);
        }
        catch (SqliteException)
        {
            return new Dictionary<int, List<string>>();
        }
    }

    /// <summary>The tag names in use, sorted (the Library's tag chips).</summary>
    public static List<string> Names(IReadOnlyDictionary<int, List<string>> all) =>
        all.Values.SelectMany(t => t).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Replaces a document's tags. Returns true when they changed.</summary>
    public static bool Set(int resourceId, IEnumerable<string> tags)
    {
        ClientAccess.EnsureCanEdit();
        return RecordTags.SetAudited(DocumentLibraryTables.DocumentEntity, resourceId, tags);
    }
}
