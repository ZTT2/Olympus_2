using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Shielding page's designs table: one row per shielding design, which keeps its verifications (for the Verification column and the summary).</summary>
public class ShieldingDesignTreeTests
{
    /// <summary>One unit with "Design one" (two verifications) and "Design two" (none), selected on a new page.</summary>
    private static (ShieldingViewModel Page, int UnitId, int One, int Two) Open(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        var one = ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unitId, Name = "Design one", Revision = 1 });
        var two = ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unitId, Name = "Design two", Revision = 1 });
        ShieldingVerificationManager.Save(new ShieldingVerification { DesignId = one, UnitId = unitId, Date = new DateTime(2026, 3, 1), Notes = "First" });
        ShieldingVerificationManager.Save(new ShieldingVerification { DesignId = one, UnitId = unitId, Date = new DateTime(2026, 9, 1), Notes = "Second" });

        var page = new ShieldingViewModel();
        GroupedRows.Select(page.Source, page.SiteGroups, _ => true);
        GroupedRows.Select(page.SourceUnit, page.UnitGroups, u => u.id == unitId);
        return (page, unitId, one, two);
    }

    private static ShieldingDocumentRow Row(ShieldingViewModel page, string design) => page.DesignRows.Single(r => r.Design.Name == design);

    [AvaloniaFact]
    public void Each_design_is_a_row_with_its_verifications_under_it()
    {
        using var db = TestDatabase.Create();
        var (page, _, _, _) = Open(db);

        Assert.Equal(page.DesignList.Select(d => d.Name), page.DesignRows.Select(r => r.Label));   // designs on top, same order
        Assert.All(page.DesignRows, r => Assert.False(r.IsVerification));

        var one = Row(page, "Design one");
        Assert.Equal(2, one.Children.Count);
        Assert.All(one.Children, c =>
        {
            Assert.True(c.IsVerification);
            Assert.Same(one.Design, c.Design);
            Assert.StartsWith("Verification · ", c.Label);
            Assert.Null(c.Revision);
            Assert.NotNull(c.Status);
            Assert.NotNull(c.Result);
        });
        Assert.Equal(new[] { "Second", "First" }, one.Children.Select(c => c.Verification!.Notes));   // newest survey first
        Assert.NotNull(one.Revision);
        Assert.Null(one.Result);
        Assert.Empty(Row(page, "Design two").Children);
    }

    [AvaloniaFact]
    public void Selecting_a_design_lists_its_verifications_in_the_summary_and_the_table_shows_one_row_per_design()
    {
        using var db = TestDatabase.Create();
        var (page, _, _, _) = Open(db);
        Assert.Equal(new[] { "Design", "Rev", "Status", "Verification", "Modified" }, Enumerable.Range(0, page.SourceDesign.Columns.Count).Select(i => page.SourceDesign.Columns[i].Header?.ToString()));
        Assert.Equal(2, page.SourceDesign.Rows.Count);   // verifications are not rows of the designs table

        page.SourceDesign.RowSelection!.SelectedIndex = new IndexPath(page.DesignRows.IndexOf(Row(page, "Design one")));
        Assert.True(page.DesignSelected);
        Assert.Equal("Design one", page.DesignName);
        Assert.Equal(2, page.VerificationList.Count);
        Assert.Null(page.SelectedVerification);

        // Choosing a verification in the summary leaves the design selected.
        var first = page.VerificationList.Single(v => v.Verification.Notes == "First");
        page.SelectedVerification = first;
        Assert.Same(Row(page, "Design one"), page.SourceDesign.RowSelection.SelectedItem);

        page.SourceDesign.RowSelection.SelectedIndex = new IndexPath(page.DesignRows.IndexOf(Row(page, "Design two")));
        Assert.Equal("Design two", page.DesignName);
        Assert.Empty(page.VerificationList);
        Assert.Null(page.SelectedVerification);
    }

    [AvaloniaFact]
    public void A_new_or_deleted_verification_updates_the_rows_and_keeps_the_selection()
    {
        using var db = TestDatabase.Create();
        var (page, unitId, one, two) = Open(db);
        var index = page.DesignRows.IndexOf(Row(page, "Design one"));
        page.SourceDesign.RowSelection!.SelectedIndex = new IndexPath(index);
        Assert.Equal(2, Row(page, "Design one").Children.Count);

        var saved = new ShieldingVerification { DesignId = one, UnitId = unitId, Date = new DateTime(2026, 10, 1), Notes = "Third" };
        ShieldingVerificationManager.Save(saved);
        var added = saved.Id!.Value;
        page.RefreshVerifications(one, added);

        Assert.Equal(3, Row(page, "Design one").Children.Count);                        // the Verification column follows
        Assert.Equal(3, page.VerificationList.Count);
        Assert.Equal("Design one", page.DesignName);                                     // still on the design
        Assert.Same(Row(page, "Design one"), page.SourceDesign.RowSelection.SelectedItem);
        Assert.Equal(added, page.SelectedVerification?.Verification.Id);

        // Delete another verification: the summary's selection stays on the new one.
        var firstId = page.VerificationList.Single(v => v.Verification.Notes == "First").Verification.Id!.Value;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        ShieldingVerificationManager.Delete(firstId);
        page.RefreshVerifications(one);

        Assert.Equal(new[] { "Third", "Second" }, Row(page, "Design one").Children.Select(c => c.Verification!.Notes));
        Assert.Equal(added, page.SelectedVerification?.Verification.Id);
        Assert.Same(Row(page, "Design one"), page.SourceDesign.RowSelection.SelectedItem);
        Assert.Equal("Design one", page.DesignName);
        Assert.Empty(Row(page, "Design two").Children);
        Assert.Equal(2, page.DesignRows.Count);
        _ = two;
    }

    [AvaloniaFact]
    public void Designs_are_still_listed_when_their_verifications_cannot_be_read()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var design = ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Design one", Revision = 1 });
        ShieldingVerificationManager.Save(new ShieldingVerification { DesignId = design, UnitId = unit.id!.Value });
        db.RenameTable("ShieldingVerifications", "ShieldingVerifications_x");

        var page = new ShieldingViewModel();
        GroupedRows.Select(page.Source, page.SiteGroups, _ => true);
        GroupedRows.Select(page.SourceUnit, page.UnitGroups, u => u.id == unit.id);

        var row = Assert.Single(page.DesignRows);
        Assert.Equal("Design one", row.Label);
        Assert.Empty(row.Children);
        Assert.Empty(ShieldingVerificationManager.GetForDesigns(new int?[] { design, null }));
        db.RenameTable("ShieldingVerifications_x", "ShieldingVerifications");
        Assert.Single(ShieldingVerificationManager.GetForDesigns(new int?[] { design, null })[design]);
    }
}
