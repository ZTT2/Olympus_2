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
/// The built-in component catalogue (architecture.md D281, extends D117 and D118): the ultrasound transducers, NM
/// collimators and X-ray detectors that the built-in reference models name in their link fields, embedded as
/// <c>ReferenceModels/built-in-components.json</c> by <c>tools/ReferenceModelGen/apply-research.mjs</c> and added to
/// the Resources page at start-up, before the built-in reference models.
/// <list type="bullet">
/// <item>The same rules as <see cref="ReferenceModelSeeder"/>: a component is added when its catalogue version
/// (<c>since</c>) is newer than the version this database last had (<c>AppSettings['ReferenceComponentSeedVersion']</c>),
/// so a component deleted on purpose stays deleted; a later version fills only blank or still-seeded fields.</item>
/// <item>A kind, make and model already in the catalogue (any spelling case) is left as it is.</item>
/// <item>The Uid is computed from the kind, make and model, so every installation seeds the same record and the
/// built-in models' <c>transducers</c>, <c>collimators</c> and <c>compatibleDetectors</c> resolve everywhere.</item>
/// </list>
/// Not audited: a system seed like the default <c>Admin</c>; one log line says how many were added.
/// </summary>
public static class ReferenceComponentSeeder
{
    public const string ResourceName = "ReferenceModels.built-in-components.json";

    /// <summary>The <c>AppSettings</c> key holding the component catalogue version last seeded.</summary>
    public const string SeedVersionKey = "ReferenceComponentSeedVersion";

    /// <summary>Off in the test database, like <see cref="ReferenceModelSeeder.Enabled"/>; the seeder's own tests turn it on.</summary>
    internal static bool Enabled { get; set; } = true;

    public sealed record Entry(ReferenceComponentKind Kind, string Make, string Model, string? Notes, string? Source)
    {
        /// <summary>The catalogue version that first added this component.</summary>
        public int Since { get; init; } = 1;

        /// <summary>Specification values by field key.</summary>
        public IReadOnlyDictionary<string, string> Values { get; init; } = new Dictionary<string, string>();

        /// <summary>Values an earlier catalogue version seeded that this version may replace when still unchanged.</summary>
        public IReadOnlyDictionary<string, string> Replaces { get; init; } = new Dictionary<string, string>();
    }

    public sealed record Catalogue(int Version, IReadOnlyList<Entry> Components);

    private sealed record CatalogueFile(
        [property: JsonPropertyName("version")] int Version,
        [property: JsonPropertyName("components")] List<EntryFile> Components);

