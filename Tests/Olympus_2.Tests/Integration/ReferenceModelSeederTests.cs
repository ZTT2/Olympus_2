using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>The built-in reference models (D118): the embedded catalogue and the start-up seed.</summary>
public class ReferenceModelSeederTests
{
    /// <summary>Turns the seeder on for one test (the test environment keeps it off).</summary>
    private sealed class SeederOn : IDisposable
    {
        public SeederOn() => ReferenceModelSeeder.Enabled = true;
        public void Dispose() => ReferenceModelSeeder.Enabled = false;
    }

    private static ReferenceModelSeeder.Catalogue Catalogue => ReferenceModelSeeder.Load();

    [Fact]
    public void The_catalogue_puts_every_model_in_a_known_group_and_unit_modality()
    {
        Assert.True(Catalogue.Version >= 1);
        Assert.True(Catalogue.Models.Count > 700, $"{Catalogue.Models.Count} models");
        foreach (var m in Catalogue.Models)
        {
            var group = ModalityGroup.Find(m.Modality);
            Assert.True(group is not null, $"{m.Make} {m.Model}: unknown group {m.Modality}");
            Assert.True(group!.Modalities.Contains(m.UnitType), $"{m.Make} {m.Model}: {m.UnitType} is not in {m.Modality}");
            Assert.False(string.IsNullOrWhiteSpace(m.Make));
            Assert.False(string.IsNullOrWhiteSpace(m.Model));
            Assert.DoesNotContain(m.Aliases, a => string.Equals(a, m.Model, StringComparison.OrdinalIgnoreCase));
        }

        // Every unit modality has models, the monitor and PET lists included.
        foreach (var modality in ModalityGroup.All.SelectMany(g => g.Modalities))
            Assert.Contains(Catalogue.Models, m => m.UnitType == modality);
    }

    [Fact]
    public void The_catalogue_names_each_make_and_model_once_per_group()
    {
        var keys = Catalogue.Models.Select(m => ReferenceModelSeeder.KeyOf(m.Modality, m.Make, m.Model)).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Seeded_values_use_fields_of_the_models_own_list()
    {
        foreach (var m in Catalogue.Models)
        {
            var keys = ReferenceModelSchema.FieldsFor(m.Modality, m.UnitType).Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.All(ReferenceModelSeeder.ValuesOf(m).Keys, k => Assert.Contains(k, keys));
        }
        Assert.Contains(Catalogue.Models, m => m.Aliases.Count > 0);
        Assert.All(Catalogue.Models, m => Assert.False(string.IsNullOrWhiteSpace(m.SpecSource)));
    }

    [Fact]
    public void Every_catalogue_value_is_valid_for_its_field()
    {
        foreach (var m in Catalogue.Models)
        {
            var fields = ReferenceModelSchema.FieldsFor(m.Modality, m.UnitType).ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in m.Values)
            {
                Assert.True(fields.TryGetValue(key, out var field), $"{m.Make} {m.Model}: {key} is not a field of its list");
                Assert.Null(ReferenceModelSchema.Validate(field!, value));
            }
        }
    }

    private static ReferenceModelSeeder.Entry Entry(Dictionary<string, string> values, string? specSource = null,
        Dictionary<string, string>? replaces = null) =>
        new(ModalityGroup.CT, Modalities.CT, "Acme", "Scan 1", null, Array.Empty<string>(), specSource, null)
        {
            Values = values, Replaces = replaces ?? new Dictionary<string, string>()
        };

    [Fact]
    public void A_later_catalogue_fills_blank_fields_and_never_overwrites_an_entered_value()
    {
        var current = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            { ["kvSettings"] = "80; 120", ["specSource"] = "Model list" };
        var filled = ReferenceModelSeeder.Fill(current,
            Entry(new() { ["kvSettings"] = "70; 80; 100", ["bore"] = "70" }, "Datasheet", new() { ["specSource"] = "Model list" }))!;

        Assert.Equal("80; 120", filled["kvSettings"]);   // entered (or changed) by someone: kept
        Assert.Equal("70", filled["bore"]);               // blank: filled
        Assert.Equal("Datasheet", filled["specSource"]);  // still what the earlier version seeded: replaced

        current["specSource"] = "My own notes";
        Assert.Equal("My own notes", ReferenceModelSeeder.Fill(current,
            Entry(new(), "Datasheet", new() { ["specSource"] = "Model list" }))?["specSource"] ?? current["specSource"]);
        Assert.Null(ReferenceModelSeeder.Fill(new Dictionary<string, string?> { ["bore"] = "70" }, Entry(new() { ["bore"] = "70" })));
    }

    [Fact]
    public void Upgrading_fills_the_built_in_models_and_does_not_bring_back_deleted_ones()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var on = new SeederOn();
        ReferenceModelSeeder.Run();

