using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.Tests.Integration;

/// <summary>The Library's manufacturer (the make's brand) and product line of a reference model, worked out from its names.</summary>
public class ProductLinesTests
{
    [Theory]
    [InlineData("GE HealthCare", "GE")]
    [InlineData("GE Healthcare", "GE")]
    [InlineData("Canon Medical Systems", "Canon")]
    [InlineData("Siemens Healthineers", "Siemens")]
    [InlineData("Samsung Medison", "Samsung")]
    [InlineData("Philips", "Philips")]
    [InlineData(null, ProductLines.NoManufacturer)]
    [InlineData("  ", ProductLines.NoManufacturer)]
    public void The_manufacturer_is_the_brand_of_the_make(string? make, string expected) =>
        Assert.Equal(expected, ProductLines.Manufacturer(make));

    [Theory]
    [InlineData("GE HealthCare", "Revolution Apex", "Revolution")]
    [InlineData("GE HealthCare", "Revolution CT", "Revolution")]
    [InlineData("GE HealthCare", "LightSpeed16", "LightSpeed")]
    [InlineData("GE HealthCare", "LightSpeed VCT XT", "LightSpeed")]
    [InlineData("Canon Medical Systems", "Aquilion Prime SP", "Aquilion")]
    [InlineData("Canon Medical Systems", "Aquilion ONE PRISM Edition", "Aquilion ONE")]
    [InlineData("Canon Medical Systems", "Aquilion ONE", "Aquilion ONE")]
    [InlineData("Siemens Healthineers", "SOMATOM go.Top", "SOMATOM")]
    [InlineData("Siemens Healthineers", "MAGNETOM Free.Max", "MAGNETOM")]
    [InlineData("Hologic", "Selenia Dimensions 3000", "Selenia Dimensions")]
    [InlineData("Hologic", "Selenia", "Selenia")]
    [InlineData("Carestream", "DRX-Revolution Nano", "DRX")]
    [InlineData("Philips", "Mx8000 IDT", "Mx")]
    [InlineData("Samsung Medison", "HS70A", "HS")]
    [InlineData("Ziehm Imaging", "Ziehm Vision RFD", "Vision")]
    [InlineData("Medtronic", "O-arm O2", "O-arm")]
    [InlineData("Canon Medical Systems", "Infinix-i Sky+", "Infinix")]
    [InlineData("Canon Medical Systems", "Alphenix Core +", "Alphenix")]
    [InlineData("GE", null, "")]
    public void The_product_line_is_the_series_name_at_the_front_of_the_model(string? make, string? model, string expected) =>
        Assert.Equal(expected, ProductLines.Of(make, model));

    [Theory]
    [InlineData("GE HealthCare", "Revolution Apex", "Revolution", "Apex")]
    [InlineData("GE HealthCare", "LightSpeed16", "LightSpeed", "LightSpeed16")]
    [InlineData("Canon Medical Systems", "Aquilion ONE GENESIS Edition", "Aquilion ONE", "GENESIS Edition")]
    [InlineData("Ziehm Imaging", "Ziehm Solo FD", "Solo", "FD")]
    [InlineData("Hologic", "Selenia", "Selenia", "Selenia")]
    public void The_short_name_drops_the_make_and_the_line(string make, string model, string line, string expected) =>
        Assert.Equal(expected, ProductLines.ShortName(make, model, line));

    [Fact]
    public void A_line_written_in_several_cases_shows_its_most_used_spelling() =>
        Assert.Equal("Artis", ProductLines.Spelling(new[] { "ARTIS", "Artis", "Artis", "ARTIS", "Artis" }));

    [Fact]
    public void Every_built_in_model_has_a_manufacturer_and_a_product_line()
    {
        var models = ReferenceModelSeeder.Load().Models;
        Assert.All(models, m =>
        {
            Assert.NotEqual(ProductLines.NoManufacturer, ProductLines.Manufacturer(m.Make));
            Assert.NotEqual(string.Empty, ProductLines.Of(m.Make, m.Model));
        });

        // The case that asked for this: GE's CT Revolution models sit under one line.
        var revolution = models.Where(m => m.Modality == ModalityGroup.CT && ProductLines.Manufacturer(m.Make) == "GE" &&
                                           ProductLines.Of(m.Make, m.Model) == "Revolution").ToList();
        Assert.True(revolution.Count >= 15, $"{revolution.Count} Revolution models");
        // "GE HealthCare" and "GE Healthcare" are one manufacturer.
        Assert.Single(models.Where(m => m.Make.StartsWith("GE")).Select(m => ProductLines.Manufacturer(m.Make)).Distinct());
    }
}
