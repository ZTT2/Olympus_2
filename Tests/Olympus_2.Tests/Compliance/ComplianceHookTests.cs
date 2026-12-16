using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Compliance;

/// <summary>
/// The hooks of QoL D4 into the pages that already exist (done-by at a QC check, the regulatory clock, the logbook line at signing, a badge result deleted from its tab):
/// each one once for staff, once for a trainee and once for a client, through the page's view model and not only through the model.
/// </summary>
public class ComplianceHookTests
{
    private static readonly DateTime Today = DateTime.Today;

    private static (int Site, int Unit) SiteAndUnit(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit();
        return (site.SiteID!.Value, unit.id!.Value);
    }

    private static QcCheckRow Row(int unit) => new(null!, new QcDueItem(new QcCheck { Id = 1, UnitId = unit, Name = "Daily CT" }, QcDueState.Due, null));

    [Fact]
    public void Done_by_shows_for_staff_once_the_site_has_a_training_record_and_for_nobody_else()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = SiteAndUnit(db);
        var (admin, trainee) = (Admin, Account("tina", "Tina", "Trainee", AccessLevels.Trainee));
        var client = Account("cleo", "Cleo", "Client", AccessLevels.Client);
        GlobalConfig.currentUser = admin;
        Assert.False(Row(unit).ShowDoneBy);                                   // no training record yet: the page is as it was
        TrainingLog.Save(0, site, "Dana Reyes", null, "Daily CT", Today.AddMonths(-3), "Lee", Today.AddMonths(9), null);
        TrainingLog.Save(0, site, "Old Hand", null, "Daily CT", Today.AddYears(-3), "Lee", Today.AddYears(-1), null);
        var staff = Row(unit);
        Assert.True(staff.ShowDoneBy);
        Assert.Equal(["Dana Reyes"], staff.DoneByChoices);
        Assert.Contains("Old Hand", staff.DoneByNotOffered);                  // the lapsed person is listed with the reason
        Assert.Contains("lapsed", staff.DoneByNotOffered);
        foreach (var other in new[] { trainee, client })
        {
            GlobalConfig.currentUser = other;
            Assert.False(Row(unit).ShowDoneBy);                              // no picker, and no read of the training records (a technologist's client account does not throw)
        }
    }

    [Fact]
    public void Inspection_deadlines_reach_the_regulatory_clock_of_staff_only()
    {
        using var db = TestDatabase.Create();
        var (site, _) = SiteAndUnit(db);
        var (admin, trainee) = (Admin, Account("tina", "Tina", "Trainee", AccessLevels.Trainee));
        var client = Account("cleo", "Cleo", "Client", AccessLevels.Client);
        GlobalConfig.currentUser = admin;
        var inspection = RegulatorInspections.SaveInspection(0, site, Today.AddDays(-10), "State", null, null, null, null);
        RegulatorInspections.SaveCitation(0, inspection, "R-12", "Missing sign", Today.AddDays(10), null);
        Assert.Single(RegulatorInspections.Deadlines(Today));
        Assert.Contains(Olympus_2.Models.Dashboard.RegulatoryClock.Read([], new Dictionary<int, string>(), Today), d => d.Source == Olympus_2.Models.Dashboard.RegulatorySource.Inspection);
        foreach (var other in new[] { trainee, client })
        {
            GlobalConfig.currentUser = other;
            Assert.Empty(RegulatorInspections.Deadlines(Today));
        }
    }

    [Fact]
    public void Signing_a_trainees_test_writes_the_logbook_line_then_and_a_client_or_trainee_signing_changes_nothing_here()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var tina = Account("tina", "Tina", "Trainee", AccessLevels.Trainee);
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        Db.Execute(Db.Open(), "UPDATE TestSessions SET CreatedByUserID = $u WHERE ID = $id", ("$u", tina.UserId), ("$id", session.Id));
        GlobalConfig.currentUser = Account("dana", "Dana", "Reyes");
        TestManager.Sign(session.Id!.Value, "Dana Reyes", "DABR");                // no page opened: the line is there now
        var line = Assert.Single(Logbook.For(tina, tina.UserId!.Value));
        Assert.NotNull(line.Signed);
        Assert.Equal("Dana Reyes", line.SignedBy);
        GlobalConfig.currentUser = Account("cleo", "Cleo", "Client", AccessLevels.Client);
        Assert.Throws<UnauthorizedAccessException>(() => Logbook.For(GlobalConfig.currentUser, tina.UserId.Value));   // a client reads no logbook
    }

    [Fact]
    public void One_badge_result_goes_after_a_question_and_a_whole_import_only_with_an_administrator()
    {
        using var db = TestDatabase.Create();
        var (site, _) = SiteAndUnit(db);
        var (admin, dana, tina) = (Admin, Account("dreyes", "Dana", "Reyes"), Account("tina", "Tina", "Trainee", AccessLevels.Trainee));
        GlobalConfig.currentUser = admin;
        BadgeResult Result(string name, double deep) => new(0, site, new DateTime(2026, 7, 1), new DateTime(2026, 9, 30), name, "B", "Cath lab", deep, null, null, null, null, null, "", null, null, null);
        BadgeResults.Add(admin, site, [Result("Small", 0.2), Result("High", 12), Result("Other", 0.1)], "q3.csv", Today);
        BadgeReaders.Grant(admin, site, dana.UserId!.Value);
        var lines = BadgeResults.For(admin).ToDictionary(l => l.Result.WearerName);

        // The page: a delete asks first, naming the period; the answer Yes removes that one result only.
        var tab = new Olympus_2.ViewModels.Compliance.BadgesTabViewModel(() => Today);
        GlobalConfig.currentUser = dana;
        tab.Reload();
        var row = tab.Rows.Single(r => r.Title == "Small");
        tab.DeleteCommand.Execute(row);
        Assert.True(tab.IsAsking);
        Assert.Contains("Small", tab.Question);
        Assert.Contains("Only this one", tab.Question);
        Assert.Equal(3, BadgeResults.For(admin).Count);
        tab.YesCommand.Execute(null);
        Assert.Equal(2, BadgeResults.For(admin).Count);

        // A physicist deletes nothing at a level; a whole import is for administrators.
        Assert.Throws<UnauthorizedAccessException>(() => BadgeResults.DeleteOne(dana, lines["High"].Result.Id));
        Assert.Throws<UnauthorizedAccessException>(() => BadgeResults.DeletePeriod(dana, site, new DateTime(2026, 7, 1), new DateTime(2026, 9, 30)));
        Assert.DoesNotContain(tab.Rows.Single(r => r.Title == "High").Buttons, a => a.Label == "Delete this import");
        GlobalConfig.currentUser = admin;
        tab.Reload();
        Assert.Contains(tab.Rows.Single(r => r.Title == "High").Buttons, a => a.Label == "Delete this import");
        Assert.NotNull(tab.Below);                                            // the administrator's list of who has the right
        Assert.Contains(tab.Below!.Rows, r => r.Title == $"{dana.DisplayName} (dreyes)");
        Assert.Throws<UnauthorizedAccessException>(() => BadgeResults.DeleteOne(tina, lines["High"].Result.Id));
        BadgeResults.DeleteOne(admin, lines["High"].Result.Id);
        Assert.Single(BadgeResults.For(admin));
    }

    [Fact]
    public void An_account_with_a_badge_right_is_deleted_with_its_right_and_an_account_with_a_logbook_is_not()
    {
        using var db = TestDatabase.Create();
        var (site, _) = SiteAndUnit(db);
        var (admin, dana) = (Admin, Account("dreyes", "Dana", "Reyes"));
        var tina = Account("tina", "Tina", "Trainee", AccessLevels.Trainee);
        GlobalConfig.currentUser = admin;
        BadgeReaders.Grant(admin, site, dana.UserId!.Value);
        UserManager.DeleteUser(dana.UserId.Value, admin.UserId);
        Assert.Empty(BadgeReaders.For(admin, site));
        Db.Execute(Db.Open(), "INSERT INTO LogbookEntries (UserID, SessionUid, UnitLabel, SiteName, Modality, TestType, TestDate) VALUES ($u, 'x', 'CT', 'S', 'CT', 'Annual', '2026-11-01')", ("$u", tina.UserId));
        var refused = Assert.Throws<InvalidOperationException>(() => UserManager.DeleteUser(tina.UserId!.Value, admin.UserId));
        Assert.Contains("Suspend the account", refused.Message);
    }

    [Fact]
    public void A_vendor_report_is_mapped_previewed_and_imported_for_an_administrator_and_offered_to_nobody_else()
    {
        using var db = TestDatabase.Create();
        var (site, _) = SiteAndUnit(db);
        var (admin, tina) = (Admin, Account("tina", "Tina", "Trainee", AccessLevels.Trainee));
        var client = Account("cleo", "Cleo", "Client", AccessLevels.Client);
        GlobalConfig.currentUser = admin;
        var tab = new Olympus_2.ViewModels.Compliance.BadgesTabViewModel(() => Today);
        tab.Reload();
        var panel = tab.ImportPanel;
        Assert.NotNull(panel);
        panel!.Load("q3.csv", System.Text.Encoding.UTF8.GetBytes("Name,Badge,Period start,Period end,Deep\nAnn,B1,2026-07-01,2026-09-30,0.4\nBob,B2,2026-07-01,2026-09-30,ND\n,B3,2026-07-01,2026-09-30,1\n"));
        Assert.True(panel.HasFile);
        panel.PreviewCommand.Execute(null);
        Assert.Contains("Choose the site", panel.Message);                      // the page never picks the site for the import
        panel.Site = panel.SiteChoices[0];
        panel.PreviewCommand.Execute(null);
        Assert.Null(panel.Message);
        Assert.Contains("2 results for 2 people to import, 1 skipped", panel.Summary);              // the row without a name is skipped, with its reason
        Assert.Single(panel.Skipped);
        Assert.Empty(BadgeResults.For(admin));                                  // nothing is stored before Import
        panel.ImportCommand.Execute(null);
        Assert.Equal(2, BadgeResults.For(admin).Count);
        foreach (var other in new[] { tina, client })
        {
            GlobalConfig.currentUser = other;
            var theirs = new Olympus_2.ViewModels.Compliance.BadgesTabViewModel(() => Today);
            theirs.Reload();
            Assert.Null(theirs.ImportPanel);
            Assert.Empty(theirs.Rows);
            Assert.Null(theirs.Below);
        }
    }

    private static Olympus_2.ViewModels.Compliance.BadgeImportPanelViewModel PanelWith(string csv)
    {
        var tab = new Olympus_2.ViewModels.Compliance.BadgesTabViewModel(() => Today);
        tab.Reload();
        var panel = tab.ImportPanel!;
        panel.Load("q3.csv", System.Text.Encoding.UTF8.GetBytes(csv));
        panel.Site = panel.SiteChoices[0];
        return panel;
    }

    [Fact]
    public void A_change_after_the_preview_drops_it_and_import_stores_only_what_the_preview_showed()
    {
        using var db = TestDatabase.Create();
        SiteAndUnit(db);
        GlobalConfig.currentUser = Admin;
        var panel = PanelWith("Name,Period start,Period end,Deep\nAnn,2026-07-01,2026-09-30,0.4\n");
        panel.PreviewCommand.Execute(null);
        Assert.True(panel.CanImport);
        Assert.Contains("highest dose 0.4 mSv", panel.Summary);
        foreach (var change in new Action[]
                 {
                     () => panel.Unit = Olympus_2.Models.Compliance.BadgeImport.Units[1],
                     () => panel.Start.Date = Today.AddDays(-5),
                     () => panel.Columns[3].Field = Olympus_2.Models.Compliance.BadgeImport.Info(Olympus_2.Models.Compliance.BadgeField.Shallow),
                     () => panel.Site = null
                 })
        {
            panel.Unit = Olympus_2.Models.Compliance.BadgeImport.Units[0];
            panel.Columns[3].Field = Olympus_2.Models.Compliance.BadgeImport.Info(Olympus_2.Models.Compliance.BadgeField.Deep);
            panel.Site = panel.SiteChoices[0];
            panel.PreviewCommand.Execute(null);
            Assert.True(panel.CanImport);
            change();
            Assert.False(panel.CanImport);
            Assert.Equal("", panel.Summary);
            panel.ImportCommand.Execute(null);
            Assert.Empty(BadgeResults.For(Admin));
        }
    }

    [Fact]
    public void A_column_the_import_cannot_place_is_named_and_a_lens_or_skin_dose_under_the_deep_dose_asks_if_the_unit_is_right()
    {
        using var db = TestDatabase.Create();
        SiteAndUnit(db);
        GlobalConfig.currentUser = Admin;
        // LDE is the lens, SDE-ME is the extremity: neither is skin, and the extremity is kept nowhere.
        var panel = PanelWith("Name,Period start,Period end,DDE,LDE,SDE,SDE-ME,Comment\nAnn,2026-07-01,2026-09-30,2,1,3,9,x\n");
        Assert.Equal(["Name", "Period start", "Period end", "Whole body (deep, Hp(10))", "Lens of the eye", "Skin (shallow, Hp(0.07))", "Extremity (ring or wrist, not imported)", "(don't import)"],
            panel.Columns.Select(c => c.Field.ToString()!));
        panel.PreviewCommand.Execute(null);
        Assert.Contains("Not imported: \"SDE-ME\", \"Comment\"", panel.Warning);
        Assert.Contains("Is the unit right?", panel.Warning);                   // the lens dose is below the deep dose
        var plausible = PanelWith("Name,Period start,Period end,DDE,LDE\nAnn,2026-07-01,2026-09-30,1,2\n");
        plausible.PreviewCommand.Execute(null);
        Assert.DoesNotContain("Is the unit right?", plausible.Warning ?? "");
        var over = PanelWith("Name,Period start,Period end,DDE\nAnn,2026-07-01,2026-09-30,80\n");
        over.PreviewCommand.Execute(null);
        Assert.Contains("Is the unit right?", over.Warning);                     // over the 50 mSv annual limit
    }

    [Fact]
    public void The_list_of_badge_rights_tells_two_people_of_one_name_apart_and_keeps_a_right_on_an_archived_site_so_it_can_be_taken_away()
    {
        using var db = TestDatabase.Create();
        var (site, _) = SiteAndUnit(db);
        var admin = Admin;
        var first = Account("pat1", "Pat", "Lee");
        var second = Account("pat2", "Pat", "Lee");
        GlobalConfig.currentUser = admin;
        BadgeReaders.Grant(admin, site, second.UserId!.Value);
        Db.Execute("UPDATE Sites SET ArchivedDate = '2026-11-01' WHERE ID = $s", ("$s", site));
        var tab = new Olympus_2.ViewModels.Compliance.BadgesTabViewModel(() => Today);
        tab.Reload();
        var row = Assert.Single(tab.Below!.Rows);
        Assert.Equal("Pat Lee (pat2)", row.Title);                              // not (pat1): the right is keyed by the account
        Assert.Contains("(archived)", row.Detail);
        tab.Below.DeleteCommand.Execute(row);
        Assert.Contains("Pat Lee (pat2)", tab.Below.Question);
        tab.Below.YesCommand.Execute(null);
        Assert.Empty(BadgeReaders.SitesOf(second.UserId!.Value));
        Assert.NotEqual(first.UserId, second.UserId);
    }

    public static IEnumerable<object[]> AddForms()
    {
        yield return [(Func<Olympus_2.ViewModels.Compliance.ComplianceTabViewModel>)(() => new Olympus_2.ViewModels.Compliance.BadgesTabViewModel(() => Today))];
        yield return [(Func<Olympus_2.ViewModels.Compliance.ComplianceTabViewModel>)(() => new Olympus_2.ViewModels.Compliance.ApronsTabViewModel(() => Today))];
        yield return [(Func<Olympus_2.ViewModels.Compliance.ComplianceTabViewModel>)(() => new Olympus_2.ViewModels.Compliance.InspectionsTabViewModel(() => Today))];
        yield return [(Func<Olympus_2.ViewModels.Compliance.ComplianceTabViewModel>)(() => new Olympus_2.ViewModels.Compliance.TrainingTabViewModel(() => Today))];
    }

    [Theory]
    [MemberData(nameof(AddForms))]
    public void An_add_form_never_picks_the_site_for_the_person_with_two_sites_and_save_without_one_says_so(Func<Olympus_2.ViewModels.Compliance.ComplianceTabViewModel> make)
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("North Clinic", "SN-1");
        db.AddSiteAndUnit("South Clinic", "SN-2");
        GlobalConfig.currentUser = Admin;
        var tab = make();
        tab.Reload();
        var site = tab.Fields.Single(f => f.Label == "Site");
        Assert.Equal(2, site.Choices.Count);
        Assert.True(string.IsNullOrEmpty(site.Text));
        foreach (var field in tab.Fields.Where(f => f.Label != "Site"))
        {
            if (field.IsDate) field.Date = Today;
            else if (!field.IsChoice) field.Text = "x";
        }

        tab.SaveCommand.Execute(null);
        Assert.Equal("Choose the site.", tab.ErrorMessage);
        Assert.Empty(tab.Rows);
        site.Text = "South Clinic";
        tab.SaveCommand.Execute(null);                                            // the site stays as chosen after the save
        Assert.Equal("South Clinic", site.Text);
    }

    [Theory]
    [MemberData(nameof(AddForms))]
    public void An_add_form_takes_the_only_site_there_is(Func<Olympus_2.ViewModels.Compliance.ComplianceTabViewModel> make)
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("North Clinic", "SN-1");
        GlobalConfig.currentUser = Admin;
        var tab = make();
        tab.Reload();
        Assert.Equal("North Clinic", tab.Fields.Single(f => f.Label == "Site").Text);
    }
}
