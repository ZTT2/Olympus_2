using System.Text.Json;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Calculation;

/// <summary>The built-in radionuclide table and the transmission maths built on it.</summary>
public class RadionuclideTableTests
{
    private static Radionuclide Nuclide(string name)
    {
        RadionuclideDataService.Reload();
        return RadionuclideDataService.Get(name) ?? throw new InvalidOperationException(name);
    }

    [Fact]
    public void Every_entry_has_a_half_life_gamma_and_increasing_lead_layers()
    {
        foreach (var e in RadionuclideTable.Entries)
        {
            Assert.True(e.HalfLifeHours > 0, e.Name);
            Assert.True(e.ExposureRateConstant > 0, e.Name);
            var l = e.Lead;
            Assert.True(0 < l.Hvl && l.Hvl < l.Qvl && l.Qvl < l.Tvl && l.Tvl < l.Cvl && l.Cvl < l.Mvl, e.Name);
            foreach (var (material, fit) in e.Fits)
            {
                Assert.Contains(material, ShieldingOptions.Materials);
                Assert.False(string.IsNullOrWhiteSpace(fit.Source), $"{e.Name} {material}");
            }
        }
    }

    [Fact]
    public void Nuclide_names_are_unique() =>
        Assert.Equal(RadionuclideTable.Entries.Count,
            RadionuclideTable.Entries.Select(e => e.Name.ToUpperInvariant()).Distinct().Count());

    [Fact]
    public void Common_check_sources_are_listed()
    {
        foreach (var name in new[] { "F-18", "Ga-68", "Ge-68", "Tc-99m", "I-131", "Lu-177", "Co-57", "Cs-137", "Am-241", "Ba-133", "Na-22" })
            Assert.NotNull(Nuclide(name));
    }

    [Fact]
    public void Lookup_ignores_case_and_spaces()
    {
        Assert.Equal("Tc-99m", Nuclide(" tc-99M ").Name);
        Assert.Null(RadionuclideDataService.Get("Xx-999"));
        Assert.Null(RadionuclideDataService.Get(null));
    }

    [Fact]
    public void Air_kerma_rate_constant_converts_gamma_at_8_76_mGy_per_R()
    {
        // F-18: 5.68 R·cm²/(mCi·h) × 8.76 mGy/R × 1000 µGy/mGy × 1e-4 m²/cm² ÷ 37 MBq/mCi.
        Assert.Equal(0.13448, Nuclide("F-18").AirKermaRateConstant!.Value, 4);
    }

    [Fact]
    public void Air_kerma_rate_follows_the_inverse_square_law()
    {
        var cs = Nuclide("Cs-137");
        var at1 = cs.AirKermaRate(37, 1)!.Value;
        Assert.Equal(at1 / 4, cs.AirKermaRate(37, 2)!.Value, 10);
        Assert.Null(cs.AirKermaRate(37, 0));
    }

    [Fact]
    public void Decay_halves_the_activity_each_half_life()
    {
        var tc = Nuclide("Tc-99m");
        Assert.Equal(0.5, tc.DecayFactor(6.015), 6);
        var cs = Nuclide("Cs-137");
        var reference = new DateTime(2025, 1, 1);
        Assert.Equal(100 * Math.Exp(-Math.Log(2) / 30.1671), cs.ActivityAt(100, reference, reference.AddDays(365.25), TimeZoneInfo.Utc), 4);
        // A date before the reference date gives a higher activity.
        Assert.True(cs.ActivityAt(100, reference, reference.AddYears(-1), TimeZoneInfo.Utc) > 100);
    }

    [Fact]
    public void Tg108_concrete_fit_reproduces_the_published_511_keV_transmission()
    {
        var f18 = Nuclide("F-18");
        Assert.Equal(0.3987, f18.Transmission("Concrete", 100)!.Value, 3);
        Assert.Equal(0.0904, f18.Transmission("Concrete", 200)!.Value, 3);
        // 10 cm of concrete ≈ 6.9 mm of lead at 511 keV.
        Assert.InRange(f18.LeadEquivalentOf("Concrete", 100)!.Value, 6.75, 7.05);
    }

    [Theory]
    [InlineData("F-18")]
    [InlineData("Tc-99m")]
    [InlineData("I-131")]
    [InlineData("Lu-177")]
    public void Lead_fits_agree_with_the_independent_Smith_Stabin_half_value_layer(string name)
    {
        // Two independent sources: an Archer fit (TG-108 or Oumano 2025) and Smith & Stabin's lead HVL.
        var n = Nuclide(name);
        var entry = RadionuclideTable.Entries.Single(e => e.Name == name);
        var hvl = n.Thickness("Lead", 0.5)!.Value;
        Assert.InRange(hvl / entry.Lead.Hvl, 0.85, 1.15);
    }

