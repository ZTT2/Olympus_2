using Olympus_2.Models;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>The CT protocol editor on each make's console cards: what shows and hides, recon jobs, contrast and pause rows.</summary>
public class CtConsoleCardsTests
{
    private static CtScanEditor Editor(string layout, params (string Key, string? Value)[] values) =>
        Editor(layout, values, Array.Empty<IReadOnlyDictionary<string, string?>>());

    private static CtScanEditor Editor(string layout, (string Key, string? Value)[] values, IReadOnlyList<IReadOnlyDictionary<string, string?>> recons) =>
        new(new CtScan(values.ToDictionary(v => v.Key, v => v.Value), recons), CtCards.For(layout), CtCards.ReconFor(layout), () => { });

    private static string[] Cards(ConsoleForm form) => form.VisibleCards.Select(c => c.Name).ToArray();

    [Fact]
    public void Each_make_lists_its_own_cards_and_only_its_own_dose_fields()
    {
        var siemens = Editor(CtCards.Siemens, ("scanMode", CtParameters.Helical));
        Assert.Equal(new[] { "Routine", "Scan", CtCards.ReconCard }, Cards(siemens));
        Assert.True(siemens.Editors.ContainsKey("refMas"));
        Assert.False(siemens.Editors.ContainsKey("noiseIndex"));
        Assert.Equal("Spiral", siemens.TypeText);                                                  // the console's word for helical

        var ge = Editor(CtCards.Ge, ("scanMode", CtParameters.Helical));
        Assert.True(ge.Editors.ContainsKey("noiseIndex"));
        Assert.False(ge.Editors.ContainsKey("refMas"));
        Assert.Contains("Dose", Cards(ge));
    }

    [Fact]
    public void Values_show_and_hide_with_the_range_type_as_the_console_does()
    {
        var scan = Editor(CtCards.Siemens, ("scanMode", CtParameters.Helical));
        Assert.True(scan.Editors["pitch"].IsShown);
        Assert.False(scan.Editors["feed"].IsShown);
        Assert.False(scan.Editors["topogramLength"].IsShown);

        scan.TypeField.SelectedOption = "Sequence";
        Assert.Equal(CtParameters.Axial, scan.Value("scanMode"));
        Assert.False(scan.Editors["pitch"].IsShown);
        Assert.True(scan.Editors["feed"].IsShown);

        scan.TypeField.SelectedOption = "Topogram";
        Assert.True(scan.Editors["topogramLength"].IsShown);
        Assert.False(scan.Editors["pitch"].IsShown);
        Assert.DoesNotContain(CtCards.ReconCard, Cards(scan));                                     // its one blank job does not keep the card
        scan.ReconJobs[0].Editors["name"].Text = "Lung";
        Assert.Contains(CtCards.ReconCard, Cards(scan));                                           // a job with values stays in sight, to remove or keep

        scan.TypeField.SelectedOption = "CARE Bolus";
        Assert.Contains("Trigger", Cards(scan));
        Assert.True(scan.Editors["triggerThreshold"].IsShown);
    }

    [Fact]
    public void A_contrast_row_shows_the_injection_and_no_technique()
    {
        var row = Editor(CtCards.Siemens, ("scanMode", CtParameters.Contrast), ("cmVolume", "80"), ("cmFlow", "4"));
        Assert.False(row.IsExposure);
        Assert.Equal(new[] { "Routine" }, Cards(row));                                             // Siemens shows the injection on Routine
        Assert.Equal(new[] { "Contrast" }, Cards(Editor(CtCards.Ge, ("scanMode", CtParameters.Contrast))));
        Assert.True(row.Editors["cmVolume"].IsShown);
        Assert.False(row.Editors["kvp"].IsShown);
        Assert.False(row.Editors["salineVolume"].IsShown);                                         // only with saline on
        row.Editors["saline"].IsOn = true;
        Assert.True(row.Editors["salineVolume"].IsShown);
        Assert.Empty(row.ReconJobs);

        var line = CtScans.ScanLine(row.ToScan(), 0);
        Assert.Contains("Contrast", line);
        Assert.Contains("80 ml", line);
        Assert.False(row.ToScan().IsScan);
        Assert.False(Editor(CtCards.Siemens, ("scanMode", CtParameters.Pause)).ToScan().IsScan);
    }

    [Fact]
    public void A_new_exposure_starts_with_one_recon_job_and_add_copies_the_open_one()
    {
        var scan = Editor(CtCards.Siemens, ("scanMode", CtParameters.Helical));
        var first = Assert.Single(scan.ReconJobs);
        first.Editors["name"].Text = "Lung";
        first.Editors["kernel"].Text = "Br60";
        scan.AddRecon();
        Assert.Equal(2, scan.ReconJobs.Count);
        Assert.Same(scan.ReconJobs[1], scan.SelectedRecon);
        Assert.Equal(("2. Lung", "Br60"), (scan.SelectedRecon!.JobText, scan.SelectedRecon.Value("kernel")));
        scan.RemoveRecon();
        Assert.Single(scan.ReconJobs);
        Assert.Equal("1. Lung", scan.ReconJobs[0].JobText);
    }

    [Fact]
    public void Siemens_shows_the_recon_FoV_in_mm_and_stores_it_in_cm()
    {
        var recon = new Dictionary<string, string?> { ["name"] = "Head", ["dfov"] = "25" };
        var siemens = Editor(CtCards.Siemens, new[] { ("scanMode", (string?)CtParameters.Helical) }, new[] { recon });
        var job = siemens.ReconJobs[0];
        Assert.Equal("250", job.Editors["dfov"].Text);
        job.Editors["dfov"].Text = "220";
        Assert.Equal("22", job.Value("dfov"));

        var ge = Editor(CtCards.Ge, new[] { ("scanMode", (string?)CtParameters.Helical) }, new[] { recon });
        Assert.Equal("25", ge.ReconJobs[0].Editors["dfov"].Text);                                  // GE shows DFOV in cm
    }

