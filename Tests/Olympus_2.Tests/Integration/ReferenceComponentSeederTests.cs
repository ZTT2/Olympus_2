using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>The built-in component catalogue (D282): the embedded file, its links from the built-in models and the start-up seed.</summary>
public class ReferenceComponentSeederTests
{
    /// <summary>Turns both seeders on for one test (the test environment keeps them off).</summary>
    private sealed class SeedersOn : IDisposable
    {
        public SeedersOn() => ReferenceComponentSeeder.Enabled = ReferenceModelSeeder.Enabled = true;
        public void Dispose() => ReferenceComponentSeeder.Enabled = ReferenceModelSeeder.Enabled = false;
    }

    private static ReferenceComponentSeeder.Catalogue Catalogue => ReferenceComponentSeeder.Load();

    [Fact]
    public void The_catalogue_names_each_kind_make_and_model_once_with_valid_values()
    {
        Assert.True(Catalogue.Version >= 9);
        var keys = Catalogue.Components.Select(c => ReferenceComponentSeeder.KeyOf(c.Kind, c.Make, c.Model)).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        foreach (var c in Catalogue.Components)
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Make));
            Assert.False(string.IsNullOrWhiteSpace(c.Model));
            var fields = ReferenceModelSchema.ComponentFieldsFor(ReferenceComponents.LinkTargetOf(c.Kind))
                .ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in c.Values)
            {
                Assert.True(fields.TryGetValue(key, out var field), $"{c.Make} {c.Model}: {key} is not a {c.Kind} field");
                Assert.Null(ReferenceModelSchema.Validate(field!, value));
            }
        }
    }

    [Fact]
    public void Every_link_in_the_built_in_models_names_a_built_in_component_or_model_of_the_right_kind()
    {
        var components = Catalogue.Components.ToDictionary(ReferenceComponentSeeder.UidOf, c => c.Kind, StringComparer.Ordinal);
        var models = ReferenceModelSeeder.Load().Models.ToDictionary(ReferenceModelSeeder.UidOf, StringComparer.Ordinal);
        foreach (var m in ReferenceModelSeeder.Load().Models)
        {
            var fields = ReferenceModelSchema.FieldsFor(m.Modality, m.UnitType)
                .Where(f => f.Kind == ReferenceFieldKind.Link).ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in m.Values)
            {
                if (!fields.TryGetValue(key, out var field)) continue;
                foreach (var uid in ReferenceModelSchema.SplitList(value))
                {
                    if (field.LinkTarget == ReferenceLinkTarget.Hybrid)
                    {
                        Assert.True(models.ContainsKey(uid), $"{m.Make} {m.Model}: {key} names no built-in model");
                        continue;
                    }
                    Assert.True(components.TryGetValue(uid, out var kind), $"{m.Make} {m.Model}: {key} names no built-in component ({uid})");
                    Assert.Equal(ReferenceComponents.KindOf(field.LinkTarget), kind);
                }
            }
        }
    }

    private static ReferenceComponentSeeder.Entry Entry(Dictionary<string, string> values, Dictionary<string, string>? replaces = null) =>
        new(ReferenceComponentKind.Transducer, "Acme", "C1-5", null, null)
        {
            Values = values, Replaces = replaces ?? new Dictionary<string, string>()
        };

    [Fact]
    public void A_later_catalogue_fills_blank_fields_and_never_overwrites_an_entered_value()
    {
        var current = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["freqMin"] = "2", ["freqMax"] = "6" };
        var filled = ReferenceComponentSeeder.Fill(current,
            Entry(new() { ["freqMin"] = "1", ["freqMax"] = "5", ["arrayType"] = "Curved" }, new() { ["freqMax"] = "6" }))!;

        Assert.Equal("2", filled["freqMin"]);           // entered by someone: kept
        Assert.Equal("5", filled["freqMax"]);           // still what the earlier version seeded: replaced
        Assert.Equal("Curved", filled["arrayType"]);    // blank: filled
        Assert.Null(ReferenceComponentSeeder.Fill(new Dictionary<string, string?> { ["arrayType"] = "Curved" },
            Entry(new() { ["arrayType"] = "Curved" })));
    }

    [Fact]
    public void The_seed_adds_every_component_once_with_computed_uids_and_keeps_deleted_ones_deleted()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var on = new SeedersOn();

        Assert.Equal(Catalogue.Components.Count, ReferenceComponentSeeder.Run());
        var seeded = ReferenceComponents.GetComponents();
        Assert.Equal(Catalogue.Components.Count, seeded.Count);
        Assert.All(Catalogue.Components, c => Assert.NotNull(ReferenceComponents.GetComponentByUid(ReferenceComponentSeeder.UidOf(c))));

        // Once per catalogue version.
        Assert.Equal(0, ReferenceComponentSeeder.Run());
        Assert.Equal(Catalogue.Version.ToString(), AppSettings.Get(ReferenceComponentSeeder.SeedVersionKey));
        if (seeded.Count == 0) return;

        // A component deleted on purpose stays deleted when a later version runs.
        ReferenceComponents.DeleteComponent(seeded[0].Id);
        using (var c = db.Open()) AppSettings.Set(c, ReferenceComponentSeeder.SeedVersionKey, Catalogue.Version.ToString());
        Assert.Equal(0, ReferenceComponentSeeder.Run());
        Assert.Null(ReferenceComponents.GetComponentByUid(seeded[0].Uid));
    }

    [Fact]
    public void A_users_own_component_of_the_same_name_is_kept_and_not_doubled()
    {
        if (Catalogue.Components.Count == 0) return;
        using var db = TestDatabase.Create(includeSuites: true);
        using var on = new SeedersOn();
        var entry = Catalogue.Components[0];
        var own = ReferenceComponents.AddComponent(new ReferenceComponent
            { Kind = entry.Kind, Make = entry.Make.ToUpperInvariant(), Model = entry.Model, Notes = "Mine" });

        ReferenceComponentSeeder.Run();
        var same = ReferenceComponents.GetComponents(entry.Kind)
            .Where(c => string.Equals(c.Make, entry.Make, StringComparison.OrdinalIgnoreCase) && c.Model == entry.Model).ToList();
        Assert.Single(same);
        Assert.Equal(own, same[0].Id);
        Assert.Equal("Mine", same[0].Notes);
        // A built-in model's link (the computed Uid) still finds the user's own entry.
        Assert.Equal(own, ReferenceComponents.GetComponentByUid(ReferenceComponentSeeder.UidOf(entry))?.Id);
    }

    [Fact]
    public void Built_in_models_seeded_after_the_components_show_their_link_names()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var on = new SeedersOn();
        ReferenceComponentSeeder.Run();
        ReferenceModelSeeder.Run();

        var linked = ReferenceModelSeeder.Load().Models.FirstOrDefault(m => m.Values.ContainsKey("transducers"));
        if (linked is null) return;
        var first = ReferenceModelSchema.SplitList(linked.Values["transducers"])[0];
        Assert.NotNull(ReferenceComponents.GetComponentByUid(first));
    }
}
