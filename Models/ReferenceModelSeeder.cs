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
/// <item>A model is added when its catalogue version (<c>since</c>) is newer than the version this database last
/// had (<c>AppSettings['ReferenceModelSeedVersion']</c>), so a model deleted on purpose stays deleted.</item>
/// <item>A later catalogue version fills specification values into the built-in models already present, but
/// only fields that are blank, or that still hold the value the previous version seeded (<c>replaces</c>):
/// a value someone entered is never overwritten.</item>
/// <item>A make and model already in its modality group (any spelling case) is left as it is.</item>
/// <item>The Uid is computed from the group, make and model, so every installation seeds the same record.</item>
/// <item>Values come from the reviewed lists and the triple-checked specification research (evidence in
/// <c>reports/imaging-equipment-reference/specifications/</c>).</item>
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
        IReadOnlyList<string> Aliases, string? SpecSource, string? Source)
    {
        /// <summary>The catalogue version that first added this model.</summary>
        public int Since { get; init; } = 1;

        /// <summary>Specification values by field key (beyond Other names and Specification source).</summary>
        public IReadOnlyDictionary<string, string> Values { get; init; } = new Dictionary<string, string>();

        /// <summary>Values an earlier catalogue version seeded that this version may replace when still unchanged.</summary>
        public IReadOnlyDictionary<string, string> Replaces { get; init; } = new Dictionary<string, string>();
    }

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
        [property: JsonPropertyName("source")] string? Source,
        [property: JsonPropertyName("since")] int? Since,
        [property: JsonPropertyName("values")] Dictionary<string, string>? Values,
        [property: JsonPropertyName("replaces")] Dictionary<string, string>? Replaces);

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
            (IReadOnlyList<string>?)m.Aliases ?? Array.Empty<string>(), m.SpecSource, m.Source)
        {
            Since = m.Since ?? 1,
            Values = m.Values ?? new Dictionary<string, string>(),
            Replaces = m.Replaces ?? new Dictionary<string, string>()
        }).ToArray());
    }

    /// <summary>The natural key a seeded model is matched on: group, make and model, trimmed, any case.</summary>
    public static string KeyOf(string? modality, string? make, string? model) =>
        string.Join("|", new[] { modality, make, model }.Select(s => (s ?? "").Trim().ToLowerInvariant()));

    /// <summary>The Uid every installation gives this built-in model.</summary>
    public static string UidOf(Entry entry) =>
        SyncStore.Seeded("ReferenceUnitModels", KeyOf(entry.Modality, entry.Make, entry.Model));

    /// <summary>The field values a seeded model starts with: its specifications, Other names and Specification source.</summary>
    public static Dictionary<string, string?> ValuesOf(Entry entry)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in entry.Values)
            if (!string.IsNullOrWhiteSpace(value)) values[key] = value.Trim();
        if (ReferenceModelSchema.JoinList(entry.Aliases) is { } aliases) values["aliases"] = aliases;
        if (!string.IsNullOrWhiteSpace(entry.SpecSource)) values["specSource"] = entry.SpecSource.Trim();
        return values;
    }

    /// <summary>
    /// The values of a model already in the database after this catalogue entry is applied: each catalogue
    /// value goes into a field that is blank, or that still holds what <see cref="Entry.Replaces"/> says an
    /// earlier version seeded. Returns null when nothing changes.
    /// </summary>
    public static Dictionary<string, string?>? Fill(Dictionary<string, string?> current, Entry entry)
    {
        var changed = false;
        var result = new Dictionary<string, string?>(current, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in ValuesOf(entry))
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            current.TryGetValue(key, out var existing);
            var replaceable = string.IsNullOrWhiteSpace(existing)
                              || (entry.Replaces.TryGetValue(key, out var old) && string.Equals(existing.Trim(), old.Trim(), StringComparison.Ordinal));
            if (!replaceable || string.Equals(existing?.Trim(), value, StringComparison.Ordinal)) continue;
            result[key] = value;
            changed = true;
        }
        return changed ? result : null;
    }

    /// <summary>
    /// Brings this database up to the catalogue version: adds the models newer than the version it last had
    /// (all of them the first time) and fills catalogue values into the built-in models it already has (see
    /// <see cref="Fill"/>). A model is recognised by its computed Uid, so a renamed built-in model is still filled.
    /// Needs the <c>AppSettings</c> table and the <c>Uid</c> column (the suite step and sync schema of
    /// <see cref="DatabaseSchema.EnsureCreated"/>); without them it waits for the next start. Never throws:
    /// a failure rolls back, is logged and is retried at the next start. Returns how many models it added or filled.
    /// </summary>
    public static int Run()
    {
        if (!Enabled) return 0;
        try
        {
            using var connection = Db.Open();
            if (!Db.TableExists(connection, "AppSettings") || !Db.TableExists(connection, "ReferenceUnitModels")
                || !Db.HasColumn(connection, "ReferenceUnitModels", "Uid") || SyncStore.IsJoinPending(connection))
                return 0;   // a joining database waits for its first full pull (D163)

            var catalogue = Load();
            var stored = AppSettings.Get(connection, SeedVersionKey);
            var done = int.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
            if (done >= catalogue.Version) return 0;

            var existing = Db.Query(connection, "SELECT ID, Modality, Make, Model, Uid, Data FROM ReferenceUnitModels",
                r => (Id: r.GetInt64(0), Key: KeyOf(r.Str(1), r.Str(2), r.Str(3)), Uid: r.Str(4), Data: r.Str(5)));
            var keys = existing.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
            var byUid = existing.Where(e => e.Uid is not null).ToDictionary(e => e.Uid!, StringComparer.Ordinal);
            var date = SeedDate.ToString("O", CultureInfo.InvariantCulture);

            int added = 0, filled = 0;
            using (var transaction = Db.BeginWrite(connection))
            {
                foreach (var entry in catalogue.Models)
                {
                    var uid = UidOf(entry);
                    if (byUid.TryGetValue(uid, out var row))
                    {
                        // Ours already: fill blank (or still-seeded) fields, never what someone entered.
                        if (Fill(ReferenceModel.ValuesFromJson(row.Data), entry) is { } values)
                        {
                            Db.Execute(transaction, "UPDATE ReferenceUnitModels SET Data = $data WHERE ID = $id",
                                ("$data", JsonSerializer.Serialize(values)), ("$id", row.Id));
                            filled++;
                        }
                        continue;
                    }
                    // Added by an earlier version and deleted since, or the user's own row of that name: leave it.
                    if (entry.Since <= done || !keys.Add(KeyOf(entry.Modality, entry.Make, entry.Model))) continue;
                    Db.Execute(transaction, """
                                            INSERT INTO ReferenceUnitModels (Modality, Make, Model, UnitType, Data, Notes, CreatedDate, ModifiedDate, Uid)
                                            VALUES ($modality, $make, $model, $type, $data, $notes, $date, $date, $uid)
                                            """,
                        ("$modality", entry.Modality), ("$make", entry.Make), ("$model", entry.Model),
                        ("$type", entry.UnitType), ("$data", JsonSerializer.Serialize(ValuesOf(entry))),
                        ("$notes", entry.Notes.NullIfBlank()),
                        ("$date", date), ("$uid", uid));
                    added++;
                }
                AppSettings.Set(transaction, SeedVersionKey, catalogue.Version.ToString(CultureInfo.InvariantCulture));
                transaction.Commit();
            }

            LogService.Info($"Built-in reference models, catalogue version {catalogue.Version}: {added} added, {filled} filled in.");
            return added + filled;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("The built-in reference models could not be added", e);
            return 0;
        }
    }
}
