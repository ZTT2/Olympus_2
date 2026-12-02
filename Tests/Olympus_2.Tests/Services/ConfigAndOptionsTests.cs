using Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

public class GlobalConfigTests
{
    [Fact]
    public void Tests_use_an_isolated_data_folder()
    {
        Assert.StartsWith(TestEnvironment.Root, GlobalConfig.appFolder);
        Assert.True(Directory.Exists(GlobalConfig.assetPath_Shielding));
        Assert.True(Directory.Exists(GlobalConfig.assetPath_Sites));
    }

    [Theory]
    [InlineData("Prov Test", "Prov Test")]
    [InlineData("  a:b/c\\d*e?  ", "a_b_c_d_e_")]
    [InlineData("Report.", "Report")]
    [InlineData("<>", "__")]
    [InlineData("", "image")]
    [InlineData(null, "image")]
    public void Safe_file_names_work_on_every_os(string? name, string expected) =>
        Assert.Equal(expected, GlobalConfig.SafeFileName(name));

    [Fact]
    public void Safe_file_name_uses_the_fallback() => Assert.Equal("Site", GlobalConfig.SafeFileName("  ", "Site"));

    [Fact]
    public void Asset_paths_are_stored_portably_and_resolved_back()
    {
        var file = Path.Combine(GlobalConfig.assetPath_Units, $"unit_{Guid.NewGuid():N}.png");
        File.WriteAllBytes(file, new byte[] { 1, 2, 3 });

        var stored = GlobalConfig.ToStoredAssetPath(file);
        Assert.Equal($"Units/{Path.GetFileName(file)}", stored);
        Assert.Equal(file, GlobalConfig.ResolveAssetPath(stored));
    }

    [Fact]
    public void Legacy_windows_paths_from_another_machine_are_resolved()
    {
        var name = $"site_{Guid.NewGuid():N}.png";
        var file = Path.Combine(GlobalConfig.assetPath_Sites, name);
        File.WriteAllBytes(file, new byte[] { 1 });

        Assert.Equal(file, GlobalConfig.ResolveAssetPath($@"C:\Users\someone\AppData\Roaming\Olympus\Olympus2\Assets\Sites\{name}"));
        Assert.Equal(file, GlobalConfig.ResolveAssetPath($"/old/place/{name}")); // bare file name fallback
    }

    [Fact]
    public void Paths_outside_the_assets_folder_are_kept_and_missing_files_resolve_to_null()
    {
        var outside = Path.Combine(Path.GetTempPath(), "elsewhere.png");
        Assert.Equal(outside, GlobalConfig.ToStoredAssetPath(outside));
        Assert.Null(GlobalConfig.ResolveAssetPath("Units/does-not-exist.png"));
        Assert.Null(GlobalConfig.ResolveAssetPath(null));
    }

    [Theory]
    [InlineData("../{0}")]
    [InlineData("Units/../../{0}")]
    [InlineData(@"..\{0}")]
    public void Relative_paths_cannot_climb_out_of_the_assets_folder(string template)
    {
        var name = $"outside_{Guid.NewGuid():N}.png";
        var file = Path.Combine(GlobalConfig.appFolder, name);   // the folder above Assets
        File.WriteAllBytes(file, new byte[] { 1 });
        try { Assert.Null(GlobalConfig.ResolveAssetPath(string.Format(template, name))); }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Connection_string_points_at_the_current_database()
    {
        // A file: URI of the path with the SQLCipher 4 parameters, and the device key (D148).
        Assert.Contains(Db.FileUri(GlobalConfig.currentDBPath), GlobalConfig.ConnectionString);
        Assert.Contains(GlobalConfig.databaseKey!.ToRawKey(), GlobalConfig.ConnectionString);
    }
}

public class OptionsTests
{
    [Theory]
    [InlineData("Mammography", Modalities.MammoRoom)]
    [InlineData("gamma camera", Modalities.NMGammaCamera)]
    [InlineData("PET", Modalities.NMPET)]
    [InlineData("X-Ray (Room)", Modalities.XRayRoom)]
    [InlineData("Something else", "Something else")]
    public void Legacy_modality_names_are_normalised(string value, string expected) =>
        Assert.Equal(expected, Modalities.Normalize(value));

