using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.Tests.Suites;
public class PageValidationTests
{
    private static SuiteDefinition D(string formula = "mean({data.p.t.x})") => new() { Tests = { new() { Id = "a",Name = "A",Formula = formula } },Pages = { new() { Id = "p",Name = "Shared",Tables = { new() { Id = "t",Rows = new() { Labels = new() { "A" } },Columns = { new() { Id = "x",Label = "Reading" },new() { Id = "unread",Kind = PageColumn.Calculated,Formula = "1" } } } } } } };
    [Fact] public void S417_for_a_test_with_no_inputs_and_no_page_read() => Assert.Contains(SuiteValidator.Validate(D("1")),p => p.Code == "S417");
    [Fact] public void S417_not_raised_when_it_reads_a_page() => Assert.DoesNotContain(SuiteValidator.Validate(D()),p => p.Code == "S417");
    [Fact] public void W509_for_an_unread_page() => Assert.Contains(SuiteValidator.Validate(D("1")),p => p.Code == "W509");
    [Fact] public void W509_counts_a_page_referenced_only_by_count() => Assert.DoesNotContain(SuiteValidator.Validate(D("count({data.p.t.x})")),p => p.Code == "W509");
    [Fact] public void W510_for_a_column_read_only_by_count() => Assert.Contains(SuiteValidator.Validate(D("count({data.p.t.x})")),p => p.Code == "W510" && p.Message.Contains("Reading"));
    [Fact] public void W510_not_raised_for_an_unread_calculated_column() => Assert.DoesNotContain(SuiteValidator.Validate(D()),p => p.Code == "W510" && p.Message.Contains("unread"));
    [Fact] public void W510_for_a_column_read_only_by_an_unread_calculated_column()
    {
        var d = D("1"); d.Pages[0].Tables[0].Columns[1].Formula = "{x}"; Assert.Contains(SuiteValidator.Validate(d),p => p.Code == "W510" && p.Message.Contains("Reading"));
    }
    [Fact] public void W510_statColumns_need_a_statistic_other_than_count()
    {
        Assert.Contains(SuiteValidator.Validate(D("{data.p.t.r1.count}")),p => p.Code == "W510"); Assert.DoesNotContain(SuiteValidator.Validate(D("{data.p.t.r1.mean}")),p => p.Code == "W510");
    }
    [Fact] public void W511_for_a_shared_page_read_by_one_test() => Assert.Contains(SuiteValidator.Validate(D()),p => p.Code == "W511");
    [Fact] public void Page_checks_ignore_when_outcomes()
    {
        var d = D(); d.Tests[0].When = "1=2"; Assert.Contains(SuiteValidator.Validate(d),p => p.Code == "W511"); Assert.DoesNotContain(SuiteValidator.Validate(d),p => p.Code == "W509");
    }
    [Fact] public void F218_per_layer_scope_for_a_removed_page()
    {
        var d = D(); d.Overrides.Add(new() { Make = "Acme",Ops = { new() { Op = OverrideOp.RemovePage,Id = "p" } } }); var errors = SuiteValidator.Validate(d).Where(p => p.Code == "F218").ToList(); Assert.Single(errors); Assert.Equal("Acme",errors[0].Scope); Assert.Contains("removed by layer 'Acme'",errors[0].Message);
    }
    [Fact] public void S425_is_not_raised_for_applies_at_publish_or_save()
    {
        var d = new SuiteDefinition { Tests = { new() { Id = "a",Formula = "1",Applies = "1=1" } } }; Assert.DoesNotContain(SuiteValidator.Validate(d,forPublish:true),p => p.Code == "S425"); Assert.DoesNotContain(SuiteValidator.Validate(d),p => p.Code == "S425");
    }
    [Fact] public void The_D2_example_has_only_the_expected_page_warnings()
    {
        var problems = SuiteValidator.Validate(PageFixtures.Definition()); Assert.Single(problems,p => p.Code == "W509"); Assert.Equal(2,problems.Count(p => p.Code == "W510")); Assert.DoesNotContain(problems,p => p.Code.StartsWith("F"));
    }

    [Fact] public void The_data_root_is_reserved_for_constants_only_when_pages_exist()
    {
        var d = D(); d.Constants.Add(new() { Id = "data",Value = 1 }); Assert.Contains(SuiteValidator.Validate(d),p => p.Code == "S414"); d.Pages.Clear(); Assert.DoesNotContain(SuiteValidator.Validate(d),p => p.Code == "S414");
    }
}
