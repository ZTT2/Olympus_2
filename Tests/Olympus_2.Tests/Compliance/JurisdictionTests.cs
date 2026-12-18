using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Models.Import;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Compliance;

/// <summary>Jurisdictions (regulatory limits, step 1): codes and parents of the built-in data, a site's country and state, a unit's own, the import and the formulas.</summary>
public class JurisdictionTests
{
    [Fact]
    public void Every_built_in_jurisdiction_has_a_code_and_every_state_has_the_United_States_as_parent()
    {
        var all = RegulationLibrary.All;
        Assert.Equal("US", all[0].Code);
        Assert.Equal("United States", all[0].CountryTitle);
        Assert.Null(all[0].Parent);
        Assert.All(all.Skip(1).TakeWhile(j => j.Code.StartsWith("US-", StringComparison.Ordinal)), j =>
        {
            Assert.Equal("US", j.Parent);
            Assert.Matches("^US-[A-Z]{2}$", j.Code);
        });
        Assert.Equal("US-TX", RegulationLibrary.Find("Texas")!.Code);
        Assert.Equal("US-DC", RegulationLibrary.Find("District of Columbia")!.Code);
        Assert.Equal(all.Count, all.Select(j => j.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(UsStates.All.Length, all.Count(j => j.Parent == "US"));
        Assert.Equal(new[] { "US", "CN", "FR", "DE", "IT", "JP", "KR", "ES", "GB" }, RegulationLibrary.Countries.Select(c => c.Code));   // the EU is a union, not a country
        Assert.All(all.Where(j => j.Parent == "EU"), j => Assert.True(j.IsCountry, j.Name));
        Assert.Equal(UsStates.All, RegulationLibrary.RegionsOf(null).Select(r => r.Name));
        Assert.All(RequirementLibrary.All, s => Assert.Equal(RegulationLibrary.Find(s.Jurisdiction)!.Code, s.Code));
    }

    [Fact]
    public void A_chain_runs_from_a_state_to_its_country()
    {
        Assert.Equal(new[] { "US-TX", "US" }, RegulationLibrary.Chain("us-tx").Select(j => j.Code));
        Assert.Equal(new[] { "US" }, RegulationLibrary.Chain("US").Select(j => j.Code));
        Assert.Equal(new[] { "DE", "EU" }, RegulationLibrary.Chain("de").Select(j => j.Code));   // a member state: the European Union's rules apply as well
        Assert.Empty(RegulationLibrary.Chain("XX-YY"));
        Assert.Empty(RegulationLibrary.Chain(null));
    }

    [Theory]
    [InlineData(null, "Texas", "US-TX")]
    [InlineData(null, "TX", "US-TX")]
    [InlineData("US", " tx ", "US-TX")]
    [InlineData("US", "US-NM", "US-NM")]
    [InlineData(null, "Deleware", "US-DE")]
    [InlineData(null, "", "US")]
    [InlineData(null, "Ontario", null)]
    [InlineData("XX", "Texas", null)]
    public void A_place_is_read_from_a_country_and_a_state_name_abbreviation_or_code(string? country, string? state, string? code) =>
        Assert.Equal(code, RegulationLibrary.CodeFor(country, state));

    [Fact]
    public void A_unit_is_in_its_sites_state_unless_it_has_its_own()
    {
        var texas = new Sites { SiteID = 1, State = "Texas" };
        Assert.Equal("US-TX", UnitJurisdiction.CodeOf(new Units { SiteID = 1 }, texas));
        Assert.Equal("US-NM", UnitJurisdiction.CodeOf(new Units { SiteID = 1, RegulatedIn = "US-NM" }, texas));
        Assert.Equal("US-TX", UnitJurisdiction.CodeOf(new Units { SiteID = 1, RegulatedIn = "nowhere" }, texas));   // an unknown code is ignored
        Assert.Null(UnitJurisdiction.CodeOf(new Units(), null));
        Assert.Equal("US", UnitJurisdiction.CodeOf(new Sites { State = null }));

        var sites = new[] { texas, new Sites { SiteID = 2, State = null }, new Sites { SiteID = 3, State = "Atlantis" } };
        Assert.Equal(new int?[] { 2, 3 }, UnitJurisdiction.WithoutRegion(sites).Select(s => s.SiteID));
    }

    [Fact]
    public void A_unit_has_its_jurisdiction_country_and_state_for_formulas()
    {
        var values = UnitAttributeReader.JurisdictionValues("US-TX").ToDictionary(p => p.Key, p => p.Value.Value?.Text);
        Assert.Equal("US-TX", values[UnitAttributeReader.JurisdictionKey]);
        Assert.Equal("US", values[UnitAttributeReader.CountryKey]);
        Assert.Equal("Texas", values[UnitAttributeReader.StateKey]);

        var none = UnitAttributeReader.JurisdictionValues(null).ToDictionary(p => p.Key, p => p.Value.Value);
        Assert.All(none.Values, Assert.Null);   // no site: a formula that reads it says so
        Assert.Contains(UnitAttributeReader.StateKey, UnitAttributeReader.KeysFor(Modalities.CT).Keys);
    }

    [Fact]
    public void The_import_stores_a_state_by_its_name_and_refuses_one_it_does_not_know()
    {
        var table = CsvReader.Read("Site name,City,State\nMercy,Austin,tx\nValley,Reno,Nevada\nNorth,Toronto,Ontario\n");
        var plan = EquipmentImport.Plan(table, EquipmentImport.GuessMapping(table.Headers), new ImportExisting([], [], _ => []));

        Assert.Equal("Texas", plan.Rows[0].Site.State);
        Assert.Equal("Nevada", plan.Rows[1].Site.State);
        Assert.Equal("Unknown state \"Ontario\".", Assert.Single(plan.Rows[2].Problems));
    }

    [Fact]
    public void A_site_and_a_unit_keep_their_jurisdiction()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var site = new Sites { Name = "Border Clinic", FacilityName = "Border", AddressLine1 = "1 Main", City = "El Paso", State = "Texas", ZIP = "79901", Shortcode = "BC" };
        Assert.True(EquipmentManager.AddSite(site));
        var unit = new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "J-1", RegulatedIn = "US-NM" };
        Assert.True(EquipmentManager.AddUnit(unit));

        var stored = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "J-1");
        Assert.Equal("US-NM", stored.RegulatedIn);
        Assert.Equal("US-NM", UnitJurisdiction.CodeOf(stored));
        stored.RegulatedIn = null;
        Assert.True(EquipmentManager.EditUnit(stored));
        Assert.Equal("US-TX", UnitJurisdiction.CodeOf(EquipmentManager.GetUnits().Single(u => u.SerialNumber == "J-1")));
        Assert.Null(EquipmentManager.GetSite(site.SiteID!.Value)!.Country);
    }

    [Fact]
    public void A_state_rule_can_be_copied_to_every_site_in_the_state()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        Sites Add(string name, string state)
        {
            var site = new Sites { Name = name, FacilityName = name, AddressLine1 = "1 Main", City = "Town", State = state, ZIP = "79901", Shortcode = name[..2] };
            Assert.True(EquipmentManager.AddSite(site));
            return site;
        }

        var austin = Add("Austin", "Texas");
        var dallas = Add("Dallas", "Texas");
        var reno = Add("Reno", "Nevada");
        Olympus_2.Models.Testing.SiteTestRules.Save(dallas.SiteID!.Value, [new(0, dallas.SiteID!.Value, Modalities.CT, 6, null, "Old"), new(0, dallas.SiteID!.Value, Modalities.XRayRoom, 24, null, null)]);

        var others = Olympus_2.Models.Testing.SiteTestRules.SitesInSameRegion(austin, EquipmentManager.GetSites());
        Assert.Equal(new[] { "Dallas" }, others.Select(s => s.Name));

        var rule = new Olympus_2.Models.Testing.SiteTestRule(0, austin.SiteID!.Value, Modalities.CT, 12, null, "25 TAC 289.227");
        Olympus_2.Models.Testing.SiteTestRules.CopyToSites(others.Select(s => s.SiteID!.Value), [rule]);
        var dallasRules = Olympus_2.Models.Testing.SiteTestRules.ForSite(dallas.SiteID!.Value);
        Assert.Equal(2, dallasRules.Count);
        Assert.Equal((12, "25 TAC 289.227"), dallasRules.Where(r => r.Modality == Modalities.CT).Select(r => (r.IntervalMonths ?? 0, r.Reason)).Single());
        Assert.Equal(24, dallasRules.Single(r => r.Modality == Modalities.XRayRoom).IntervalMonths);
        Assert.Empty(Olympus_2.Models.Testing.SiteTestRules.ForSite(reno.SiteID!.Value));
    }
}