    [Fact]
    public void Modality_matching_is_case_insensitive_and_null_safe()
    {
        Assert.True(Modalities.Is("x-ray (room)", Modalities.XRayRoom));
        Assert.False(Modalities.Is(null, Modalities.XRayRoom));
        Assert.False(Modalities.Is("CT", Modalities.MRI));
    }

    [Fact]
    public void Us_states_include_all_states_and_fix_the_old_spelling()
    {
        Assert.Contains("Alaska", UsStates.All);
        Assert.True(UsStates.All.Length >= 50);
        Assert.Equal("Delaware", UsStates.Normalize("Deleware"));
    }

    [Fact]
    public void Calculation_materials_exclude_other()
    {
        Assert.Contains("Other", ShieldingOptions.Materials);
        Assert.DoesNotContain("Other", ShieldingOptions.CalculationMaterials);
        Assert.Equal(new[] { "Primary", "Secondary" }, ShieldingOptions.BarrierTypes);
    }

    [Theory]
    [InlineData(Modalities.XRayRoom, true)]
    [InlineData(Modalities.FluoroRoom, true)]
    [InlineData(Modalities.MRI, false)]
    [InlineData(Modalities.Ultrasound, false)]
    public void Radiographic_modalities(string modality, bool expected) =>
        Assert.Equal(expected, ShieldingOptions.IsRadiographic(modality));

    [Fact]
    public void Every_workload_distribution_except_other_has_table_4_7_data()
    {
        foreach (var d in ShieldingOptions.WorkloadDistributions.Where(d => d != "Other"))
            Assert.True(NcrpTable47.Get(d) is not null, d);
    }
}

[Collection("Shielding constants")]   // reloads the constants: never beside ArcherCalculatorTests, which fills a fit in memory
public class ShieldingConstantsServiceTests
{
    [Fact]
    public void A_template_file_is_written_with_table_4_6_preshielding()
    {
        ShieldingConstantsService.Reload();
        Assert.True(File.Exists(ShieldingConstantsService.FilePath));
        Assert.Equal(0.85, ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldTable, "Lead"));
        Assert.Equal(72.0, ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldTable, "Concrete"));
        Assert.Equal(0.3, ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldCrossTable, "Lead"));
        Assert.Equal(30.0, ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldCrossTable, "Concrete"));
        Assert.Equal(7.0, ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldTable, "Steel"));   // D138 (was null)
        Assert.Null(ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldTable, "Wood"));
        Assert.Null(ShieldingConstantsService.PreshieldingFor(null, "Lead"));
    }

    [Fact]
    public void Preshielding_options_start_with_none_and_end_with_custom()
    {
        var options = ShieldingConstantsService.PreshieldingOptions;
        Assert.Equal(ShieldingConstantsService.PreshieldNone, options.First());
        Assert.Equal(ShieldingConstantsService.PreshieldCustom, options.Last());
        Assert.Contains(ShieldingConstantsService.PreshieldTable, options);
    }

    [Fact]
    public void Every_distribution_and_material_has_an_entry_to_fill_in()
    {
        foreach (var name in ShieldingOptions.WorkloadDistributions.Where(d => d != "Other"))
        {
            var d = ShieldingConstantsService.Distribution(name);
            Assert.NotNull(d);
            foreach (var m in ShieldingOptions.CalculationMaterials)
            {
                Assert.NotNull(ShieldingConstantsService.Parameters(name, true, m));
                Assert.NotNull(ShieldingConstantsService.Parameters(name, false, m));
            }
        }

        Assert.Null(ShieldingConstantsService.Distribution("No such distribution"));
    }

    [Fact]
    public void Archer_parameters_are_complete_only_with_alpha_beta_and_gamma()
    {
        Assert.False(new ArcherParameters().IsComplete);
        Assert.True(new ArcherParameters { Alpha = 2.5, Beta = 15.28, Gamma = 0.7557 }.IsComplete);
        Assert.True(new ArcherParameters { Alpha = 0.006, Beta = -0.0017, Gamma = 1.48 }.IsComplete); // β may be negative
        Assert.False(new ArcherParameters { Alpha = 2.5, Beta = 15.28 }.IsComplete);
    }
}

