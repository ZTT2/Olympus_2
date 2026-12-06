using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>CT and MR clinical protocols: the site library, unit copies and their own values, review, the dose check and the Protocols tab.</summary>
public class ClinicalProtocolTests
{
    private static readonly DateTime Today = new(2026, 12, 6);

    private static Units AddUnit(Sites site, string modality, string make, string serial)
    {
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = modality, Make = make, Model = "M", SerialNumber = serial, Room = "1", Department = "Radiology"
        });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    private static (Sites Site, Units Ct1, Units Ct2, Units Mr) Site(TestDatabase db)
    {
        var (site, _) = db.AddSiteAndUnit();
        return (site, AddUnit(site, Modalities.CT, "Siemens", "CT-1"), AddUnit(site, Modalities.CT, "GE Healthcare", "CT-2"), AddUnit(site, Modalities.MRI, "Siemens", "MR-1"));
    }

    private static ClinicalProtocolDraft Ct(string name, string region = "Head", params (string Key, string? Value)[] values) =>
        new(ClinicalProtocolKind.Ct, name, region, "Adult", ClinicalProtocolStatus.Active, null,
            values.ToDictionary(v => v.Key, v => v.Value), new[] { new Dictionary<string, string?> { ["name"] = "Axial 5 mm", ["slice"] = "5" } }, null);

    // ------------------------------------------------------------------ model

    [Fact]
    public void A_copy_follows_the_library_until_it_sets_a_value_and_can_follow_it_again()
    {
        using var db = TestDatabase.Create();
        var (site, ct1, ct2, _) = Site(db);
        var libraryId = ClinicalProtocols.AddToLibrary(site.SiteID!.Value, Ct("Routine Head", "Head", ("kvp", "120"), ("ctdivol", "55")));

        Assert.Equal(2, ClinicalProtocols.UseOnUnits(libraryId, new[] { ct1.id!.Value, ct2.id!.Value, ct1.id!.Value }));
        Assert.Equal(0, ClinicalProtocols.UseOnUnits(libraryId, new[] { ct1.id!.Value }));        // already there
        var copy = Assert.Single(ClinicalProtocols.GetForUnit(ct1.id!.Value));
        Assert.True(copy.IsCopy);
        Assert.False(copy.DiffersFromLibrary);
        Assert.Equal("120", copy["kvp"]);

        // A value set on the unit is kept as its own; the library changing doesn't change it, but its other values follow.
        ClinicalProtocols.Update(copy.Id, ClinicalProtocolDraft.From(copy) with
        {
            Name = "Renamed here", Values = new Dictionary<string, string?> { ["kvp"] = "100", ["ctdivol"] = "55" }
        });
        copy = ClinicalProtocols.Find(copy.Id)!;
        Assert.Equal("Routine Head", copy.Name);                                                    // a copy keeps the library's name
        Assert.Equal(new[] { "kvp" }, copy.OwnKeys.ToArray());
        var library = ClinicalProtocols.Find(libraryId)!;
        ClinicalProtocols.Update(libraryId, ClinicalProtocolDraft.From(library) with { Values = new Dictionary<string, string?> { ["kvp"] = "120", ["ctdivol"] = "50" } });
        copy = ClinicalProtocols.Find(copy.Id)!;
        Assert.Equal(("100", "50"), (copy["kvp"], copy["ctdivol"]));

        ClinicalProtocols.FollowLibrary(copy.Id);
        copy = ClinicalProtocols.Find(copy.Id)!;
        Assert.False(copy.DiffersFromLibrary);
        Assert.Equal("120", copy["kvp"]);
        Assert.Contains(ClinicalProtocols.History(copy.Id), e => e.Field == "Values.kvp" && e.OldValue == "100" && e.NewValue == "120");
    }

    [Fact]
    public void A_unit_protocol_moves_to_the_library_and_deleting_the_library_protocol_takes_the_copies()
    {
        using var db = TestDatabase.Create();
        var (site, ct1, ct2, mr) = Site(db);
        var own = ClinicalProtocols.AddToUnit(ct1.id!.Value, Ct("Sinus", "Head", ("kvp", "100")));
        var libraryId = ClinicalProtocols.MoveToLibrary(own);
        Assert.True(ClinicalProtocols.Find(own)!.IsCopy);
        Assert.Equal("100", ClinicalProtocols.Find(own)!["kvp"]);
        Assert.Throws<InvalidOperationException>(() => ClinicalProtocols.MoveToLibrary(own));
        Assert.Throws<InvalidOperationException>(() => ClinicalProtocols.UseOnUnits(libraryId, new[] { mr.id!.Value }));   // not a CT

        ClinicalProtocols.UseOnUnits(libraryId, new[] { ct2.id!.Value });
        Assert.Equal(2, ClinicalProtocols.CopyCount(libraryId));
        ClinicalProtocols.Delete(libraryId);
        Assert.Empty(ClinicalProtocols.GetForUnit(ct1.id!.Value));
        Assert.Empty(ClinicalProtocols.GetForUnit(ct2.id!.Value));
        Assert.Empty(ClinicalProtocols.GetLibrary(site.SiteID!.Value, ClinicalProtocolKind.Ct));
        Assert.Contains(ClinicalProtocols.History(own), e => e.Action == AuditTrail.Deleted);
    }

    [Fact]
    public void Copying_from_another_unit_makes_drafts_and_skips_names_it_has()
    {
        using var db = TestDatabase.Create();
        var (site, ct1, ct2, _) = Site(db);
        var libraryId = ClinicalProtocols.AddToLibrary(site.SiteID!.Value, Ct("Routine Head", "Head", ("kvp", "120")));
        ClinicalProtocols.UseOnUnits(libraryId, new[] { ct1.id!.Value });
        var copy = ClinicalProtocols.GetForUnit(ct1.id!.Value).Single();
        ClinicalProtocols.Update(copy.Id, ClinicalProtocolDraft.From(copy) with { Values = new Dictionary<string, string?> { ["kvp"] = "100" } });
        ClinicalProtocols.AddToUnit(ct1.id!.Value, Ct("Chest", "Chest"));
        ClinicalProtocols.AddToUnit(ct2.id!.Value, Ct("Chest", "Chest"));

        Assert.Equal(1, ClinicalProtocols.CopyFrom(ct1.id!.Value, ct2.id!.Value, ClinicalProtocolKind.Ct));
        var made = ClinicalProtocols.GetForUnit(ct2.id!.Value).Single(p => p.Name == "Routine Head");
        Assert.Equal((libraryId, ClinicalProtocolStatus.Draft, "100"), (made.LibraryId!.Value, made.Status, made["kvp"]));   // same library protocol, same own value
        Assert.Throws<ArgumentException>(() => ClinicalProtocols.CopyFrom(ct1.id!.Value, ct1.id!.Value, ClinicalProtocolKind.Ct));
    }

    [Fact]
    public void A_unit_moved_to_another_site_keeps_its_protocols_off_the_old_library()
    {
        using var db = TestDatabase.Create();
        var (site, ct1, _, _) = Site(db);
        var (other, _) = db.AddSiteAndUnit("Other Hospital", "SN-2");
        var libraryId = ClinicalProtocols.AddToLibrary(site.SiteID!.Value, Ct("Routine Head", "Head", ("kvp", "120")));
        ClinicalProtocols.UseOnUnits(libraryId, new[] { ct1.id!.Value });

        ct1.SiteID = other.SiteID;
        Assert.True(EquipmentManager.EditUnit(ct1));
        var moved = Assert.Single(ClinicalProtocols.GetForUnit(ct1.id!.Value));
        Assert.Equal((ClinicalProtocolScope.UnitOnly, other.SiteID!.Value, "120", 1), (moved.Scope, moved.SiteId, moved["kvp"], moved.Series.Count));
        ClinicalProtocols.Delete(libraryId);                                                      // the old library going takes nothing of the moved unit
        Assert.Single(ClinicalProtocols.GetForUnit(ct1.id!.Value));
        var otherLibrary = ClinicalProtocols.AddToLibrary(site.SiteID!.Value, Ct("Chest", "Chest"));
        Assert.Throws<InvalidOperationException>(() => ClinicalProtocols.UseOnUnits(otherLibrary, new[] { ct1.id!.Value }));   // not its site now
    }

    [Fact]
    public void Editing_a_copy_while_its_library_protocol_is_retired_keeps_the_copys_own_status()
    {
        using var db = TestDatabase.Create();
        var (site, ct1, _, _) = Site(db);
        var libraryId = ClinicalProtocols.AddToLibrary(site.SiteID!.Value, Ct("Routine Head"));
        ClinicalProtocols.UseOnUnits(libraryId, new[] { ct1.id!.Value });
        var library = ClinicalProtocols.Find(libraryId)!;
        ClinicalProtocols.Update(libraryId, ClinicalProtocolDraft.From(library) with { Status = ClinicalProtocolStatus.Retired });
        var copy = ClinicalProtocols.GetForUnit(ct1.id!.Value).Single();
        Assert.True(copy.IsRetired);
        ClinicalProtocols.Update(copy.Id, ClinicalProtocolDraft.From(copy) with { Notes = "Checked" });
        ClinicalProtocols.Update(libraryId, ClinicalProtocolDraft.From(library) with { Status = ClinicalProtocolStatus.Active });
        Assert.Equal(ClinicalProtocolStatus.Active, ClinicalProtocols.Find(copy.Id)!.Status);
    }

    [Fact]
    public void Review_is_due_after_twelve_months_and_marking_it_reviewed_records_who()
    {
        using var db = TestDatabase.Create();
        var (_, ct1, _, _) = Site(db);
        var id = ClinicalProtocols.AddToUnit(ct1.id!.Value, Ct("Routine Head"));
        Assert.True(ClinicalProtocols.Find(id)!.IsReviewDue(Today));                              // never reviewed
        ClinicalProtocols.MarkReviewed(id, Today.AddMonths(-11));
        Assert.False(ClinicalProtocols.Find(id)!.IsReviewDue(Today));
        Assert.True(ClinicalProtocols.Find(id)!.IsReviewDue(Today.AddMonths(1)));
        Assert.Contains(ClinicalProtocols.History(id), e => e.Field == "ReviewedDate");
        var draft = ClinicalProtocols.Find(id)! with { Status = ClinicalProtocolStatus.Draft, ReviewedDate = null };
        Assert.False(draft.IsReviewDue(Today));                                                   // only active protocols fall due
    }

    [Fact]
    public void The_dose_check_uses_the_acr_values_when_mapped_and_else_the_practice_level()
    {
        ClinicalProtocol P(string? acr, params (string, string?)[] values) => new(1, 1, 1, null, ClinicalProtocolKind.Ct, "P", "Head", "Adult",
            ClinicalProtocolStatus.Active, acr, values.ToDictionary(v => v.Item1, v => v.Item2), Array.Empty<IReadOnlyDictionary<string, string?>>(), null, null, null, DateTime.MinValue);

        Assert.Equal(CtdiStatus.AboveReference, P(null, ("ctdivol", "60"), ("level", "50")).DoseCheck().Status);
        Assert.Equal(CtdiStatus.BelowReference, P(null, ("ctdivol", "40"), ("level", "50")).DoseCheck().Status);
        Assert.Equal(CtdiStatus.NotEntered, P(null, ("ctdivol", "40")).DoseCheck().Status);
        var acr = CtProtocols.All.First();
        var check = P(acr.Key, ("ctdivol", "1")).DoseCheck();
        Assert.True(check.IsAcr);
        Assert.Equal(CtdiStatus.BelowReference, check.Status);
    }

    [Fact]
    public void A_ct_unit_shows_its_own_makes_console_words()
    {
        Assert.Equal(("Siemens", "GE", "Canon", "Philips", null), (ClinicalProtocolFields.CtVendor("SIEMENS Healthineers"), ClinicalProtocolFields.CtVendor("GE Healthcare"),
            ClinicalProtocolFields.CtVendor("Toshiba"), ClinicalProtocolFields.CtVendor("Philips"), ClinicalProtocolFields.CtVendor("Neusoft")));
        var siemens = ClinicalProtocolFields.CtFor("Siemens");
        Assert.Contains(siemens, f => f.Key == "refMas");
        Assert.DoesNotContain(siemens, f => f.Key == "noiseIndex");
        Assert.Equal("CARE Dose4D", siemens.Single(f => f.Key == "tcm").Choices![0]);
        var ge = ClinicalProtocolFields.CtFor("GE");
        Assert.Equal("mA (fixed)", ge.Single(f => f.Key == "ma").Label);
        Assert.Contains(ge, f => f.Key == "noiseIndex");
        Assert.Contains(ge, f => f.Key == "scanMode");                                            // helical/axial for every make
        Assert.Equal(ClinicalProtocolFields.Ct.Count, ClinicalProtocolFields.CtFor(null).Count);  // a library protocol shows everything
    }

    [AvaloniaFact]
    public void The_editor_keeps_another_makes_values_it_does_not_show()
    {
        using var db = TestDatabase.Create();
        var (_, ct1, _, _) = Site(db);
        var id = ClinicalProtocols.AddToUnit(ct1.id!.Value, Ct("Routine Head", "Head", ("noiseIndex", "12"), ("refMas", "300")));
        var p = ClinicalProtocols.Find(id)!;
        var editor = new ClinicalProtocolEditorViewModel(_ => { }, ct1, p.SiteId, p.Kind, p, null, inline: true);
        Assert.DoesNotContain(editor.Fields, f => f.Field.Key == "noiseIndex");                  // a Siemens unit
        editor.Fields.Single(f => f.Field.Key == "refMas").Value = "250";
        editor.SaveCommand.Execute(null);
        Assert.Null(editor.ValidationMessage);
        p = ClinicalProtocols.Find(id)!;
        Assert.Equal(("12", "250"), (p["noiseIndex"], p["refMas"]));
    }

    [AvaloniaFact]
    public void Pasted_spreadsheet_rows_fill_the_sequence_table()
    {
        using var db = TestDatabase.Create();
        var (site, _, _, mr) = Site(db);
        var editor = new ClinicalProtocolEditorViewModel(_ => { }, mr, site.SiteID!.Value, ClinicalProtocolKind.Mr, null, null);
        Assert.Equal(2, editor.PasteRows("Ax\tT2 FSE\tFSE\t5200\t100\r\nSag\tT1\tSE\t500\t12\r\n"));
        Assert.Equal(2, editor.Rows.Count);                                                       // the empty first row is replaced
        Assert.Equal("5200", editor.Rows[0].ToValues()["tr"]);
        editor.Rows[1].Cells.Single(c => c.Column.Key == "tr").Value = "abc";
        editor.Name = "Brain";
        editor.BodyRegion = "Head";
        editor.SaveCommand.Execute(null);
        Assert.Equal("Sequence 2: TR (ms) is not a number.", editor.ValidationMessage);
    }

    // ------------------------------------------------------------------ the fitted table and the figure

    [Fact]
    public void A_weighted_row_always_fits_its_width()
    {
        var widths = WeightedRow.Widths(new[] { 2.0, 1, 1 }, 412, 4);
        Assert.Equal(404, widths.Sum(), 6);
        Assert.Equal(202, widths[0], 6);
        Assert.Equal(widths[1], widths[2]);
        Assert.Empty(WeightedRow.Widths(Array.Empty<double>(), 100, 4));
        Assert.All(WeightedRow.Widths(new[] { 1.0, 1 }, 2, 4), w => Assert.Equal(0, w));           // never negative
    }

    [Fact]
    public void The_mr_sequence_table_weights_give_the_name_the_most_room()
    {
        var cells = ClinicalProtocolFields.MrSequences.Select(c => new SeriesCellEditor(c, null)).ToList();
        Assert.Equal("name", cells.MaxBy(c => c.Weight)!.Column.Key);
        Assert.All(cells, c => Assert.InRange(c.Weight, 1, 2.4));
    }

    [Theory]
    [InlineData("Legs", "Lower extremity")]
    [InlineData("arms", "Upper extremity")]
    [InlineData("Thorax", "Chest")]
    [InlineData("Head", "Head")]
    [InlineData("Pelvis", "Pelvis")]
    public void The_figure_maps_region_names_to_its_regions(string name, string expected) => Assert.Equal(expected, BodyRegionMap.Canonical(name));

    [Fact]
    public void Every_protocol_region_is_on_the_figure() =>
        Assert.All(ClinicalProtocolFields.BodyRegions, r => Assert.Contains(r, BodyRegionMap.Regions));

    // ------------------------------------------------------------------ the Protocols tab

    [AvaloniaFact]
    public void The_scope_switch_filters_the_tree_to_the_unit_the_library_or_the_site()
    {
        using var db = TestDatabase.Create();
        var (site, ct1, ct2, _) = Site(db);
        var head = ClinicalProtocols.AddToLibrary(site.SiteID!.Value, Ct("Routine Head"));
        ClinicalProtocols.AddToLibrary(site.SiteID!.Value, Ct("Routine Chest", "Chest"));
        ClinicalProtocols.UseOnUnits(head, new[] { ct1.id!.Value });
        ClinicalProtocols.AddToUnit(ct2.id!.Value, Ct("Sinus"));

        var tab = new UnitProtocolsViewModel(new DialogManager(), readOnly: false, (_, _, _) => { }, () => Today);
        tab.Load(ct1);
        Assert.True(tab.IsAvailable);
        Assert.Equal(1, tab.ProtocolCount);                                                       // this unit: its copy only
        var region = Assert.Single(tab.Tree);
        Assert.Equal("Head", region.Title);
        Assert.Equal("Routine Head", Assert.Single(region.Children).Row!.Name);

        tab.IsLibraryScope = true;
        Assert.Equal(2, tab.ProtocolCount);
        Assert.Equal(new[] { "Head", "Chest" }, tab.Tree.Select(n => n.Title).ToArray());

        tab.IsSiteScope = true;
        Assert.Equal("Site library", tab.Tree[0].Title);
        Assert.Single(tab.Tree, n => n.Title.EndsWith("(this unit)", StringComparison.Ordinal));
        Assert.Equal(3, tab.Tree.Count);                                                          // the library and the two CT units

        // The figure filters the library to a region and its list picks a protocol.
        tab.IsLibraryScope = true;
        Assert.Equal(1, tab.RegionCounts["Chest"]);
        tab.Region = "Chest";
        Assert.Equal("Chest", Assert.Single(tab.Tree).Title);
        tab.PickCommand.Execute(Assert.Single(tab.MapItems, i => i.Region == "Chest").Tag);
        Assert.Equal("Routine Chest", tab.Selected!.Name);
        Assert.True(tab.CanUseHere);
        tab.UseHereCommand.Execute(null);
        tab.ClearRegionCommand.Execute(null);
        tab.IsUnitScope = true;
        Assert.Equal(2, tab.ProtocolCount);
        Assert.Equal("Routine Chest", tab.Selected?.Name);                                        // the copy stays selected
    }

    [AvaloniaFact]
    public void The_edit_pane_hides_the_figure_and_a_read_only_tab_offers_no_editing()
    {
        using var db = TestDatabase.Create();
        var (_, ct1, _, _) = Site(db);
        var id = ClinicalProtocols.AddToUnit(ct1.id!.Value, Ct("Routine Head"));
        var tab = new UnitProtocolsViewModel(new DialogManager(), readOnly: false, (_, _, _) => { }, () => Today);
        tab.Load(ct1);
        tab.PickCommand.Execute(tab.MapItems.Single().Tag);
        Assert.Equal(id, tab.Selected!.Protocol.Id);
        Assert.True(tab.ShowFigure);
        tab.EditProtocolCommand.Execute(null);
        Assert.True(tab.IsEditing);
        Assert.False(tab.ShowFigure);
        Assert.NotNull(tab.InlineEditor);
        Assert.Equal(1, tab.ReviewDueCount);                                                      // never reviewed

        var client = new UnitProtocolsViewModel(new DialogManager(), readOnly: true, (_, _, _) => { }, () => Today);
        client.Load(ct1);
        client.PickCommand.Execute(client.MapItems.Single().Tag);
        Assert.Null(client.InlineEditor);
        Assert.False(client.CanChange);

        // Retired from the pane while Show retired is off: the pane shows the new status, not the old row.
        var editor = tab.InlineEditor!;
        editor.Status = ClinicalProtocolStatus.Retired;
        editor.SaveCommand.Execute(null);
        Assert.Equal(ClinicalProtocolStatus.Retired, tab.Selected?.Protocol.Status);
    }

    [AvaloniaFact]
    public void A_unit_that_keeps_no_protocols_has_no_tab()
    {
        using var db = TestDatabase.Create();
        var (_, xray) = db.AddSiteAndUnit();
        var tab = new UnitProtocolsViewModel(new DialogManager(), readOnly: false, (_, _, _) => { }, () => Today);
        tab.Load(xray);
        Assert.False(tab.IsAvailable);
    }
}