    [Fact]
    public void A_value_not_retyped_is_saved_as_it_was_stored()
    {
        // A copy saved without a change must still match its library protocol: shown-and-back must not round anything.
        var recon = new Dictionary<string, string?> { ["name"] = "Head", ["dfov"] = "24.37" };
        var scan = Editor(CtCards.Siemens, new[] { ("scanMode", (string?)CtParameters.Helical), ("pitch", "0.55"), ("refMas", "312") }, new[] { recon });
        var saved = scan.ToScan();
        Assert.Equal(("0.55", "312"), (saved.Values["pitch"], saved.Values["refMas"]));
        Assert.Equal("24.37", saved.Recons[0]["dfov"]);
    }

    [Fact]
    public void An_old_protocols_ref_mAs_shows_with_no_dose_modulation_set()
    {
        var scan = Editor(CtCards.Siemens, ("scanMode", CtParameters.Helical), ("refMas", "250"));
        Assert.True(scan.Editors["refMas"].IsShown);
        scan.Editors["tcm"].SelectedOption = "Off";
        Assert.False(scan.Editors["refMas"].IsShown);
    }

    [Fact]
    public void A_scan_turned_into_a_contrast_row_loses_its_recon_card_and_dose_check()
    {
        var scan = Editor(CtCards.Siemens, ("scanMode", CtParameters.Helical), ("ctdivol", "30"));
        Assert.Contains(CtCards.ReconCard, Cards(scan));                                           // its empty first job
        scan.TypeField.SelectedOption = "Contrast";
        Assert.DoesNotContain(CtCards.ReconCard, Cards(scan));                                     // an empty job does not keep it
        Assert.False(scan.ToScan().IsScan);                                                         // so its CTDIvol is not checked or summed
        Assert.Equal("30", scan.ToScan().Values["ctdivol"]);                                        // but kept, should it go back to a scan
    }

    [Fact]
    public void The_Siemens_scan_card_is_laid_out_as_syngo_lays_it_out()
    {
        var scan = Editor(CtCards.Siemens, ("scanMode", CtParameters.Helical), ("tcm", "CARE Dose4D"), ("refMas", "370"), ("kvp", "100"));
        scan.Open("Scan", null);
        var tab = scan.SelectedCard!.SelectedTab!;
        Assert.Equal(new[] { "refMas", "effectiveMas", "tcm", "careKv", "kvp" }, tab.Left.Take(5).Select(e => e.Key).ToArray());   // dose, top left
        Assert.Equal(new[] { "sliceWidth", "collimation", "pitch" }, tab.Right.Take(3).Select(e => e.Key).ToArray());                // slice, top right
        Assert.Contains(tab.Right, e => e.Key == "scanStart");

        // CARE Dose4D is the console's tick box: unticked hides the quality reference mAs.
        var care = scan.Editors["tcm"];
        Assert.True(care.IsToggle);
        Assert.False(care.IsChoice);
        Assert.True(care.IsOn);
        care.IsOn = false;
        Assert.Equal("Off", scan.Value("tcm"));
        Assert.False(scan.Editors["refMas"].IsShown);
        care.IsOn = true;
        Assert.Equal("CARE Dose4D", scan.Value("tcm"));
        Assert.True(scan.Editors["refMas"].IsShown);
        Assert.Equal("370", scan.ToScan().Values["refMas"]);

        // Not set, or another make's modulation, shows ticked (as the ref. mAs shows) and is kept as it is.
        Assert.True(Editor(CtCards.Siemens, ("scanMode", CtParameters.Helical)).Editors["tcm"].IsOn);
        var fromGe = Editor(CtCards.Siemens, ("scanMode", CtParameters.Helical), ("tcm", "Smart mA"));
        Assert.True(fromGe.Editors["tcm"].IsOn);
        Assert.Equal("Smart mA", fromGe.ToScan().Values["tcm"]);
        Assert.False(Editor(CtCards.Canon, ("scanMode", CtParameters.Helical)).Editors.ContainsKey("api"));   // syngo's own
    }

    [Fact]
    public void The_header_reads_like_the_consoles()
    {
        var scan = Editor(CtCards.Siemens, ("scanMode", CtParameters.Axial), ("effectiveMas", "190"), ("kvp", "130"), ("scanTime", "38.7"), ("sliceWidth", "6"));
        Assert.Equal($"190 mAs   130 kV   {38.7.ToString(System.Globalization.CultureInfo.CurrentCulture)} s   6 mm", scan.HeaderText);
        Assert.False(Editor(CtCards.Siemens, ("scanMode", CtParameters.Pause)).HasHeader);
    }

    [Fact]
    public void Every_new_key_survives_the_saved_row_check()
    {
        foreach (var key in new[] { "cmVolume", "cmFlow", "saline", "triggerThreshold", "monitoringDelay", "careKv", "pauseTime", "comments" })
            Assert.Contains(key, CtScans.RowKeys);
        foreach (var key in new[] { "centerX", "mirroring", "extendedScale", "imageOrder" })
            Assert.Contains(key, CtScans.RowKeys);
    }

    [Theory]
    [InlineData("Siemens Healthineers", CtCards.Siemens)]
    [InlineData("GE Healthcare", CtCards.Ge)]
    [InlineData("Philips", CtCards.Philips)]
    [InlineData("Canon Medical", CtCards.Canon)]
    [InlineData("Neusoft", CtCards.Plain)]
    public void A_unit_opens_on_its_own_makes_cards(string make, string layout) => Assert.Equal(layout, CtCards.LayoutFor(make));
}
