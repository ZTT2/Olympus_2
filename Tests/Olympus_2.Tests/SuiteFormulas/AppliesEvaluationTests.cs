using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.SuiteFormulas;
public class AppliesEvaluationTests
{
    private static Dictionary<string,PageSlots> Pages(string? pick = "None")
    {
        var page = PageEvaluatorTests.Page(); var entries = new PageEntries(); entries.TableCell("t","x",1,"2"); if (pick is not null) entries.TableCell("t","pick",1,pick); return new() { ["p"] = PageSlots.From(page,entries) };
    }
    private static SuiteTest Test(string applies) => new() { Id = "a",Name = "Accuracy",Formula = "{data.p.t.x.1}",Applies = applies,Limits = new() { Max = "5" } };
    [Fact] public void Applies_true_runs_the_test()
    {
        var r = SuiteTestEvaluator.Evaluate(Test("{data.p.t.pick.1} = \"None\""),new Dictionary<string,string?>(),Array.Empty<SuiteConstant>(),pages:Pages()); Assert.Equal(TestStatus.Pass,r.Evaluation.Status); Assert.Equal(2,r.StoredValue); Assert.False(r.NotApplicable);
    }
    [Fact] public void Applies_false_is_Not_performed_with_E320()
    {
        var r = SuiteTestEvaluator.Evaluate(Test("{data.p.t.pick.1} != \"None\""),new Dictionary<string,string?>(),Array.Empty<SuiteConstant>(),pages:Pages()); Assert.Equal(TestStatus.NotPerformed,r.Evaluation.Status); Assert.Equal("E320",r.Error!.Code); Assert.True(r.NotApplicable); Assert.False(r.MarkedNotPerformed); Assert.Null(r.PropagatedFrom); Assert.Contains("None",r.Notice!);
    }
    [Fact] public void A_reader_of_an_E320_test_gets_E307_naming_it()
    {
        var tests = new[] { Test("{data.p.t.pick.1} != \"None\""),new SuiteTest { Id = "b",Name = "Reader",Formula = "{test.a.result}+1" } };
        var r = SuiteTestEvaluator.EvaluateSuite(tests,Array.Empty<SuiteConstant>(),new Dictionary<string,IReadOnlyDictionary<string,string?>>(),pages:Pages()); Assert.Equal("E307",r[1].Error!.Code); Assert.Equal("Accuracy",r[1].PropagatedFrom); Assert.False(r[1].MarkedNotPerformed);
    }
    [Fact] public void A_marked_test_is_not_evaluated_for_applies()
    {
        var r = SuiteTestEvaluator.Evaluate(Test("broken("),new Dictionary<string,string?>(),Array.Empty<SuiteConstant>(),notPerformed:true,pages:Pages()); Assert.True(r.MarkedNotPerformed); Assert.False(r.NotApplicable); Assert.Null(r.Notice); Assert.Null(r.Error);
    }
    [Fact] public void Empty_choice_in_applies_keeps_the_test_with_a_notice()
    {
        var r = SuiteTestEvaluator.Evaluate(Test("{data.p.t.pick.1} = \"None\""),new Dictionary<string,string?>(),Array.Empty<SuiteConstant>(),pages:Pages(null)); Assert.Equal(TestStatus.Pass,r.Evaluation.Status); Assert.False(r.NotApplicable); Assert.Contains("isn't chosen yet",r.Notice!);
    }
    [Fact] public void Empty_choice_in_a_formula_is_E319_Incomplete()
    {
        var t = Test("1=1"); t.Formula = "cases(1 \"if\" {data.p.t.pick.1} = \"None\", 2 \"otherwise\")"; var r = SuiteTestEvaluator.Evaluate(t,new Dictionary<string,string?>(),Array.Empty<SuiteConstant>(),pages:Pages(null)); Assert.Equal(TestStatus.Incomplete,r.Evaluation.Status); Assert.Equal("E319",r.Error!.Code);
    }
    [Fact] public void Applies_over_a_unit_attribute_and_a_constant()
    {
        var t = Test("{unit.make} = \"Acme\" and {const.enabled} = 1"); t.Formula = "2";
        var unit = new Dictionary<string,UnitAttributeValue> { ["make"] = new("Make",FormulaValue.Of("Acme")) }; var r = SuiteTestEvaluator.Evaluate(t,new Dictionary<string,string?>(),new[] { new SuiteConstant { Id = "enabled",Value = 1 } },unit:unit); Assert.Equal(TestStatus.Pass,r.Evaluation.Status);
    }
    [Fact] public void A_not_in_list_stored_value_equals_a_literal_that_spells_it()
    {
        var r = SuiteTestEvaluator.Evaluate(Test("{data.p.t.pick.1} = \"Legacy\""),new Dictionary<string,string?>(),Array.Empty<SuiteConstant>(),pages:Pages("Legacy")); Assert.False(r.NotApplicable); Assert.Equal(TestStatus.Pass,r.Evaluation.Status);
    }
    [Fact] public void E314_to_E318_make_the_test_Incomplete()
    {
        var t = Test("1=1"); var pages = Pages(); t.Formula = "{data.p.t.x.2}"; Assert.Equal("E318",SuiteTestEvaluator.Evaluate(t,new Dictionary<string,string?>(),Array.Empty<SuiteConstant>(),pages:pages).Error!.Code);
        pages["p"].Cells["empty"] = new() { Label = "Empty" }; t.Formula = "{data.p.empty}"; Assert.Equal("E314",SuiteTestEvaluator.Evaluate(t,new Dictionary<string,string?>(),Array.Empty<SuiteConstant>(),pages:pages).Error!.Code);
    }

    [Fact] public void E320_names_the_choice_in_the_false_branch()
    {
        var pages = Pages(); var table = pages["p"].Tables["t"];
        table.Definition.Columns.Add(new() { Id = "other",Label = "Second filter",Kind = PageColumn.Choice,Items = new() { "None","Al" } }); table.Cells[("other",1)] = new() { Kind = PageColumn.Choice,Label = "Second filter",Text = "None",Value = FormulaValue.Of("None") };
        var t = Test("{data.p.t.pick.1} = \"None\" and {data.p.t.other.1} = \"Al\"");
        var r = SuiteTestEvaluator.Evaluate(t,new Dictionary<string,string?>(),Array.Empty<SuiteConstant>(),pages:pages); Assert.Contains("Second filter",r.Notice!); Assert.True(r.NotApplicable);
    }
}