        var withValues = Catalogue.Models.First(m => m.Values.Count > 0);
        var key = withValues.Values.Keys.First();
        var model = ReferenceDataManager.GetReferenceModels().Single(m => m.Uid == ReferenceModelSeeder.UidOf(withValues));
        model[key] = null;                              // as a database seeded by the first version has it
        ReferenceDataManager.UpdateReferenceModel(model);
        var deleted = ReferenceDataManager.GetReferenceModels().First(m => m.Uid != model.Uid);
        ReferenceDataManager.DeleteReferenceModel(deleted.Id!.Value);
        using (var c = db.Open()) AppSettings.Set(c, ReferenceModelSeeder.SeedVersionKey, "1");

        Assert.True(ReferenceModelSeeder.Run() >= 1);
        Assert.Equal(withValues.Values[key], ReferenceDataManager.GetReferenceModel(model.Id!.Value)![key]);
        Assert.DoesNotContain(ReferenceDataManager.GetReferenceModels(), m => m.Uid == deleted.Uid);
    }

    [Fact]
    public void The_seed_adds_every_model_once_with_computed_uids_and_fixed_dates()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var on = new SeederOn();

        Assert.Equal(Catalogue.Models.Count, ReferenceModelSeeder.Run());
        var models = ReferenceDataManager.GetReferenceModels();
        Assert.Equal(Catalogue.Models.Count, models.Count);

        var entry = Catalogue.Models.First(m => m.Aliases.Count > 0);
        var seeded = models.Single(m => m.Modality == entry.Modality && m.Make == entry.Make && m.Model == entry.Model);
        Assert.Equal(ReferenceModelSeeder.UidOf(entry), seeded.Uid);
        Assert.Equal(entry.UnitType, seeded.UnitType);
        Assert.Equal(entry.Aliases, ReferenceModelSchema.SplitList(seeded["aliases"]));
        Assert.Equal(entry.SpecSource, seeded["specSource"]);
        Assert.Equal(ReferenceModelSeeder.SeedDate, seeded.CreatedDate?.ToUniversalTime());

        // Once per catalogue version.
        Assert.Equal(0, ReferenceModelSeeder.Run());
        Assert.Equal(Catalogue.Models.Count, ReferenceDataManager.GetReferenceModels().Count);
        Assert.Equal(Catalogue.Version.ToString(), AppSettings.Get(ReferenceModelSeeder.SeedVersionKey));
    }

    [Fact]
    public void The_users_own_model_is_kept_and_a_deleted_model_stays_deleted()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var on = new SeederOn();
        var entry = Catalogue.Models[0];
        var own = new ReferenceModel
        {
            Modality = entry.Modality, Make = entry.Make.ToUpperInvariant(), Model = $" {entry.Model.ToLowerInvariant()} ",
            UnitType = entry.UnitType, Notes = "Entered by hand"
        };
        var ownId = ReferenceDataManager.AddReferenceModel(own);

        Assert.Equal(Catalogue.Models.Count - 1, ReferenceModelSeeder.Run());
        Assert.Equal("Entered by hand", ReferenceDataManager.GetReferenceModel(ownId)!.Notes);

        var other = ReferenceDataManager.GetReferenceModels().First(m => m.Id != ownId);
        ReferenceDataManager.DeleteReferenceModel(other.Id!.Value);
        Assert.Equal(0, ReferenceModelSeeder.Run());
        Assert.DoesNotContain(ReferenceDataManager.GetReferenceModels(), m => m.Uid == other.Uid);
    }

    [Fact]
    public void Start_up_seeds_and_links_legacy_units_of_a_built_in_model()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var on = new SeederOn();
        var entry = Catalogue.Models.First(m => m.Modality == ModalityGroup.CT);
        using (var c = db.Open())
            Db.Execute(c, "INSERT INTO Units (ID, SiteID, Modality, Make, Model, SerialNumber) VALUES (1, '1', 'CT', $make, $model, 'SN-1')",
                ("$make", entry.Make), ("$model", entry.Model));

        DatabaseSchema.EnsureCreated();

        using var check = db.Open();
        var linked = Db.ScalarLong(check, "SELECT ReferenceModelID FROM Units WHERE ID = 1");
        Assert.Equal(ReferenceModelSeeder.UidOf(entry), ReferenceDataManager.GetReferenceModel((int)linked)!.Uid);
    }

    [Fact]
    public void Without_the_settings_table_the_seed_waits()
    {
        using var db = TestDatabase.Create();
        using var on = new SeederOn();
        Assert.Equal(0, ReferenceModelSeeder.Run());
        Assert.Empty(ReferenceDataManager.GetReferenceModels());
    }
}
