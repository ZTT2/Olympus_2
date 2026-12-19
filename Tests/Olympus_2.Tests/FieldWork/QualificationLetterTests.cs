using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Compliance;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.FieldWork;

/// <summary>The physicist qualification letter pack (B3.05): who may be named, who is chosen by default, what the letter holds and that the PDF is made.</summary>
public class QualificationLetterTests
{
    private static readonly DateTime Today = new(2026, 12, 15);

    private static void Session(int unit, string day, string? physicist, string? signedBy = null)
    {
        using var c = Db.Open();
        Db.Execute(c, "INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, Physicist, SignedBy) VALUES ($u, 'CT', $d, 'Complete', 'Pass', $p, $s)",
            ("$u", unit), ("$d", day), ("$p", physicist), ("$s", signedBy));
    }

    [Fact]
    public void Physicists_who_tested_at_the_site_that_year_are_chosen_first()
    {
        using var db = TestDatabase.Create();
        var (admin, dana, lee) = (Admin, Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        var (site, unit) = db.AddSiteAndUnit("Mercy North", "SN-1");
        Session(unit.id!.Value, "2026-03-04", "Dana Reyes");
        Session(unit.id.Value, "2025-03-04", "Lee Cho");   // another year
        GlobalConfig.currentUser = admin;
        var list = QualificationLetters.Candidates(admin, site.SiteID!.Value, 2026);
        Assert.Equal("Dana Reyes", list[0].Name);
        Assert.True(list[0].TestedHere);
        Assert.Contains(list, c => c.Name == "Lee Cho" && !c.TestedHere);
        Assert.Equal(lee.UserId, list.Single(c => c.Name == "Lee Cho").UserId);
        Assert.Equal(dana.UserId, list[0].UserId);
    }

    [Fact]
    public void A_physicist_can_name_only_themselves_and_a_trainee_nobody()
    {
        using var db = TestDatabase.Create();
        var (dana, lee) = (Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        var trainee = Account("tina", "Tina", "Trainee", AccessLevels.Trainee);
        var (site, _) = db.AddSiteAndUnit("Mercy North", "SN-1");
        GlobalConfig.currentUser = dana;
        Assert.Equal(dana.UserId, Assert.Single(QualificationLetters.Candidates(dana, site.SiteID!.Value, 2026)).UserId);
        Assert.Empty(QualificationLetters.Candidates(trainee, site.SiteID.Value, 2026));
        Credentials.Save(0, lee.UserId!.Value, "Licence", "TX licence", null, "TX", "L-1", null, null, null, Admin);
        var letter = QualificationLetters.Build(dana, "Mercy North", 2026, [dana.UserId!.Value, lee.UserId.Value], Today);
        Assert.Equal("Dana Reyes", Assert.Single(letter.People).Name);   // Lee's credentials are not Dana's to read
    }

    [Fact]
    public void The_letter_holds_credentials_in_order_with_the_education_of_the_year_and_marks_the_expired_ones()
    {
        using var db = TestDatabase.Create();
        var (admin, dana) = (Admin, Account("dreyes", "Dana", "Reyes"));
        var (site, _) = db.AddSiteAndUnit("Mercy North", "SN-1");
        GlobalConfig.currentUser = dana;
        Credentials.Save(0, dana.UserId!.Value, "Licence", "TX licence", null, "TX", "L-77", null, Today.AddDays(-5), null, dana);
        Credentials.Save(0, dana.UserId.Value, "BoardCertification", "ABR diagnostic physics", "ABR", null, "9", null, Today.AddYears(2), null, dana);
        Credentials.SaveEducation(0, dana.UserId.Value, new DateTime(2026, 5, 1), "AAPM meeting", 12.5, null, null, null, dana);
        Credentials.SaveEducation(0, dana.UserId.Value, new DateTime(2025, 5, 1), "Last year", 40, null, null, null, dana);
        var letter = QualificationLetters.Build(dana, "Mercy North", 2026, [dana.UserId.Value], Today);
        var person = Assert.Single(letter.People);
        Assert.Equal(["ABR diagnostic physics", "TX licence"], person.Ordered.Select(c => c.Title));
        Assert.Equal(12.5, person.Education.TypedCredits);
        Assert.Equal(1, letter.ExpiredCount);
        Assert.Equal("Physicist qualifications, Mercy North, 2026", letter.Title);
        Assert.NotNull(site);
        Assert.NotNull(admin);
    }

    [Fact]
    public void The_pdf_is_made_and_a_letter_with_nobody_is_refused_in_plain_words()
    {
        using var db = TestDatabase.Create();
        var dana = Account("dreyes", "Dana", "Reyes");
        GlobalConfig.currentUser = dana;
        Credentials.Save(0, dana.UserId!.Value, "BoardCertification", "ABR", "ABR", null, "9", null, null, null, dana);
        var letter = QualificationLetters.Build(dana, "Mercy North", 2026, [dana.UserId.Value], Today);
        var pdf = QualificationLetterSheet.GeneratePdf(letter, new ReportLetterhead("Olympus Physics", [], null));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal("Choose the site.", QualificationLetters.Problem(null, 2026, 1));
        Assert.Equal("Choose the year.", QualificationLetters.Problem("Mercy", null, 1));
        Assert.Equal("Choose at least one physicist.", QualificationLetters.Problem("Mercy", 2026, 0));
        Assert.Null(QualificationLetters.Problem("Mercy", 2026, 1));
        Assert.Equal("Qualifications_Mercy North_2026.pdf", QualificationLetters.FileName("Mercy North", 2026));
    }

    [AvaloniaFact]
    public void The_panel_ticks_who_tested_and_saves_nothing_without_a_site()
    {
        using var db = TestDatabase.Create();
        var admin = Admin;
        var dana = Account("dreyes", "Dana", "Reyes");
        var (site, unit) = db.AddSiteAndUnit("Mercy North", "SN-1");
        Session(unit.id!.Value, "2026-03-04", "Dana Reyes");
        GlobalConfig.currentUser = admin;
        var panel = new QualificationLetterPanelViewModel(() => Today);
        panel.SetSites(new Dictionary<string, int> { ["Mercy North"] = site.SiteID!.Value });
        Assert.Null(panel.Build());
        Assert.Equal("Choose the site.", panel.Message);
        panel.Site = "Mercy North";
        Assert.True(panel.HasPeople);
        Assert.Equal([dana.UserId], panel.People.Where(p => p.IsChosen).Select(p => (int?)p.UserId));
        Assert.Equal(2026, panel.Year);
        var letter = panel.Build();
        Assert.Equal("Dana Reyes", Assert.Single(letter!.People).Name);
    }
}