    [Fact]
    public void Thickness_inverts_transmission_for_every_curve()
    {
        foreach (var n in RadionuclideDataService.All)
        foreach (var material in ShieldingOptions.Materials.Where(n.HasData))
        foreach (var x in new[] { 0.05, 0.5, 2.0, 10.0, 80.0 })
        {
            var b = n.Transmission(material, x)!.Value;
            if (b < 1e-12) continue;
            Assert.Equal(x, n.Thickness(material, b)!.Value, 3);
        }
    }

    [Fact]
    public void Transmission_falls_as_the_barrier_gets_thicker()
    {
        foreach (var n in RadionuclideDataService.All)
        foreach (var material in ShieldingOptions.Materials.Where(n.HasData))
        {
            var previous = 1.0;
            for (var x = 1.0; x <= 300; x += 1)
            {
                var b = n.Transmission(material, x)!.Value;
                Assert.True(b < previous || b == 0, $"{n.Name} {material} at {x} mm");
                previous = b;
            }
        }
    }

    [Fact]
    public void Lead_layers_give_the_tabulated_transmissions_when_there_is_no_fit()
    {
        var cs = Nuclide("Cs-137");
        var l = RadionuclideTable.Entries.Single(e => e.Name == "Cs-137").Lead;
        Assert.Equal(1.0, cs.Transmission("Lead", 0)!.Value, 10);
        Assert.Equal(0.5, cs.Transmission("Lead", l.Hvl)!.Value, 10);
        Assert.Equal(0.1, cs.Transmission("Lead", l.Tvl)!.Value, 10);
        Assert.Equal(0.001, cs.Transmission("Lead", l.Mvl)!.Value, 10);
        Assert.True(cs.Transmission("Lead", l.Mvl + 10) < 0.001);
        Assert.Equal(l.Tvl, cs.LeadEquivalent(0.1)!.Value, 6);
    }

    [Fact]
    public void Materials_without_data_report_nothing_rather_than_a_guess()
    {
        var cs = Nuclide("Cs-137");
        Assert.False(cs.HasData("Concrete"));
        Assert.Null(cs.Transmission("Concrete", 100));
        Assert.Null(cs.Thickness("Concrete", 0.5));
        Assert.Null(cs.DataSource("Concrete"));
        Assert.Null(Nuclide("Tc-99m").Transmission("Wood", 10));
    }

    [Fact]
    public void Each_curve_names_its_reference()
    {
        Assert.Contains("TG-108", Nuclide("F-18").DataSource("Lead"));
        Assert.Contains("Oumano", Nuclide("Tc-99m").DataSource("Gypsum Wallboard"));
        Assert.Contains("Smith & Stabin", Nuclide("Cs-137").DataSource("Lead"));
    }

