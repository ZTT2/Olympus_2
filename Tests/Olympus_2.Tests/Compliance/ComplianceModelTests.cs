using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Models.Import;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Compliance;

/// <summary>The compliance and people rules (QoL D4: Q41 to Q50, Q95 to Q98) in the app: who reads what, what is refused, what the pure rules decide.</summary>
public class ComplianceModelTests
{
    private static readonly DateTime Today = new(2026, 12, 15);

    private static int AddSite(string name, string? owner)
    {
        using var connection = Db.Open();
        return (int)Db.Insert(connection, "INSERT INTO Sites (FacilityName, SiteName, AddressLine1, City, State, ZIP, Shortcode, Owner) VALUES ($n, $n, 'A', 'C', 'TX', '75001', $s, $o)",
            ("$n", name), ("$s", name[..3].ToUpperInvariant()), ("$o", owner));
    }

    private static BadgeResult Result(int site, string name, double deep) =>
        new(0, site, new DateTime(2026, 7, 1), new DateTime(2026, 9, 30), name, "B1", "Cath lab", deep, null, null, null, null, null, "", null, null, null);

    // ---- Q45

    [Fact]
    public void Badge_doses_are_read_by_administrators_and_physicists_an_administrator_gave_the_right_for_that_site()
    {
        using var db = TestDatabase.Create();
        var (admin, dana, lee) = (Admin, Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        var trainee = Account("tina", "Tina", "Trainee", AccessLevels.Trainee);
        var mine = AddSite("Mercy", "Dana Reyes");     // Dana's name is on the site as its owner: that gives no right
        var other = AddSite("Baylor", "Lee Cho");
        var nobody = AddSite("Zion", null);
        GlobalConfig.currentUser = admin;
        foreach (var site in new[] { mine, other, nobody }) BadgeResults.Add(admin, site, [Result(site, "Pat Worker", 1.5)], "q3.csv", Today);
        Assert.Empty(BadgeResults.For(dana));
        Assert.Throws<UnauthorizedAccessException>(() => BadgeReaders.Grant(dana, mine, dana.UserId!.Value));   // nobody gives themselves the right
        BadgeReaders.Grant(admin, mine, dana.UserId!.Value);
        BadgeReaders.Grant(admin, other, lee.UserId!.Value);
        Assert.Throws<InvalidOperationException>(() => BadgeReaders.Grant(admin, mine, trainee.UserId!.Value));

        Assert.Equal(3, BadgeResults.For(admin).Count);
        Assert.Equal(mine, Assert.Single(BadgeResults.For(dana)).Result.SiteId);
        Assert.Equal(other, Assert.Single(BadgeResults.For(lee)).Result.SiteId);
        Assert.Empty(BadgeResults.For(trainee));
        Assert.Empty(BadgeResults.For(null));
        Assert.Throws<UnauthorizedAccessException>(() => BadgeResults.Add(dana, other, [Result(other, "X", 1)], null, Today));
        Assert.Throws<UnauthorizedAccessException>(() => BadgeResults.Add(dana, nobody, [Result(nobody, "X", 1)], null, Today));
        Assert.Throws<UnauthorizedAccessException>(() => BadgeResults.Add(trainee, mine, [Result(mine, "X", 1)], null, Today));
        Assert.Throws<UnauthorizedAccessException>(() => BadgeResults.Review(lee, BadgeResults.For(dana).Single().Result.Id, BadgeResults.Reviewed, null));
        Assert.Throws<UnauthorizedAccessException>(() => BadgeResults.DeletePeriod(lee, mine, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31)));

        BadgeReaders.Revoke(admin, mine, dana.UserId.Value);   // taken away: the results are gone from her list at once
        Assert.Empty(BadgeResults.For(dana));
    }

    [Fact]
    public void A_right_stays_on_the_site_it_was_given_for_so_a_merge_gives_nobody_a_new_one()
    {
        using var db = TestDatabase.Create();
        var (admin, dana) = (Admin, Account("dreyes", "Dana", "Reyes"));
        var first = AddSite("Mercy", null);
        var stays = AddSite("Baylor", null);
        GlobalConfig.currentUser = admin;
        BadgeReaders.Grant(admin, first, dana.UserId!.Value);
        Assert.True(BadgeReaders.Holds(dana.UserId.Value, first));
        Assert.False(BadgeReaders.Holds(dana.UserId.Value, stays));   // the right is for one site; the site that stays has none until an administrator gives it
        Assert.DoesNotContain(stays, BadgeResults.OpenableSites(dana));
    }

