using System.Globalization;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.Suites;
internal static class FilledPageExample
{
    internal static PageEntries Entries()
    {
        var e = new PageEntries(); e.Cell("temp","21");
        for (var row=1;row<=4;row++)
        {
            var set = 40+row*20; e.TableCell("exposures","set",row,set.ToString(CultureInfo.InvariantCulture));
            e.TableCell("exposures","kv1",row,(set+0.5).ToString(CultureInfo.InvariantCulture)); e.TableCell("exposures","kv2",row,set.ToString(CultureInfo.InvariantCulture)); e.TableCell("exposures","kv3",row,(set-0.5).ToString(CultureInfo.InvariantCulture));
        }
        return e;
    }
    internal static Dictionary<string,PageSlots> Slots(SuiteDefinition d, PageEntries? entries = null) => d.Pages.ToDictionary(p => p.Id,p => PageSlots.From(p,p.Id == "kvpRun" ? entries ?? Entries() : new()),StringComparer.Ordinal);
}
public class PageFormulaEndToEndTests
{
    [Fact] public void The_D2_example_validates_with_W509_for_extra_and_W510_for_temp_and_ref1()
    {
        var d = SuiteJson.Read(PageFixtures.D2Example).Definition!; var problems = SuiteValidator.Validate(d);
        Assert.Contains(problems,p => p.Code == "W509" && p.Message.Contains("extra")); Assert.Contains(problems,p => p.Code == "W510" && p.Message.Contains("Room temperature")); Assert.Contains(problems,p => p.Code == "W510" && p.Message.Contains("Reference reading")); Assert.DoesNotContain(problems,p => p.Code.StartsWith("F"));
    }
    [Fact] public void The_D2_example_has_no_error_at_publish()
    {
        var d = SuiteJson.Read(PageFixtures.D2Example).Definition!; Assert.DoesNotContain(SuiteValidator.Validate(d,forPublish:true),p => p.Code == "S425" || p.Code is "S414" or "S415" or "S416" or "S422" or "S423");
    }
    [Fact] public void The_D2_example_with_applies_publishes_and_can_be_serialized_as_a_draft()
    {
        var n = JsonNode.Parse(PageFixtures.D2Example)!; n["definition"]!["tests"]![0]!["applies"] = "{data.kvpRun.exposures.filter.1} = \"None\"";
        var read = SuiteJson.Read(n.ToJsonString()); Assert.True(read.Ok); var d = read.Definition!;
        Assert.DoesNotContain(SuiteValidator.Validate(d,forPublish:true),p => p.Code == "S425"); Assert.DoesNotContain(SuiteValidator.Validate(d),p => p.Code == "S425"); Assert.Equal(d.Tests[0].Applies,SuiteDefinition.FromJson(d.ToJson()).Tests[0].Applies);
    }
    [Fact] public void A_filled_kvp_run_evaluates_its_tests()
    {
        var d = PageFixtures.Definition(); var pages = FilledPageExample.Slots(d); var result = SuiteTestEvaluator.EvaluateSuite(d.Tests,d.Constants,new Dictionary<string,IReadOnlyDictionary<string,string?>>(),pages:pages);
        Assert.Equal(TestStatus.Pass,Assert.Single(result).Evaluation.Status); Assert.Equal(0,result[0].StoredValue); Assert.Null(result[0].Error);
    }
    [Fact] public void A_layer_that_removes_a_page_gives_F218_only_in_its_scope()
    {
        var d = PageFixtures.Definition(); d.Overrides.Add(new() { Make = "Removed",Ops = { new() { Op = OverrideOp.RemovePage,Id = "kvpRun" } } });
        Assert.Equal("Removed",Assert.Single(SuiteValidator.Validate(d),p => p.Code == "F218").Scope);
    }
    [Fact] public void applies_false_gives_E320_and_the_reader_E307()
    {
        var d = PageFixtures.Definition(); d.Tests[0].Applies = "{data.kvpRun.exposures.filter.1} != \"None\""; d.Tests.Add(new() { Id = "reader",Name = "Reader",Formula = "{test.kvpAccuracy.result}" });
        var r = SuiteTestEvaluator.EvaluateSuite(d.Tests,d.Constants,new Dictionary<string,IReadOnlyDictionary<string,string?>>(),pages:FilledPageExample.Slots(d)); Assert.Equal("E320",r[0].Error!.Code); Assert.Equal("E307",r[1].Error!.Code);
    }
}