    private static TimeZoneInfo NewYork()
    {
        foreach (var id in new[] { "America/New_York", "Eastern Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
        throw new InvalidOperationException("No Eastern time zone on this machine.");
    }

    [Fact]
    public void Short_lived_means_a_half_life_under_48_hours()
    {
        Assert.True(Nuclide("Tc-99m").IsShortLived);
        Assert.True(Nuclide("F-18").IsShortLived);
        Assert.False(Nuclide("Cs-137").IsShortLived);
    }

    [Fact]
    public void Tc99m_decays_to_half_in_one_half_life_within_the_same_day()
    {
        var tc = Nuclide("Tc-99m");
        var reference = new DateTime(2026, 11, 7, 8, 0, 0);
        var at = reference.AddHours(tc.HalfLifeHours);
        Assert.Equal(50, tc.ActivityAt(100, reference, at, TimeZoneInfo.Utc), 6);
        Assert.Equal(100, tc.ActivityAt(100, reference, reference, TimeZoneInfo.Utc), 9);
        Assert.Equal(100, tc.ActivityAt(100, new DateTime(2026, 11, 7), new DateTime(2026, 11, 7), TimeZoneInfo.Utc), 9);   // day only: no decay
    }

    [Fact]
    public void An_interval_across_the_spring_daylight_saving_change_is_one_hour_shorter_in_utc()
    {
        var tc = Nuclide("Tc-99m");
        var zone = NewYork();
        var reference = new DateTime(2026, 3, 8, 0, 0, 0);                       // 2026-03-08 02:00 clocks go to 03:00
        var at = new DateTime(2026, 3, 8, 12, 0, 0);                             // 11 h later, not 12
        Assert.Equal(100 * tc.DecayFactor(11), tc.ActivityAt(100, reference, at, zone), 9);
        Assert.Equal(100 * tc.DecayFactor(12), tc.ActivityAt(100, reference, at, TimeZoneInfo.Utc), 9);
    }

    [Fact]
    public void The_day_only_decay_counts_whole_24_hour_days_across_a_daylight_saving_change()
    {
        var tc = Nuclide("Tc-99m");
        Assert.Equal(100 * tc.DecayFactor(24), tc.ActivityAtDay(100, new DateTime(2026, 3, 7), new DateTime(2026, 3, 8)), 9);
        Assert.Equal(100 * tc.DecayFactor(24), tc.ActivityAtDay(100, new DateTime(2026, 10, 31, 9, 0, 0), new DateTime(2026, 11, 1, 9, 0, 0)), 9);
    }

    [Fact]
    public void A_local_time_that_does_not_exist_uses_the_standard_offset_and_one_that_repeats_is_standard_time()
    {
        var zone = NewYork();
        var skipped = new DateTime(2026, 3, 8, 2, 30, 0);                        // never on the wall clock
        Assert.Equal(new DateTime(2026, 3, 8, 7, 30, 0), Radionuclide.ToUtc(skipped, zone));
        var repeated = new DateTime(2026, 11, 1, 1, 30, 0);                      // 01:00–02:00 happens twice
        Assert.Equal(new DateTime(2026, 11, 1, 6, 30, 0), Radionuclide.ToUtc(repeated, zone));
        Assert.Equal(new DateTime(2026, 7, 1, 16, 0, 0), Radionuclide.ToUtc(new DateTime(2026, 7, 1, 12, 0, 0), zone));
        var tc = Nuclide("Tc-99m");
        Assert.True(double.IsFinite(tc.ActivityAt(100, new DateTime(2026, 3, 8, 1, 0, 0), skipped, zone)));
    }

    [Fact]
    public void Reference_times_combine_format_and_parse()
    {
        var day = new DateTime(2026, 11, 7, 13, 0, 0);
        Assert.Equal(day, ReferenceTimes.Combine(day, null));                    // no time: the date as it is
        Assert.Equal(new DateTime(2026, 11, 7, 8, 5, 0), ReferenceTimes.Combine(day, new TimeSpan(8, 5, 0)));
        Assert.Equal("08:05", ReferenceTimes.Text(new TimeSpan(8, 5, 0)));
        Assert.Null(ReferenceTimes.Text(null));
        Assert.Equal(new TimeSpan(23, 59, 0), ReferenceTimes.Parse("23:59"));
        Assert.Null(ReferenceTimes.Parse(null));
        Assert.Null(ReferenceTimes.Parse("24:00"));
        Assert.Null(ReferenceTimes.Parse("noon"));
        Assert.True(ReferenceTimes.IsValid(null));
        Assert.True(ReferenceTimes.IsValid(TimeSpan.Zero));
        Assert.False(ReferenceTimes.IsValid(TimeSpan.FromHours(24)));
        Assert.False(ReferenceTimes.IsValid(TimeSpan.FromMinutes(-1)));
    }
}

/// <summary>radionuclide-data.json overrides and additions.</summary>
public class RadionuclideDataServiceTests
{
    [Fact]
    public void A_template_is_written_when_the_file_is_missing()
    {
        if (File.Exists(RadionuclideDataService.FilePath)) File.Delete(RadionuclideDataService.FilePath);
        RadionuclideDataService.Reload();
        Assert.True(File.Exists(RadionuclideDataService.FilePath));
        Assert.False(RadionuclideDataService.Get("Tc-99m")!.HasUserEnteredValues);
    }

    [Fact]
    public void File_values_override_and_extend_the_built_in_table()
    {
        var file = new
        {
            Nuclides = new object[]
            {
                new
                {
                    Name = "tc-99m",
                    ExposureRateConstant = 0.8,
                    Fits = new Dictionary<string, object>
                    {
                        ["Wood"] = new { Alpha = 0.01, Beta = -0.005, Gamma = 1.0, Source = "Local measurement" },
                        ["Steel"] = new { Alpha = 0.2 } // incomplete: ignored
                    }
                },
                new { Name = "Xx-1", HalfLifeHours = 10.0, ExposureRateConstant = 1.0 },
                new { Name = "Xx-2", ExposureRateConstant = 1.0 } // no half-life: skipped
            }
        };

        try
        {
            File.WriteAllText(RadionuclideDataService.FilePath, JsonSerializer.Serialize(file));
            RadionuclideDataService.Reload();

            var tc = RadionuclideDataService.Get("Tc-99m")!;
            Assert.Equal(0.8, tc.ExposureRateConstant);
            Assert.Equal(6.015, tc.HalfLifeHours);                       // kept
            Assert.True(tc.HasUserEnteredValues);
            Assert.Equal("Local measurement (user-entered)", tc.DataSource("Wood"));
            Assert.Contains("Oumano", tc.DataSource("Steel"));            // built-in fit kept
            Assert.NotNull(tc.Transmission("Wood", 50));

            var added = RadionuclideDataService.Get("Xx-1")!;
            Assert.Equal(10.0, added.HalfLifeHours);
            Assert.True(added.HasUserEnteredValues);
            Assert.Null(RadionuclideDataService.Get("Xx-2"));
            Assert.Equal("Xx-1", RadionuclideDataService.Names.Last());
        }
        finally
        {
            File.Delete(RadionuclideDataService.FilePath);
            RadionuclideDataService.Reload();
        }

        Assert.Equal(0.795, RadionuclideDataService.Get("Tc-99m")!.ExposureRateConstant);
    }

    [Fact]
    public void An_unreadable_file_falls_back_to_the_built_in_table()
    {
        try
        {
            File.WriteAllText(RadionuclideDataService.FilePath, "{ not json");
            RadionuclideDataService.Reload();
            Assert.Equal(RadionuclideTable.Entries.Count, RadionuclideDataService.All.Count);
        }
        finally
        {
            File.Delete(RadionuclideDataService.FilePath);
            RadionuclideDataService.Reload();
        }
    }
}

/// <summary>The shielding design's calculation method.</summary>
public class CalculationMethodTests
{
    [Fact]
    public void Designs_with_no_method_stored_are_radiographic()
    {
        Assert.Equal(ShieldingOptions.MethodRadiographic, ShieldingOptions.EffectiveCalculationMethod(null));
        Assert.Equal(ShieldingOptions.MethodRadiographic, new ShieldingDesign().EffectiveCalculationMethod);
        Assert.Equal(ShieldingOptions.MethodCt, new ShieldingDesign { CalculationMethod = ShieldingOptions.MethodCt }.EffectiveCalculationMethod);
    }

    [Fact]
    public void Default_method_is_always_one_the_editor_can_offer()
    {
        foreach (var modality in new[] { Modalities.XRayRoom, Modalities.CT, Modalities.NMGammaCamera, Modalities.NMPET, null })
            Assert.Contains(ShieldingOptions.DefaultCalculationMethodFor(modality), ShieldingOptions.AvailableCalculationMethods);
        Assert.Equal(ShieldingOptions.MethodRadiographic, ShieldingOptions.DefaultCalculationMethodFor(Modalities.XRayRoom));
        Assert.All(ShieldingOptions.AvailableCalculationMethods, m => Assert.Contains(m, ShieldingOptions.CalculationMethods));
    }

    [Fact]
    public void Calculation_method_round_trips_through_the_database()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();

        var withMethod = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "With method", CalculationMethod = ShieldingOptions.MethodRadiographic
        });
        var without = ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Older design" });