    private sealed record EntryFile(
        [property: JsonPropertyName("kind")] string Kind,
        [property: JsonPropertyName("make")] string Make,
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("notes")] string? Notes,
        [property: JsonPropertyName("source")] string? Source,
        [property: JsonPropertyName("since")] int? Since,
        [property: JsonPropertyName("values")] Dictionary<string, string>? Values,
        [property: JsonPropertyName("replaces")] Dictionary<string, string>? Replaces);

    private static Catalogue? _catalogue;

    /// <summary>The embedded catalogue (read once). An unknown kind is an error in the file, not a silent skip.</summary>
    public static Catalogue Load()
    {
        if (_catalogue is not null) return _catalogue;
        using var stream = typeof(ReferenceComponentSeeder).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"The embedded resource {ResourceName} is missing.");
        var file = JsonSerializer.Deserialize<CatalogueFile>(stream)
                   ?? throw new InvalidDataException($"{ResourceName} is empty.");
        return _catalogue = new Catalogue(file.Version, file.Components.Select(c => new Entry(
            Enum.TryParse<ReferenceComponentKind>(c.Kind, ignoreCase: false, out var kind) && Enum.IsDefined(kind)
                ? kind
                : throw new InvalidDataException($"{ResourceName}: unknown component kind '{c.Kind}'."),
            c.Make.Trim(), c.Model.Trim(), c.Notes, c.Source)
        {
            Since = c.Since ?? 1,
            Values = c.Values ?? new Dictionary<string, string>(),
            Replaces = c.Replaces ?? new Dictionary<string, string>()
        }).ToArray());
    }

    /// <summary>The natural key a seeded component is matched on: kind, make and model, trimmed, any case.</summary>
    public static string KeyOf(ReferenceComponentKind kind, string? make, string? model) =>
        string.Join("|", new[] { kind.ToString(), make, model }.Select(s => (s ?? "").Trim().ToLowerInvariant()));

    /// <summary>The Uid every installation gives this built-in component (what the built-in models' link fields hold).</summary>
    public static string UidOf(Entry entry) => SyncStore.Seeded("ReferenceComponents", KeyOf(entry.Kind, entry.Make, entry.Model));

    /// <summary>The field values a seeded component starts with.</summary>
    public static Dictionary<string, string?> ValuesOf(Entry entry)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in entry.Values)
            if (!string.IsNullOrWhiteSpace(value)) values[key] = value.Trim();
        return values;
    }

    /// <summary>
    /// The values of a component already in the database after this catalogue entry is applied: the same rule as
    /// <see cref="ReferenceModelSeeder.Fill"/> (blank or still-seeded fields only). Returns null when nothing changes.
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
    /// Brings this database up to the component catalogue version, like <see cref="ReferenceModelSeeder.Run"/>.
    /// Needs the <c>AppSettings</c> table and the <c>Uid</c> column; a joining database waits for its first full
    /// pull (D166). Never throws: a failure rolls back, is logged and is retried at the next start. Returns how
    /// many components it added or filled.
    /// </summary>
    public static int Run()
    {
        if (!Enabled) return 0;
        try
        {
            using var connection = Db.Open();
            if (!Db.TableExists(connection, "AppSettings") || !Db.TableExists(connection, "ReferenceComponents")
                || !Db.HasColumn(connection, "ReferenceComponents", "Uid") || SyncStore.IsJoinPending(connection))
                return 0;

            var catalogue = Load();
            var stored = AppSettings.Get(connection, SeedVersionKey);
            var done = int.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
            if (done >= catalogue.Version) return 0;

            var existing = Db.Query(connection, "SELECT ID, Kind, Make, Model, Uid, Data FROM ReferenceComponents",
                r => (Id: r.GetInt64(0), Kind: r.Str(1), Make: r.Str(2), Model: r.Str(3), Uid: r.Str(4), Data: r.Str(5)));
            var keys = existing
                .Select(e => Enum.TryParse<ReferenceComponentKind>(e.Kind, out var k) ? KeyOf(k, e.Make, e.Model) : null)
                .OfType<string>().ToHashSet(StringComparer.Ordinal);
            var byUid = existing.Where(e => e.Uid is not null).ToDictionary(e => e.Uid!, StringComparer.Ordinal);
            var date = ReferenceModelSeeder.SeedDate.ToString("O", CultureInfo.InvariantCulture);

            int added = 0, filled = 0;
            using (var transaction = Db.BeginWrite(connection))
            {
                foreach (var entry in catalogue.Components)
                {
                    var uid = UidOf(entry);
                    if (byUid.TryGetValue(uid, out var row))
                    {
                        if (Fill(ReferenceModel.ValuesFromJson(row.Data), entry) is { } values)
                        {
                            Db.Execute(transaction, "UPDATE ReferenceComponents SET Data = $data WHERE ID = $id",
                                ("$data", JsonSerializer.Serialize(values)), ("$id", row.Id));
                            filled++;
                        }
                        continue;
                    }
                    if (entry.Since <= done || !keys.Add(KeyOf(entry.Kind, entry.Make, entry.Model))) continue;
                    Db.Execute(transaction, """
                                            INSERT INTO ReferenceComponents (Kind, Make, Model, Data, Notes, CreatedDate, ModifiedDate, Uid)
                                            VALUES ($kind, $make, $model, $data, $notes, $date, $date, $uid)
                                            """,
                        ("$kind", entry.Kind.ToString()), ("$make", entry.Make), ("$model", entry.Model),
                        ("$data", JsonSerializer.Serialize(ValuesOf(entry))), ("$notes", entry.Notes.NullIfBlank()),
                        ("$date", date), ("$uid", uid));
                    added++;
                }
                AppSettings.Set(transaction, SeedVersionKey, catalogue.Version.ToString(CultureInfo.InvariantCulture));
                transaction.Commit();
            }

            LogService.Info($"Built-in reference components, catalogue version {catalogue.Version}: {added} added, {filled} filled in.");
            return added + filled;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("The built-in reference components could not be added", e);
            return 0;
        }
    }
}