    [Fact]
    public void The_audit_trail_names_the_period_and_the_count_but_never_a_person_or_a_dose()
    {
        using var db = TestDatabase.Create();
        var admin = Admin;
        var site = AddSite("Mercy", null);
        GlobalConfig.currentUser = admin;
        BadgeResults.Add(admin, site, [Result(site, "Pat Worker", 7.77)], "q3.csv", Today);
        BadgeResults.Review(admin, BadgeResults.For(admin).Single().Result.Id, BadgeResults.Reviewed, "talked to Pat Worker");
        var text = string.Join("|", Olympus_2.Models.Audit.AuditTrail.Recent().Select(e => $"{e.Field}{e.OldValue}{e.NewValue}"));
        Assert.Contains("1 badge result", text);
        Assert.DoesNotContain("Pat", text, StringComparison.Ordinal);
        Assert.DoesNotContain("7.77", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Investigation_levels_start_at_ten_and_thirty_percent_and_judge_each_dose_against_its_own_limit()
    {
        var levels = BadgeLevels.Default;
        Assert.Contains("10 %", levels.Source);
        Assert.Equal(BadgeLevel.Below, levels.Judge(4.9, 50));
        Assert.Equal(BadgeLevel.Level1, levels.Judge(5, 50));
        Assert.Equal(BadgeLevel.Level2, levels.Judge(15, 50));
        Assert.Equal(BadgeLevel.Level1, levels.Judge(2, null, 20));     // lens: 10 % of 150 is 15, so 20 is Level I
        Assert.Equal(BadgeLevel.Below, levels.Judge(null, null, null));
        Assert.Equal(BadgeLevels.Default, BadgeLevels.Parse("not json"));
        Assert.Equal(BadgeLevels.Default, BadgeLevels.Parse("{\"Level1Percent\":40,\"Level2Percent\":30}"));   // Level II below Level I is not sound: the default stays
        Assert.NotNull(BadgeLevels.Problem(levels with { Level1Percent = 0 }));
    }

    [Fact]
    public void The_badge_mapper_reads_any_file_converts_units_and_counts_what_it_read_as_zero()
    {
        var csv = CsvReader.Read("Wearer,Badge ID,Quarter,Hp(10),Skin\nPat Worker,B1,2026 Q3,M,12\nKim Cho,B2,2026 Q3,250,x\n,B3,2026 Q3,1,1\nPat Worker,B1,2026 Q3,M,12\n");
        var mapping = BadgeImport.GuessMapping(csv.Headers);
        Assert.Equal([BadgeField.Name, BadgeField.BadgeNumber, BadgeField.Period, BadgeField.Deep, BadgeField.Shallow], mapping);
        Assert.Null(BadgeImport.MappingProblem(mapping, false));
        Assert.NotNull(BadgeImport.MappingProblem([BadgeField.Name, BadgeField.Deep], false));   // no period
        Assert.Null(BadgeImport.MappingProblem([BadgeField.Name, BadgeField.Deep], true));
        var plan = BadgeImport.Plan(1, csv, mapping, BadgeImport.Units.Single(u => u.Key == "mrem"), null, null, [], Today);
        var pat = Assert.Single(plan.Ready);
        Assert.Equal("Pat Worker", pat.WearerName);
        Assert.Equal((0d, 0.12), (pat.DeepMsv, pat.ShallowMsv));          // "M" is zero; 12 mrem is 0.12 mSv
        Assert.Equal(new DateTime(2026, 9, 30), pat.PeriodEnd);
        Assert.Equal(3, plan.Skipped);                                    // a dose that is no number, no name, and the same row twice
        Assert.Equal(1, plan.ReadAsZero);
        Assert.Contains(plan.Rows, r => r.Problems.Any(p => p.Contains("Already stored", StringComparison.Ordinal)));
        var again = BadgeImport.Plan(1, csv, mapping, BadgeImport.Units[0], null, null, [(new DateTime(2026, 7, 1), new DateTime(2026, 9, 30), "pat worker", "b1")], Today);
        Assert.DoesNotContain(again.Ready, r => r.WearerName == "Pat Worker");   // a file can be imported again without doubling
        Assert.Equal((new DateTime(2026, 7, 1), new DateTime(2026, 9, 30)), BadgeImport.ParsePeriod("Q3 2026"));
        Assert.Null(BadgeImport.ParsePeriod("sometime"));
    }

    // ---- Q41

    [Fact]
    public void Credentials_are_private_to_their_account_and_administrators_and_warn_ninety_days_ahead()
    {
        using var db = TestDatabase.Create();
        var (admin, dana, lee) = (Admin, Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        var trainee = Account("tina", "Tina", "Trainee", AccessLevels.Trainee);
        GlobalConfig.currentUser = dana;
        Credentials.Save(0, dana.UserId!.Value, "BoardCertification", "ABR diagnostic physics", "ABR", null, "123", new DateTime(2020, 1, 1), Today.AddDays(90), null, dana);
        Credentials.Save(0, dana.UserId.Value, "Licence", "State licence", "TX", "TX", null, null, Today.AddDays(91), null, dana);
        Assert.Equal(2, Credentials.For(dana).Count);
        Assert.Equal(2, Credentials.For(admin).Count);
        Assert.Empty(Credentials.For(lee));
        Assert.Empty(Credentials.For(trainee));
        Assert.Equal(CredentialStatus.ExpiringSoon, Credentials.StatusOf(Today.AddDays(90), Today));
        Assert.Equal(CredentialStatus.Current, Credentials.StatusOf(Today.AddDays(91), Today));
        Assert.Equal(CredentialStatus.Expired, Credentials.StatusOf(Today.AddDays(-1), Today));
        Assert.Equal(CredentialStatus.NoExpiry, Credentials.StatusOf(null, Today));
        Assert.Throws<UnauthorizedAccessException>(() => Credentials.Save(0, dana.UserId.Value, "BoardCertification", "x", null, null, null, null, null, null, lee));
        Assert.Throws<UnauthorizedAccessException>(() => Credentials.Save(0, trainee.UserId!.Value, "BoardCertification", "x", null, null, null, null, null, null, trainee));
        var id = Credentials.For(dana)[0].Id;
        Assert.Throws<UnauthorizedAccessException>(() => Credentials.Delete(id, lee));
        Credentials.Save(0, lee.UserId!.Value, "BoardCertification", "ABR", null, null, null, null, null, null, admin);   // an administrator records a colleague's
        Assert.Single(Credentials.For(lee));
    }

    [Fact]
    public void Continuing_education_counts_typed_credits_and_completed_course_items_at_the_set_rate()
    {
        using var db = TestDatabase.Create();
        using (var c = Db.Open()) Db.Execute(c, "CREATE TABLE IF NOT EXISTS AppSettings (Key TEXT NOT NULL PRIMARY KEY, Value TEXT, Uid TEXT)");
        var (admin, dana) = (Admin, Account("dreyes", "Dana", "Reyes"));
        GlobalConfig.currentUser = dana;
        Credentials.SaveEducation(0, dana.UserId!.Value, new DateTime(2026, 3, 1), "AAPM annual meeting", 12, "Meeting", "AAPM", null, dana);
        Assert.Equal(12, Credentials.SummaryFor(dana, dana.UserId.Value, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31)).TypedCredits);
        Assert.Equal(0, Credentials.CreditsPerCbtItem());   // no rate is invented: the page says so
        Assert.Throws<ArgumentException>(() => Credentials.SaveEducation(0, dana.UserId.Value, new DateTime(2026, 3, 1), "x", -1, null, null, null, dana));
        GlobalConfig.currentUser = admin;
        Credentials.SaveCreditsPerCbtItem(0.5);
        Assert.Equal(0.5, Credentials.CreditsPerCbtItem());
        GlobalConfig.currentUser = dana;
        Assert.Throws<UnauthorizedAccessException>(() => Credentials.SaveCreditsPerCbtItem(2));
    }

    // ---- Q42

    [Fact]
    public void An_apron_is_due_a_year_after_each_check_kind_and_a_reject_goes_on_the_list()
    {
        var item = new ApronItem(1, 1, "Apron", "A-01", null, null, null, null, null, null);
        ApronCheck Check(string kind, string result, DateTime date) => new(1, 1, date, kind, result, null, null);
        Assert.Equal(ApronState.NeverChecked, LeadApron.Line(item, [], Today).State);
        Assert.Equal(ApronState.Current, LeadApron.Line(item, [Check(LeadApron.Visual, "Pass", Today.AddMonths(-2)), Check(LeadApron.Fluoroscopic, "Pass", Today.AddMonths(-3))], Today).State);
        var due = LeadApron.Line(item, [Check(LeadApron.Visual, "Pass", Today.AddMonths(-2)), Check(LeadApron.Fluoroscopic, "Pass", Today.AddMonths(-13))], Today);
        Assert.Equal(ApronState.Due, due.State);
        Assert.Contains("fluoroscopic", due.StateText);
        var reject = LeadApron.Line(item, [Check(LeadApron.Visual, "Pass", Today.AddMonths(-5)), Check(LeadApron.Fluoroscopic, "Reject", Today.AddDays(-1))], Today);
        Assert.Equal(ApronState.Rejected, reject.State);
        Assert.True(reject.OnRejectList);
    }

    // ---- Q43

    [Fact]
    public void A_notice_matches_on_make_model_and_software_and_says_what_fitted()
    {
        SafetyNotice Notice(string make, string? model, string? software) => new(1, null, "Recall", null, Today, "Advisory", make, model, software, null, null, null);
        var fit = SafetyNotices.Matches(Notice("GE", "Revolution*", "VA10; VA20"), "GE Healthcare", "Revolution CT", "VA20 SP1");
        Assert.True(fit.Matches);
        Assert.Contains("VA20", fit.Reason);
        Assert.False(SafetyNotices.Matches(Notice("GE", "Revolution*", null), "Siemens", "Revolution CT", null).Matches);
        Assert.False(SafetyNotices.Matches(Notice("GE", "Optima", null), "GE", "Revolution CT", null).Matches);
        Assert.False(SafetyNotices.Matches(Notice("GE", null, "VA10"), "GE", "x", "VA30").Matches);
        var unknown = SafetyNotices.Matches(Notice("GE", null, "VA10"), "GE", "x", null);
        Assert.True(unknown.Matches);
        Assert.True(unknown.SoftwareUnknown);   // never silently dropped: the person checks it
        Assert.True(SafetyNotices.Matches(Notice("GE", null, null), "GE", "anything", null).Matches);
    }

    // ---- Q46

    [Fact]
    public void Training_changes_nobodys_list_until_a_site_has_a_record_then_shows_a_lapsed_person_with_the_reason()
    {
        Assert.False(TrainingLog.OfferedFor([], "Daily QC", Today).Enabled);
        TrainingRecord Rec(string person, string checklist, DateTime? expires) => new(1, 1, person, null, checklist, Today.AddYears(-1), "Dana", expires, null);
        var list = TrainingLog.OfferedFor([Rec("Ann Lee", "Daily QC", Today.AddDays(40)), Rec("Bo Kim", "Daily QC", Today.AddDays(-1)), Rec("Cy Ode", "Weekly QC", null), Rec("Di Fox", TrainingLog.AllChecklists, null)], "Daily QC", Today);
        Assert.True(list.Enabled);
        Assert.Equal(["Ann Lee", "Di Fox"], list.Offered.Select(p => p.Name));
        Assert.Contains("lapsed", list.People.Single(p => p.Name == "Bo Kim").Reason);
        Assert.Contains("Not trained", list.People.Single(p => p.Name == "Cy Ode").Reason);
        Assert.Equal(TrainingState.LapsesSoon, Rec("x", "y", Today.AddDays(20)).StateOn(Today));
    }

    // ---- Q97

    [Fact]
    public void Planning_suggests_qualified_people_with_the_reason_and_nobody_when_no_matrix_is_filled_in()
    {
        var names = new Dictionary<int, string> { [1] = "Ann Lee", [2] = "Bo Kim" };
        Assert.Empty(TeamSkills.Suggest([], names, "CT", null, Today));
        TeamSkill Skill(int user, string modality, string key, DateTime? review) => new(1, user, modality, key, new DateTime(2025, 5, 1), "Dana Reyes", review, null);
        var matrix = new[] { Skill(1, "CT", "", null), Skill(2, "CT", "CT dose index", Today.AddDays(-1)), Skill(2, "MRI", "", null) };
        Assert.Equal(["Ann Lee"], TeamSkills.Suggest(matrix, names, "CT", null, Today).Select(s => s.Name));
        var forTest = TeamSkills.Suggest(matrix, names, "CT", "CT dose index", Today);
        Assert.Equal(2, forTest.Count);
        Assert.Contains("review was due", forTest.Single(s => s.UserId == 2).Why);
        Assert.Contains("signed off by Dana Reyes", forTest[0].Why);
    }

    // ---- Q98

    [Fact]
    public void The_logbook_totals_never_invent_hours()
    {
        LogbookEntry Entry(string modality, double? hours, bool signed) => new(1, 1, "u", "S/N 1", "Mercy", modality, "Annual", Today, Today, signed ? Today : null, signed ? "Dana" : null, hours, hours is null ? null : Logbook.HoursFromTimer);
        var totals = Logbook.Totals([Entry("CT", 1.5, true), Entry("CT", null, false), Entry("MRI", 2, true)]);
        var ct = totals.Single(t => t.Modality == "CT");
        Assert.Equal((2, 1, 1.5, 1), (ct.Entries, ct.Signed, ct.Hours, ct.WithoutHours));
        Assert.Equal("no time recorded", Entry("CT", null, false).HoursText);
    }

    [Fact]
    public void A_trainee_reads_only_their_own_logbook()
    {
        using var db = TestDatabase.Create();
        var (admin, dana) = (Admin, Account("dreyes", "Dana", "Reyes"));
        var (tina, tom) = (Account("tina", "Tina", "Trainee", AccessLevels.Trainee), Account("tom", "Tom", "Trainee", AccessLevels.Trainee));
        Assert.Empty(Logbook.For(tina, tina.UserId!.Value));
        Assert.Empty(Logbook.For(admin, tina.UserId.Value));
        Assert.Throws<UnauthorizedAccessException>(() => Logbook.For(tom, tina.UserId.Value));
        Assert.Throws<UnauthorizedAccessException>(() => Logbook.For(dana, tina.UserId.Value));
        Assert.Throws<UnauthorizedAccessException>(() => Logbook.For(null, tina.UserId.Value));
    }

    [Fact]
    public void Evidence_is_deleted_by_an_administrator_only_and_a_site_with_doses_is_deleted_by_none_with_words_that_name_no_dose()
    {
        using var db = TestDatabase.Create();
        var (admin, dana) = (Admin, Account("dreyes", "Dana", "Reyes"));
        var site = AddSite("Mercy", null);
        GlobalConfig.currentUser = admin;
        var training = TrainingLog.Save(0, site, "Tech", null, "Daily QC", Today, null, null, null);
        BadgeResults.Add(admin, site, [Result(site, "Pat Worker", 1.5)], null, Today);
        BadgeReaders.Grant(admin, site, dana.UserId!.Value);

        GlobalConfig.currentUser = dana;
        Assert.Throws<UnauthorizedAccessException>(() => TrainingLog.Delete(training));
        var refusal = Assert.Throws<InvalidOperationException>(() => EquipmentManager.DeleteSite(site));
        Assert.Equal("An administrator must delete this site.", refusal.Message);   // it names no dose, no badge and no person

        GlobalConfig.currentUser = admin;
        TrainingLog.Delete(training);
        Assert.Contains("badge", Assert.Throws<InvalidOperationException>(() => EquipmentManager.DeleteSite(site)).Message);
    }

    [Fact]
    public void The_merge_dialog_names_who_will_also_read_the_doses_and_says_nothing_when_nobody_does()
    {
        using var db = TestDatabase.Create();
        var (admin, dana, lee) = (Admin, Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        var kept = AddSite("Mercy", null);
        var other = AddSite("Baylor", null);
        GlobalConfig.currentUser = admin;
        BadgeResults.Add(admin, other, [Result(other, "Pat Worker", 1.5)], null, Today);
        Assert.DoesNotContain(RecordMerges.Preview(MergeKind.Site, kept, other).Warnings, w => w.Contains("badge", StringComparison.OrdinalIgnoreCase));
        BadgeReaders.Grant(admin, kept, dana.UserId!.Value);
        BadgeReaders.Grant(admin, kept, lee.UserId!.Value);
        BadgeReaders.Grant(admin, other, lee.UserId.Value);   // Lee reads both already
        Assert.Contains("After the merge, Dana Reyes can also read the badge doses of Baylor.", RecordMerges.Preview(MergeKind.Site, kept, other).Warnings);
        // A physicist cannot merge these sites at all, and is told only that an administrator must.
        GlobalConfig.currentUser = dana;
        Assert.Equal("An administrator must merge these sites.", Assert.Throws<InvalidOperationException>(() => RecordMerges.Preview(MergeKind.Site, kept, other)).Message);
    }

    [Fact]
    public void Needs_attention_counts_a_badge_result_only_for_a_person_who_may_read_it()
    {
        using var db = TestDatabase.Create();
        var (admin, dana, lee) = (Admin, Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        var site = AddSite("Mercy", null);
        GlobalConfig.currentUser = admin;
        var high = Result(site, "Pat Worker", 45);   // far over Level II of the annual limit
        BadgeResults.Add(admin, site, [high], null, Today);
        BadgeReaders.Grant(admin, site, dana.UserId!.Value);
        Assert.Equal(1, ComplianceAttention.Read(admin, [site], Today).Badges);
        Assert.Equal(1, ComplianceAttention.Read(dana, [site], Today).Badges);
        Assert.Equal(0, ComplianceAttention.Read(lee, [site], Today).Badges);
        Assert.DoesNotContain("badge", ComplianceAttention.Read(lee, [site], Today).Text);
    }
}
