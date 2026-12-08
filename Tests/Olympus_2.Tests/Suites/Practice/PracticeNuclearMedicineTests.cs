using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Data;

namespace Olympus_2.Tests.Suites.Practice;

public class PracticeNuclearMedicineTests
{
    private const string Folder = "nm";
    private const string GammaSuite = "nm-gamma-camera.olympus-suite.json";

    [Fact]
    public void The_gamma_camera_suite_validates_with_no_error()
    {
        var errors = PracticeHarness.ValidationErrors(Folder, GammaSuite, Modalities.NMGammaCamera);
        Assert.True(errors.Length == 0, errors);
    }

    [Fact]
    public void The_gamma_camera_template_reads_and_has_no_problem_against_the_suite()
    {
        var problems = PracticeHarness.TemplateProblems(Folder, "nm-gamma-camera.olympus-template.json", GammaSuite, Modalities.NMGammaCamera);
        Assert.True(problems.Length == 0, problems);
    }

    public static TheoryData<string> CaseIds => PracticeHarness.CaseIds(Folder);

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_replays_to_the_excel_results(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var problems = PracticeHarness.Compare(run);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void The_pet_suite_validates_with_no_error()
    {
        var errors = PracticeHarness.ValidationErrors(Folder, "nm-pet.olympus-suite.json", Modalities.NMPET);
        Assert.True(errors.Length == 0, errors);
    }

    [Fact]
    public void The_pet_template_reads_and_has_no_problem_against_the_suite()
    {
        var problems = PracticeHarness.TemplateProblems(Folder, "nm-pet.olympus-template.json", "nm-pet.olympus-suite.json", Modalities.NMPET);
        Assert.True(problems.Length == 0, problems);
    }

    [Fact]
    public void A_gamma_camera_report_renders_the_sections_its_tests_give()
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, "nm-gc-01"));
        var (_, pages) = PracticeHarness.Render(Folder, "nm-gamma-camera.olympus-template.json", Modalities.NMGammaCamera, run);
        var text = string.Join("\n", pages);

        Assert.Contains("Gamma Camera", pages[0]);
        Assert.Contains("Physics", pages[0]);
        Assert.Contains("Evaluation", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "Intrinsic Uniformity & Artifact Evaluation", "System Uniformity & Artifact Evaluation", "Intrinsic Spatial Resolution",
                     "Extrinsic Spatial Resolution", "Sensitivity", "Energy Resolution", "Count Rate Performance", "Video Display",
                     "System Performance for SPECT Systems", "System Interlocks", "Dose Calibrator & Counting Systems", "Technologist QC Evaluation",
                     "Annual Performance Test Descriptions" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("Spectrum, rising edge", text);      // the 16-point spectrum is for Siemens and Philips cameras only
        Assert.DoesNotContain("Copper Plates", text);              // this report has no copper series: its test is not performed
        Assert.Contains("Video Display - Left", text);
        Assert.Contains("Video Display - Right", text);            // this workbook has a second monitor, so both displays print
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }

    private static ResolvedSuite ResolveFor(string make, string model)
    {
        var unit = new Dictionary<string, UnitAttributeValue>
        {
            ["make"] = new("Make", FormulaValue.Of(make)), ["brand"] = new("Brand", FormulaValue.Of(MakeNames.Brand(make))), ["model"] = new("Model", FormulaValue.Of(model)),
        };
        return SuiteResolver.Resolve(PracticeHarness.ReadSuite(Folder, GammaSuite), make, model, unit);
    }

    private static string Shape(ResolvedSuite suite) => string.Join("|", suite.TestList.Select(t => t.Id)) + "#"
        + string.Join("|", suite.Pages.Select(p => p.Id + ":" + string.Join(",", p.Tables.SelectMany(t => t.Columns.Select(c => c.Id + "/" + c.Label + "/" + c.Formula)))
        + ";" + string.Join(",", p.Cells.Select(c => c.Id + "/" + c.Formula))));

    [Theory]
    [InlineData("GE HealthCare", "GE", "Infinia Hawkeye 4")]
    [InlineData("GE HealthCare", "GE", "MyoSPECT")]
    [InlineData("GE HealthCare", "GE", "Discovery NM 750b")]
    [InlineData("Spectrum Dynamics Medical", "Spectrum Dynamics", "D-SPECT")]
    public void A_makes_current_and_short_names_get_the_same_layer(string full, string shortName, string model) =>
        Assert.Equal(Shape(ResolveFor(shortName, model)), Shape(ResolveFor(full, model)));

    private static System.Text.Json.JsonElement WithMake(string caseId, string make)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(PracticeHarness.Case(Folder, caseId).GetRawText())!;
        node["make"] = make;
        return System.Text.Json.JsonDocument.Parse(node.ToJsonString()).RootElement.Clone();
    }

    [Fact]
    public void A_d_spect_unit_made_by_Spectrum_Dynamics_Medical_replays_to_the_excel_results()
    {
        var run = PracticeHarness.Evaluate(Folder, WithMake("nm-gc-08", "Spectrum Dynamics Medical"));
        Assert.True(run.Results.ContainsKey("dsUniformity"));
        Assert.Empty(PracticeHarness.Compare(run));
        Assert.False(PracticeHarness.Evaluate(Folder, WithMake("nm-gc-01", "GE HealthCare")).Results.ContainsKey("dsUniformity"));
    }

    [Fact]
    public void A_ge_healthcare_unit_replays_to_the_excel_results_with_the_ge_columns()
    {
        var run = PracticeHarness.Evaluate(Folder, WithMake("nm-gc-02", "GE HealthCare"));
        Assert.Empty(PracticeHarness.Compare(run));
        Assert.NotEqual(Shape(ResolveFor("GE HealthCare", "NM/CT 850")), Shape(ResolveFor("Siemens Healthineers", "Symbia Intevo")));
        Assert.False(run.Results.ContainsKey("dsUniformity"));
        Assert.True(run.Results.ContainsKey("intrinsicUniformity"));
    }

    [Fact]
    public void A_session_with_no_answers_is_incomplete_and_nothing_defaults_to_pass()
    {
        using var doc = System.Text.Json.JsonDocument.Parse("{\"case\":\"blank\",\"suite\":\"" + GammaSuite + "\",\"make\":\"GE HealthCare\",\"model\":\"Infinia Hawkeye 4\",\"expected\":{}}");
        var run = PracticeHarness.Evaluate(Folder, doc.RootElement.Clone());
        Assert.NotEmpty(run.Results);
        Assert.DoesNotContain(run.Results.Values, r => r.Evaluation.Status == TestStatus.Pass && !r.NotApplicable);
    }

    [Fact]
    public void A_calculated_cell_whose_input_is_not_entered_prints_blank_and_other_errors_print_their_code()
    {
        var empty = new CellSlot { Error = FormulaError.EmptyTableCell("Acquisition", "Count rate", 1, 0, 1) };
        Assert.Equal(string.Empty, Olympus_2.Services.Reporting.ReportPageData.CellText(empty, PageColumn.Calculated, 1, null));
        var other = new CellSlot { Error = new FormulaError("E310", "This unit has no value", 0, 1) };
        Assert.Equal("E310", Olympus_2.Services.Reporting.ReportPageData.CellText(other, PageColumn.Calculated, 1, null));
    }

    private static (string[] pages, string body) RenderGamma(string caseId)
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, caseId));
        var (_, pages) = PracticeHarness.Render(Folder, "nm-gamma-camera.olympus-template.json", Modalities.NMGammaCamera, run);
        return (pages.ToArray(), string.Join("\n", pages.Skip(2)));
    }

    [Fact]
    public void A_siemens_report_prints_the_energy_spectrum_and_only_the_sections_it_performed()
    {
        var (pages, body) = RenderGamma("nm-gc-09");
        Assert.Contains("Gamma Camera", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "Intrinsic Uniformity & Artifact Evaluation", "System Uniformity & Artifact Evaluation", "Energy Resolution",
                     "Spectrum, rising edge", "Spectrum, falling edge", "Count Rate Performance", "Annual Performance Test Descriptions" })
            Assert.Contains(heading, body);
        // the summary page lists every test, so the hidden sections are told by what only their tables carry
        foreach (var hidden in new[] { "SMPTE Steps", "Reconstruction Techniques", "Checklist Item", "Well Counter", "Test Frequency", "Copper Plates", "Extrinsic Spatial Resolution",
                     "Head Alignment Verification" })
            Assert.DoesNotContain(hidden, body);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }

    [Fact]
    public void A_2025_ge_report_prints_the_copper_series_and_the_air_sensitivity_and_no_interlocks()
    {
        var (pages, body) = RenderGamma("nm-gc-03");
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "Copper Plates", "Count Rate vs. Copper Attenuation".ToUpperInvariant(), "10 cm in Air", "Video Display", "System Performance for SPECT Systems",
                     "Technologist QC Evaluation" })
            Assert.Contains(heading, body, StringComparison.OrdinalIgnoreCase);
        foreach (var hidden in new[] { "System Interlocks", "Spectrum, rising edge", "Video Display - Right" })
            Assert.DoesNotContain(hidden, body);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }

    [Fact]
    public void A_cardiac_czt_report_prints_the_module_pages_and_none_of_the_planar_ones()
    {
        var (pages, body) = RenderGamma("nm-gc-06");
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "System Uniformity & Artifact Evaluation", "Energy Resolution", "Count Rate Performance", "Sensitivity", "System Performance for SPECT Systems",
                     "System Interlocks", "Technologist QC Evaluation" })
            Assert.Contains(heading, body);
        foreach (var hidden in new[] { "Intrinsic Uniformity & Artifact Evaluation", "Intrinsic Spatial Resolution", "Extrinsic Spatial Resolution", "Head Alignment Verification",
                     "Spectrum, rising edge", "Copper Plates" })
            Assert.DoesNotContain(hidden, body);
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }

    [Fact]
    public void A_pet_report_renders_the_sections_its_tests_give()
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, "nm-pet-01"));
        var (_, pages) = PracticeHarness.Render(Folder, "nm-pet.olympus-template.json", Modalities.NMPET, run);
        var text = string.Join("\n", pages);

        Assert.Contains("PET Physics", pages[0]);
        Assert.Contains("TEST RESULTS SUMMARY", pages[1]);
        foreach (var heading in new[] { "Spatial Resolution", "Image Quality Phantom", "Accuracy of SUV Measurement", "Processing Monitor", "Camera Interlocks & Safety Evaluation" })
            Assert.Contains(heading, text);
        Assert.DoesNotContain("Accuracy of CT Number", string.Join("\n", pages.Skip(2)));    // not performed on this report: only the summary lists it
        Assert.Contains("Medical Physicist Credentials", pages[^1]);
    }

    [Fact]
    public void The_uniformity_results_print_a_metric_per_row_and_a_detector_per_column()
    {
        var run = PracticeHarness.Evaluate(Folder, PracticeHarness.Case(Folder, "nm-gc-01"));
        var (_, pages) = PracticeHarness.Render(Folder, "nm-gamma-camera.olympus-template.json", Modalities.NMGammaCamera, run);
        var text = string.Join("\n", pages);
        var uniformity = text[text.IndexOf("Intrinsic Uniformity & Artifact Evaluation", StringComparison.Ordinal)..];
        uniformity = uniformity[..uniformity.IndexOf("Pass criteria", StringComparison.Ordinal)];
        Assert.True(uniformity.IndexOf("Detector 1", StringComparison.Ordinal) < uniformity.IndexOf("Integral", StringComparison.Ordinal), uniformity);
    }
}
