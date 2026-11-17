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
