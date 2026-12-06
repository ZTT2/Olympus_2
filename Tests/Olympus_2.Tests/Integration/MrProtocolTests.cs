using System.Globalization;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>MR clinical protocols as scans on each make's console cards (the MR scans decision).</summary>
public class MrProtocolTests
{
    private static Units AddUnit(Sites site, string make, string serial)
    {
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.MRI, Make = make, Model = "M", SerialNumber = serial, Room = "1", Department = "Radiology"
        });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    private static MrScan Scan(params (string Key, string? Value)[] values) => new(values.ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase));

    private static MrScanEditor Editor(string layout, MrScan scan, string? tesla = null) => new(scan, MrCards.For(layout), () => tesla, () => { });

    /// <summary>Runs <paramref name="test"/> with a point as the decimal mark (the shown numbers).</summary>
    private static void InEnglish(Action test)
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try { test(); }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    // ------------------------------------------------------------------ the catalogue and the layouts

    [Fact]
    public void Every_card_value_is_in_the_catalogue_and_each_make_shows_only_its_own_values()
    {
        foreach (var name in MrCards.Layouts)
        {
            var layout = MrCards.For(name);
            Assert.All(layout.Keys, k => Assert.True(MrParameters.Has(k), $"{name}: {k}"));
            Assert.All(layout.Keys, k => Assert.True(MrParameters.Get(k).Vendor is null || MrParameters.Get(k).Vendor == name, $"{name} shows {k}"));
            // A console name is given only for a choice the catalogue has.
            foreach (var entry in layout.Entries.Values.Where(e => e.Names is not null))
                Assert.All(entry.Names!.Keys, c => Assert.Contains(c, MrParameters.Get(entry.Key).Choices!));
        }

        Assert.Equal(new[] { "Routine", "Contrast", "Resolution", "Geometry", "System", "Physio", "Inline", "Sequence", "Diff." },
            MrCards.For(MrCards.Siemens).Cards.Select(c => c.Name));
        Assert.DoesNotContain("fatSatMode", MrCards.For(MrCards.Plain).Keys);                       // Siemens only
        Assert.Equal(MrCards.Ge, MrCards.LayoutFor("GE Healthcare"));
        Assert.Equal(MrCards.Plain, MrCards.LayoutFor("Canon"));
    }

    [Fact]
    public void Values_hide_and_show_as_the_console_does()
    {
        var editor = Editor(MrCards.Siemens, Scan(("family", MrParameters.Tse)));
        var ti = editor.Editors["ti"];
        Assert.False(ti.IsShown);                                                                  // no inversion pulse
        Assert.True(editor.Editors["restoreMagn"].IsShown);                                       // a TSE
        editor.Editors["prep"].SelectedOption = "Slice-sel. IR";
        Assert.True(ti.IsShown);
        Assert.True(editor.Editors["freezeSuppressed"].IsShown);
        Assert.False(editor.Editors["fatSatMode"].IsShown);
        editor.Editors["fatSup"].SelectedOption = "Fat sat.";
        Assert.True(editor.Editors["fatSatMode"].IsShown);
        Assert.False(editor.Editors["pauseAfterMeas"].IsShown);
        editor.Editors["measurements"].Text = "3";
        Assert.True(editor.Editors["pauseAfterMeas"].IsShown);

        // A diffusion scan gets its own card.
        Assert.DoesNotContain(editor.VisibleCards, c => c.Name == "Diff.");
        editor.Editors["family"].SelectedOption = "ep2d_diff";
        Assert.Contains(editor.VisibleCards, c => c.Name == "Diff.");
        Assert.False(editor.Editors["restoreMagn"].IsShown);
        Assert.Equal(MrParameters.EpiDiffusion, editor.ToScan()["family"]);                         // stored by its plain name
    }

    [Fact]
    public void Each_make_shows_the_values_in_its_own_units_and_they_are_stored_once() => InEnglish(() =>
    {
        // GE: receive bandwidth in ±kHz from the pixel bandwidth; it needs the base resolution first.
        var ge = Editor(MrCards.Ge, Scan(("bwPixel", "125"), ("fovRead", "240"), ("fovPhase", "75")));
        var bw = ge.Editors["bwPixel"];
        Assert.True(bw.IsLocked);
        ge.Editors["baseRes"].Text = "256";
        Assert.Equal(("16", false), (bw.Text, bw.IsLocked));
        Assert.Equal(("24", "0.75"), (ge.Editors["fovRead"].Text, ge.Editors["fovPhase"].Text));   // FOV in cm, phase FOV as a fraction
        bw.Text = "20";
        Assert.Equal("156.25", ge.ToScan()["bwPixel"]);
        ge.Editors["phaseRes"].Text = "192";                                                       // phase matrix
        Assert.Equal("75", ge.ToScan()["phaseRes"]);

        // Siemens: distance factor in % of the slice thickness; Philips: water-fat shift in pixels at the field strength.
        var siemens = Editor(MrCards.Siemens, Scan(("sliceThickness", "5"), ("gap", "1")));
        Assert.Equal("20", siemens.Editors["gap"].Text);
        siemens.Editors["gap"].Text = "10";
        Assert.Equal("0.5", siemens.ToScan()["gap"]);
        var philips = Editor(MrCards.Philips, Scan(("bwPixel", "144.76")), tesla: "1.5");
        Assert.Equal("1.5", philips.Editors["bwPixel"].Text);
        Assert.True(Editor(MrCards.Philips, Scan(("bwPixel", "144.76"))).Editors["bwPixel"].IsLocked);   // no field strength
        Assert.Equal("SPIR", Editor(MrCards.Philips, Scan(("fatSup", MrParameters.FatSat))).Editors["fatSup"].SelectedOption);
    });

    [Fact]
    public void A_value_not_typed_again_is_saved_as_stored_and_another_makes_values_are_kept()
    {
        var stored = Scan(("tr", "3450.0"), ("bwPixel", "130.2083"), ("baseRes", "384"), ("fatSatMode", "Strong"), ("refLines", "24"));
        var philips = Editor(MrCards.Philips, stored, tesla: "3");
        philips.Editors["te"].Text = "38";
        var saved = philips.ToScan();
        Assert.Equal(("3450.0", "130.2083", "Strong", "24", "38"), (saved["tr"], saved["bwPixel"], saved["fatSatMode"], saved["refLines"], saved["te"]));
    }

    [Fact]
    public void The_header_estimates_the_scan_time_and_shows_the_voxel() => InEnglish(() =>
    {
        // 2D TSE: 256 x 75 % = 192 lines, turbo factor 16 → 12 shots × TR 3.45 s × 2 averages = 82.8 s.
        var editor = Editor(MrCards.Siemens, Scan(("family", MrParameters.Tse), ("tr", "3450"), ("baseRes", "256"), ("phaseRes", "75"), ("etl", "16"),
            ("averages", "2"), ("fovRead", "200"), ("sliceThickness", "3")));
        Assert.Equal("TA ≈ 1:23 · Voxel 0.78 × 1.04 × 3.0 mm · tse", editor.HeaderText);
        editor.Editors["ta"].Text = "3:29";
        Assert.Equal("209", editor.ToScan()["ta"]);
        Assert.StartsWith("TA 3:29 ·", editor.HeaderText);                                         // the console's own time wins
        editor.Editors["ta"].Text = "3 min";
        Assert.NotNull(editor.Validate());
    });

    [Fact]
    public void A_value_whose_unit_needs_another_says_so_instead_of_failing() => InEnglish(() =>
    {
        var ge = Editor(MrCards.Ge, Scan(("baseRes", "256"), ("bwPixel", "125")));
        var bw = ge.Editors["bwPixel"];
        ge.Editors["baseRes"].Text = "";
        Assert.Equal((true, null), (bw.IsLocked, bw.Text));
        bw.Text = "20";                                                                            // no base resolution to convert with
        Assert.NotNull(bw.Error);
        Assert.Equal("125", ge.ToScan()["bwPixel"]);
        Assert.NotNull(ge.Validate());
    });

    [Fact]
    public void A_mistake_in_a_value_that_hides_no_longer_stops_saving() => InEnglish(() =>
    {
        var editor = Editor(MrCards.Siemens, Scan(("family", MrParameters.Tse), ("prep", MrParameters.SliceIr), ("ti", "2500")));
        var ti = editor.Editors["ti"];
        ti.Text = "abc";
        Assert.True(editor.HasMistakes);
        editor.Editors["prep"].SelectedOption = ConsoleParamEditor.NotSet;
        Assert.Equal((false, null), (ti.IsShown, ti.Error));
        Assert.Null(editor.Validate());
        Assert.Equal("2500", editor.ToScan()["ti"]);
    });

    [Fact]
    public void A_value_shown_in_a_unit_of_another_keeps_what_the_console_shows_when_that_one_changes() => InEnglish(() =>
    {
        // GE keeps ±kHz when the matrix changes.
        var ge = Editor(MrCards.Ge, Scan(("baseRes", "256"), ("bwPixel", "125")));
        ge.Editors["baseRes"].Text = "512";
        Assert.Equal(("16", "62.5"), (ge.Editors["bwPixel"].Text, ge.ToScan()["bwPixel"]));

        // Siemens keeps the distance factor when the slice thickness changes.
        var siemens = Editor(MrCards.Siemens, Scan(("sliceThickness", "5"), ("gap", "1")));
        siemens.Editors["sliceThickness"].Text = "4";
        Assert.Equal(("20", "0.8"), (siemens.Editors["gap"].Text, siemens.ToScan()["gap"]));

        // Philips keeps the voxel size when the FoV changes: the matrix follows, and the phase matrix after it.
        var philips = Editor(MrCards.Philips, Scan(("fovRead", "240"), ("baseRes", "240"), ("phaseRes", "80")));
        Assert.Equal(("1", "1.25"), (philips.Editors["baseRes"].Text, philips.Editors["phaseRes"].Text));
        philips.Editors["fovRead"].Text = "300";
        Assert.Equal(("300", "80"), (philips.ToScan()["baseRes"], philips.ToScan()["phaseRes"]));
        Assert.Equal(("1", "1.25"), (philips.Editors["baseRes"].Text, philips.Editors["phaseRes"].Text));
        philips.Editors["baseRes"].Text = "0.9";
        Assert.Equal("333", philips.ToScan()["baseRes"]);                                          // a matrix is a whole number
    });

    [Fact]
    public void A_3d_scan_repeats_for_its_partitions_but_an_mprage_does_not()
    {
        // VIBE: 192 lines × 80 slices × 50 % slice resolution = 40 partitions × TR 4 ms = 30.7 s.
        var vibe = MrScans.Time(Scan(("family", MrParameters.Vibe), ("tr", "4"), ("baseRes", "256"), ("phaseRes", "75"), ("slices", "80"), ("sliceRes", "50")))!.Value;
        Assert.Equal(30.72, vibe.Seconds, 3);
        // MPRAGE: TR is one inversion shot holding all partitions: 256 lines × 2.3 s.
        var mprage = MrScans.Time(Scan(("family", MrParameters.Mprage), ("tr", "2300"), ("baseRes", "256"), ("slices", "176")))!.Value;
        Assert.Equal(588.8, mprage.Seconds, 3);
    }

    [Fact]
    public void A_list_being_taken_down_does_not_clear_the_choice_card_or_tab()
    {
        var editor = Editor(MrCards.Siemens, Scan(("family", MrParameters.Tse), ("fatSup", MrParameters.FatSat)));
        var fat = editor.Editors["fatSup"];
        var shown = fat.SelectedOption;
        fat.SelectedOption = null!;
        Assert.Equal((shown, MrParameters.FatSat), (fat.SelectedOption, editor.ToScan()["fatSup"]));
        var card = editor.VisibleCards[2];
        editor.SelectedCard = card;
        card.SelectedTab = card.Tabs[1];
        editor.SelectedCard = null;
        card.SelectedTab = null;
        Assert.Equal((card, card.Tabs[1]), (editor.SelectedCard, card.SelectedTab));
    }

    [Fact]
    public void Each_console_uses_its_own_words_in_the_header_and_for_fat_suppression() => InEnglish(() =>
    {
        var values = Scan(("parallel", "Image (SENSE)"), ("accel", "2"));
        Assert.Contains("ASSET 2", Editor(MrCards.Ge, values).HeaderText);
        Assert.Contains("SENSE 2", Editor(MrCards.Philips, values).HeaderText);
        Assert.Contains("GRAPPA 2", Editor(MrCards.Siemens, Scan(("parallel", "k-space (GRAPPA)"), ("accel", "2"))).HeaderText);
        Assert.Equal("ASPIR", Editor(MrCards.Ge, Scan(("fatSup", "SPAIR"))).Editors["fatSup"].SelectedOption);
        Assert.DoesNotContain("partialFourier", MrCards.For(MrCards.Ge).Keys);                    // GE uses fractional NEX
        Assert.Equal("7/8", Editor(MrCards.Ge, Scan(("partialFourier", "7/8"))).ToScan()["partialFourier"]);   // kept, not shown
    });

    // ------------------------------------------------------------------ protocols before scans

    [Fact]
    public void An_old_row_keeps_what_isnt_a_number_in_the_notes()
    {
        var scan = MrScans.FromSequence(new Dictionary<string, string?> { ["fov"] = "24x18", ["bandwidth"] = "wide", ["time"] = "3:30" });
        Assert.Equal(("FOV 24x18 cm; Bandwidth wide kHz", "210"), (scan["notes"], scan["ta"]));
        Assert.Equal("Time long", MrScans.FromSequence(new Dictionary<string, string?> { ["time"] = "long" })["notes"]);
    }

    [Fact]
    public void An_old_sequence_row_reads_as_a_scan_in_physical_units()
    {
        var scan = MrScans.FromSequence(new Dictionary<string, string?>
        {
            ["plane"] = "Ax", ["name"] = "T2 FLAIR", ["type"] = "IR-FSE", ["tr"] = "9000", ["ti"] = "2500", ["fov"] = "24", ["matrix"] = "256x192",
            ["nex"] = "1", ["bandwidth"] = "31.25", ["time"] = "3.5", ["gap"] = "1"
        });
        Assert.Equal(("Ax T2 FLAIR", "Transversal", MrParameters.Tse, MrParameters.SliceIr), (scan["label"], scan["orientation"], scan["family"], scan["prep"]));
        Assert.Equal(("240", "256", "75", "1", "244.141", "210"), (scan["fovRead"], scan["baseRes"], scan["phaseRes"], scan["averages"], scan["bwPixel"], scan["ta"]));
        Assert.Equal("Bandwidth ±15 kHz", MrScans.FromSequence(new Dictionary<string, string?> { ["bandwidth"] = "15" })["notes"]);   // no matrix to convert with
    }

    [AvaloniaFact]
    public void Old_mr_protocols_are_converted_to_scans_and_a_copy_still_follows_its_library()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var mr1 = AddUnit(site, "Siemens", "MR-1");
        var mr2 = AddUnit(site, "Philips", "MR-2");
        int Insert(int? unit, int? library, string? series)
        {
            using var connection = Db.Open();
            using var transaction = Db.BeginWrite(connection);
            var id = (int)Db.Insert(transaction, """
                                         INSERT INTO ClinicalProtocols (SiteID, UnitID, LibraryProtocolID, Kind, Name, BodyRegion, PatientGroup, Status,
                                             ValuesJson, SeriesJson, CreatedDate, ModifiedDate)
                                         VALUES ($s, $u, $l, 'MR', 'Brain', 'Head', 'Adult', 'Active', '{"coil":"Head 20"}', $ser, $now, $now)
                                         """, ("$s", site.SiteID!.Value), ("$u", unit), ("$l", library), ("$ser", series), ("$now", DateTime.UtcNow));
            transaction.Commit();
            return id;
        }

        var libraryId = Insert(null, null, """[{"plane":"Sag","name":"T1","type":"SE","tr":"500","time":"2"},{"plane":"Ax","name":"T2","type":"FSE","tr":"5000"}]""");
        var own = Insert(mr1.id!.Value, libraryId, """[{"plane":"Sag","name":"T1","type":"SE","tr":"450"}]""");
        var follows = Insert(mr2.id!.Value, libraryId, null);

        Assert.Equal(2, ClinicalProtocols.ConvertOldMr());
        Assert.Equal(0, ClinicalProtocols.ConvertOldMr());
        var library = ClinicalProtocols.Find(libraryId)!;
        Assert.Equal(new[] { "Sag T1", "Ax T2" }, MrScans.Read(library).Select(s => s.Title));
        Assert.Equal(2.0, library.TotalScanMinutes());                                             // the T2 has no time and no matrix to estimate one
        Assert.Equal("450", MrScans.Read(ClinicalProtocols.Find(own)!).Single()["tr"]);

        var other = ClinicalProtocols.Find(follows)!;
        var editor = new ClinicalProtocolEditorViewModel(_ => { }, mr2, other.SiteId, other.Kind, other, null, inline: true);
        Assert.Equal((MrCards.Philips, 2), (editor.MrLayout, editor.MrScanList.Count));
        editor.MrLayout = MrCards.Ge;                                                             // only a view
        editor.SaveCommand.Execute(null);
        Assert.Null(editor.ValidationMessage);
        Assert.False(ClinicalProtocols.Find(follows)!.DiffersFromLibrary);
    }

    [AvaloniaFact]
    public void A_new_protocol_starts_with_a_localizer_and_the_units_field_strength_and_pasted_rows_become_scans()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var mr = AddUnit(site, "Siemens", "MR-1");
        var editor = new ClinicalProtocolEditorViewModel(_ => { }, mr, site.SiteID!.Value, ClinicalProtocolKind.Mr, null, null);
        Assert.Equal((MrCards.Siemens, "1. localizer"), (editor.MrLayout, editor.MrScanList.Single().TabText));
        Assert.Equal(2, editor.PasteRows("Ax\tT2 FSE\tFSE\t5200\t100\r\nSag\tT1\tSE\t500\t12\r\n"));
        Assert.Equal(3, editor.MrScanList.Count);
        Assert.Equal(("5200", MrParameters.Tse), (editor.MrScanList[1].ToScan()["tr"], editor.MrScanList[1].ToScan()["family"]));
        editor.MrScanList[2].Editors["tr"].Text = "abc";
        editor.Name = "Brain";
        editor.BodyRegion = "Head";
        editor.SaveCommand.Execute(null);
        Assert.Equal("Scan 3. Sag T1: TR: abc is not a number.", editor.ValidationMessage);
        Assert.Same(editor.MrScanList[2], editor.SelectedMrScan);
        editor.ValidationMessage = null;
        editor.MrLayout = MrCards.Ge;                                                             // "abc" would be lost with the cards
        Assert.Equal((MrCards.Siemens, "abc"), (editor.MrLayout, editor.MrScanList[2].Editors["tr"].Text));
        Assert.NotNull(editor.ValidationMessage);
        editor.MrScanList[2].Editors["tr"].Text = "500";
        editor.SaveCommand.Execute(null);
        Assert.Null(editor.ValidationMessage);
        var saved = MrScans.Read(ClinicalProtocols.Find(editor.SavedId)!);
        Assert.Equal(new[] { "localizer", "Ax T2 FSE", "Sag T1" }, saved.Select(s => s.Title));
    }
}
