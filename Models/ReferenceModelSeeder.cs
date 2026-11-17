using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>
/// The built-in reference models (architecture.md D118): the reviewed make and model list
/// (<c>reports/imaging-equipment-reference</c>), embedded as <c>ReferenceModels/built-in-models.json</c> by
/// <c>tools/ReferenceModelGen/gen.py</c> and added to the Resources page at start-up, after the suite seed.
/// <list type="bullet">
/// <item>Each model is added once per catalogue version (<c>AppSettings['ReferenceModelSeedVersion']</c>), so a
/// model deleted on purpose stays deleted until a later catalogue version.</item>
/// <item>A make and model already in its modality group (any spelling case) is left as it is.</item>
/// <item>The Uid is computed from the group, make and model, so every installation seeds the same record.</item>
/// <item>Only identity data is filled (unit modality, Other names, Specification source, Notes); the
/// specifications are for the physicist to enter.</item>
/// </list>
/// Not audited: a system seed like the default <c>Admin</c>; one log line says how many were added.
/// </summary>
public static class ReferenceModelSeeder
{
    public const string ResourceName = "ReferenceModels.built-in-models.json";

    /// <summary>The <c>AppSettings</c> key holding the catalogue version last seeded.</summary>
    public const string SeedVersionKey = "ReferenceModelSeedVersion";

    /// <summary>The fixed created/modified date of a seeded model (D41: seeded rows have fixed seed dates).</summary>
    public static readonly DateTime SeedDate = new(2026, 11, 17, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Off in the test database (hundreds of models would change what most tests see); the seeder's own tests turn it on.</summary>
    internal static bool Enabled { get; set; } = true;

    public sealed record Entry(
        string Modality, string UnitType, string Make, string Model, string? Notes,
        IReadOnlyList<string> Aliases, string? SpecSource, string? Source);

    public sealed record Catalogue(int Version, IReadOnlyList<Entry> Models);

    private sealed record CatalogueFile(
        [property: JsonPropertyName("version")] int Version,
        [property: JsonPropertyName("models")] List<EntryFile> Models);

    private sealed record EntryFile(
        [property: JsonPropertyName("modality")] string Modality,
        [property: JsonPropertyName("unitType")] string UnitType,
        [property: JsonPropertyName("make")] string Make,
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("notes")] string? Notes,
        [property: JsonPropertyName("aliases")] List<string>? Aliases,
        [property: JsonPropertyName("specSource")] string? SpecSource,
        [property: JsonPropertyName("source")] string? Source);

    private static Catalogue? _catalogue;

    /// <summary>The embedded catalogue (read once).</summary>
    public static Catalogue Load()
    {
        if (_catalogue is not null) return _catalogue;
        using var stream = typeof(ReferenceModelSeeder).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"The embedded resource {ResourceName} is missing.");
        var file = JsonSerializer.Deserialize<CatalogueFile>(stream)
                   ?? throw new InvalidDataException($"{ResourceName} is empty.");
        return _catalogue = new Catalogue(file.Version, file.Models.Select(m => new Entry(
            m.Modality, m.UnitType, m.Make.Trim(), m.Model.Trim(), m.Notes,
            (IReadOnlyList<string>?)m.Aliases ?? Array.Empty<string>(), m.SpecSource, m.Source)).ToArray());
    }

    /// <summary>The natural key a seeded model is matched on: group, make and model, trimmed, any case.</summary>
    public static string KeyOf(string? modality, string? make, string? model) =>
        string.Join("|", new[] { modality, make, model }.Select(s => (s ?? "").Trim().ToLowerInvariant()));

    /// <summary>The Uid every installation gives this built-in model.</summary>
    public static string UidOf(Entry entry) =>
        SyncStore.Seeded("ReferenceUnitModels", KeyOf(entry.Modality, entry.Make, entry.Model));

    /// <summary>The field values a seeded model starts with: Other names and Specification source.</summary>
    public static Dictionary<string, string?> ValuesOf(Entry entry)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (ReferenceModelSchema.JoinList(entry.Aliases) is { } aliases) values["aliases"] = aliases;
        if (!string.IsNullOrWhiteSpace(entry.SpecSource)) values["specSource"] = entry.SpecSource.Trim();
        return values;
    }

    /// <summary>
    /// Adds the catalogue's models that are missing, when this database hasn't had this catalogue version yet.
    /// Needs the <c>AppSettings</c> table and the <c>Uid</c> column (the suite step and sync schema of
    /// <see cref="DatabaseSchema.EnsureCreated"/>); without them it waits for the next start. Never throws:
    /// a failure rolls back, is logged and is retried at the next start. Returns how many models it added.
    /// </summary>
    public static int Run()
    {
        if (!Enabled) return 0;
        try
        {
            using var connection = Db.Open();
            if (!Db.TableExists(connection, "AppSettings") || !Db.TableExists(connection, "ReferenceUnitModels")
                || !Db.HasColumn(connection, "ReferenceUnitModels", "Uid"))
                return 0;

            var catalogue = Load();
            var stored = AppSettings.Get(connection, SeedVersionKey);
            if (int.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture, out var done) && done >= catalogue.Version)
                return 0;

            var existing = Db.Query(connection, "SELECT Modality, Make, Model, Uid FROM ReferenceUnitModels",
                r => (Key: KeyOf(r.Str(0), r.Str(1), r.Str(2)), Uid: r.Str(3)));
            var keys = existing.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
            var uids = existing.Where(e => e.Uid is not null).Select(e => e.Uid!).ToHashSet(StringComparer.Ordinal);
            var date = SeedDate.ToString("O", CultureInfo.InvariantCulture);

            var added = 0;
            using (var transaction = connection.BeginTransaction())
            {
                foreach (var entry in catalogue.Models)
                {
                    var uid = UidOf(entry);
                    // Present already (the user's own row, or ours renamed since): leave it.
                    if (!keys.Add(KeyOf(entry.Modality, entry.Make, entry.Model)) || !uids.Add(uid)) continue;
                    Db.Execute(transaction, """
                                            INSERT INTO ReferenceUnitModels (Modality, Make, Model, UnitType, Data, Notes, CreatedDate, ModifiedDate, Uid)
                                            VALUES ($modality, $make, $model, $type, $data, $notes, $date, $date, $uid)
                                            """,
                        ("$modality", entry.Modality), ("$make", entry.Make), ("$model", entry.Model),
                        ("$type", entry.UnitType), ("$data", JsonSerializer.Serialize(ValuesOf(entry))),
                        ("$notes", string.IsNullOrWhiteSpace(entry.Notes) ? null : entry.Notes.Trim()),
                        ("$date", date), ("$uid", uid));
                    added++;
                }
                AppSettings.Set(transaction, SeedVersionKey, catalogue.Version.ToString(CultureInfo.InvariantCulture));
                transaction.Commit();
            }

            LogService.Info($"Built-in reference models, catalogue version {catalogue.Version}: {added} added, " +
                            $"{catalogue.Models.Count - added} already present.");
            return added;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("The built-in reference models could not be added", e);
            return 0;
        }
    }
}