        Assert.Equal(ShieldingOptions.MethodRadiographic, ShieldingManager.GetDesign(withMethod)!.CalculationMethod);
        var old = ShieldingManager.GetDesign(without)!;
        Assert.Null(old.CalculationMethod);
        Assert.Equal(ShieldingOptions.MethodRadiographic, old.EffectiveCalculationMethod);

        var d = ShieldingManager.GetDesign(withMethod)!;
        d.CalculationMethod = ShieldingOptions.MethodOutside;
        ShieldingManager.UpdateDesign(d);
        Assert.Equal(ShieldingOptions.MethodOutside, ShieldingManager.GetDesign(withMethod)!.CalculationMethod);
    }

    [AvaloniaFact]
    public void Editor_sets_and_saves_the_method()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());

        Assert.Equal(ShieldingOptions.DefaultCalculationMethodFor(unit.Modality), vm.CalculationMethod);
        Assert.Equal(ShieldingOptions.AvailableCalculationMethods, vm.CalculationMethodOptions);
        Assert.Equal(ShieldingOptions.AvailableCalculationMethods.Length > 1, vm.ShowCalculationMethod);

        vm.Name = "Method saved";
        try { vm.SaveCommand.Execute(null); } catch (Exception) { /* closing a dialog that was never shown */ }

        var saved = Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id));
        Assert.Equal(vm.CalculationMethod, ShieldingManager.GetDesign(saved.DesignID)!.CalculationMethod);
    }
}