public class UiScaleServiceTests
{
    [Theory]
    [InlineData(2560, 1440, 1.0)]
    [InlineData(1920, 1080, 0.75)]
    [InlineData(3840, 2160, 1.5)]
    [InlineData(2560, 1600, 1.0)]  // 16:10 — width limits the scale
    [InlineData(1280, 720, 0.6)]   // clamped to the minimum
    [InlineData(10240, 5760, 2.5)] // clamped to the maximum
    public void Scale_fits_the_reference_canvas_and_is_clamped(double w, double h, double expected) =>
        Assert.Equal(expected, UiScaleService.ComputeScale(new Size(w, h)), 6);

    [Fact]
    public void Environment_override_wins()
    {
        Environment.SetEnvironmentVariable("OLYMPUS_UI_SCALE", "1.25");
        try
        {
            Assert.Equal(1.25, UiScaleService.ComputeScale(new Size(1920, 1080)), 6);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OLYMPUS_UI_SCALE", null);
        }
    }

    [Theory]
    [InlineData("abc", false)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("1.25", true)]
    public void Environment_scale_only_counts_as_an_override_when_it_is_usable(string value, bool overrides)
    {
        Environment.SetEnvironmentVariable("OLYMPUS_UI_SCALE", value);
        try
        {
            Assert.Equal(overrides, UiScaleService.EnvironmentOverridesScale);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OLYMPUS_UI_SCALE", null);
        }
    }

    [Fact]
    public void Update_without_screen_records_a_description()
    {
        try
        {
            var scale = UiScaleService.Update(null, new Size(1920, 1080));
            Assert.Equal(0.75, scale, 6);
            Assert.Equal(0.75, UiScaleService.CurrentScale, 6);
            Assert.Contains("1920x1080", UiScaleService.LastDetection);
        }
        finally
        {
            UiScaleService.Update(null, new Size(2560, 1440));
        }
    }
}

public class ExportNamingTests
{
    [Fact]
    public void Default_file_names_follow_site_unit_kind_revision_date()
    {
        var site = new Sites { Name = "Prov Test" };
        var unit = new Units { Make = "Siemens", Model = "Mobilette Elara", Modality = Modalities.XRayRoom };
        var date = DateTime.Now.ToString("yyyy-MM-dd");

        var floorplan = ExportService.DefaultFileName(site, unit, "Floorplan", 2, ".png");
        var design = ExportService.DefaultFileName(site, unit, "Shielding Design", null, ".pdf");
        if (date != DateTime.Now.ToString("yyyy-MM-dd")) return;   // the run crossed midnight between the reads

        Assert.Equal($"Prov Test_Siemens Mobilette Elara_Floorplan_Rev 2_{date}.png", floorplan);
        Assert.Equal($"Prov Test_Siemens Mobilette Elara_Shielding Design_Rev 1_{date}.pdf", design);
    }

    [Fact]
    public void Unsafe_characters_and_missing_names_are_handled()
    {
        var name = ExportService.DefaultFileName(new Sites { Name = "A/B: C" }, new Units { Modality = "CT" }, "Floorplan", 3, ".png");
        Assert.StartsWith("A_B_ C_CT_Floorplan_Rev 3_", name);
        Assert.Equal("Unit", ExportService.UnitLabel(new Units()));
    }
}
