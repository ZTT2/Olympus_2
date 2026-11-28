using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Xunit;
namespace Olympus_2.Tests.Suites;
public class SuiteResolverPagesTests
{
    private static SuitePage P(string id = "p") => new() { Id = id, Name = id, Tables = { new() { Id = "t", Rows = new() { Labels = new() { "A", "B" } }, Columns = { new() { Id = "x" }, new() { Id = "y" } } } } };
    private static OverrideLayer L(params OverrideOp[] ops) => new() { Make = "Acme", Ops = ops.ToList() };
    private static OverrideOp Patch(string json) => new() { Op = OverrideOp.PatchPage, Id = "p", Set = JsonNode.Parse(json)!.AsObject() };
    [Fact] public void addPage_adds_a_page_for_the_scope()
    {
        var p = P(); var r = SuiteResolver.ResolveLayers(new(), L(new OverrideOp { Op = OverrideOp.AddPage, Page = p }), null);
        Assert.Empty(r.Problems); Assert.Equal("p", Assert.Single(r.Pages).Id); Assert.NotSame(p, r.Pages[0]);
    }
    [Fact] public void removePage_leaves_the_page_out() => Assert.Empty(SuiteResolver.ResolveLayers(new() { Pages = { P() } }, L(new OverrideOp { Op = OverrideOp.RemovePage, Id = "p" }), null).Pages);
    [Fact] public void A_model_layer_patches_a_page_the_make_layer_added()
    {
        var r = SuiteResolver.ResolveLayers(new(), L(new OverrideOp { Op = OverrideOp.AddPage, Page = P() }), L(Patch("{\"name\":\"Changed\"}")));
        Assert.Empty(r.Problems); Assert.Equal("Changed", r.Pages[0].Name);
    }
    [Fact] public void A_repeated_addPage_id_is_S424() => Assert.Contains(SuiteResolver.ResolveLayers(new() { Pages = { P() } }, L(new OverrideOp { Op = OverrideOp.AddPage, Page = P() }), null).Problems, p => p.Code == "S424");
    [Fact] public void Re_adding_a_removed_page_id_is_S424() => Assert.Contains(SuiteResolver.ResolveLayers(new() { Pages = { P() } }, L(new OverrideOp { Op = OverrideOp.RemovePage, Id = "p" }), L(new OverrideOp { Op = OverrideOp.AddPage, Page = P() })).Problems, p => p.Code == "S424");
    [Fact] public void Two_ops_on_one_page_are_S419() => Assert.Contains(SuiteResolver.ResolveLayers(new(), L(new OverrideOp { Op = OverrideOp.AddPage, Page = P() }, new() { Op = OverrideOp.RemovePage, Id = "p" }), null).Problems, p => p.Code == "S419");
    [Fact] public void patchPage_adds_removes_and_reorders_columns()
    {
        var d = new SuiteDefinition { Pages = { P() } };
        var r = SuiteResolver.ResolveLayers(d, L(Patch("""{"tables":{"t":{"columns":{"x":null,"z":{"label":"New","kind":"reading"}},"columnOrder":["z","y"]}}}""")), null);
        Assert.Empty(r.Problems); Assert.Equal(new[] { "z", "y" }, r.Pages[0].Tables[0].Columns.Select(c => c.Id)); Assert.Equal(2, d.Pages[0].Tables[0].Columns.Count);
    }
    [Theory] [InlineData("{\"id\":\"q\"}")] [InlineData("{\"test\":\"a\"}")] [InlineData("{\"tables\":{\"t\":{\"rows\":{\"mode\":\"open\"}}}}")] [InlineData("{\"tables\":{\"t\":{\"columns\":{\"x\":{\"kind\":\"text\"}}}}}")] [InlineData("{\"typo\":1}")]
    public void An_identity_patch_is_S420(string patch) => Assert.Contains(SuiteResolver.ResolveLayers(new() { Pages = { P() } }, L(Patch(patch)), null).Problems, p => p.Code == "S420");
    [Fact] public void A_table_added_without_rows_is_S421() => Assert.Contains(SuiteResolver.ResolveLayers(new() { Pages = { P() } }, L(Patch("{\"tables\":{\"newTable\":{\"columns\":{}}}}")), null).Problems, p => p.Code == "S421");
    [Fact] public void A_patch_of_a_missing_table_is_S418() => Assert.Contains(SuiteResolver.ResolveLayers(new() { Pages = { P() } }, L(Patch("{\"tables\":{\"missing\":null}}")), null).Problems, p => p.Code == "S418");
    [Fact] public void A_removed_owning_test_takes_its_page_without_an_error()
    {
        var d = new SuiteDefinition { Tests = { new() { Id = "a" } }, Pages = { new() { Id = "p", Test = "a" } } };
        var r = SuiteResolver.ResolveLayers(d, L(new OverrideOp { Op = OverrideOp.Remove, Id = "a" }), null); Assert.Empty(r.Pages); Assert.Empty(r.Problems);
        r = SuiteResolver.ResolveLayers(d, L(new OverrideOp { Op = OverrideOp.Remove, Id = "a" }, Patch("{}")), null); Assert.Contains(r.Problems, p => p.Code == "S418");
    }
    [Fact] public void A_page_of_a_test_that_when_leaves_out_is_dropped_without_a_code()
    {
        var d = new SuiteDefinition { Tests = { new() { Id = "a", When = "1 = 2" } }, Pages = { new() { Id = "p", Test = "a" } } };
        Assert.Single(SuiteResolver.ResolveLayers(d, null, null).Pages); var r = SuiteResolver.Resolve(d, null, null); Assert.Empty(r.Pages); Assert.Empty(r.Problems);
    }
    [Fact] public void Resolution_does_not_throw_for_a_bad_patch() => Assert.Contains(SuiteResolver.ResolveLayers(new() { Pages = { P() } }, L(Patch("{\"tables\":false}")), null).Problems, p => p.Code == "S420");

    [Fact] public void patchPage_replaces_labels_defaults_and_items_whole()
    {
        var d = PageFixtures.Definition();
        var patch = new OverrideOp { Op = OverrideOp.PatchPage, Id = "kvpRun", Set = JsonNode.Parse("""{"tables":{"exposures":{"rows":{"labels":["New"]},"columns":{"set":{"defaults":[75]},"filter":{"items":["Cu"],"defaults":["Cu"]}}}}}""")!.AsObject() };
        var r = SuiteResolver.ResolveLayers(d,L(patch),null); Assert.Empty(r.Problems);
        var t = r.Pages[0].Tables[0]; Assert.Equal(new[] { "New" },t.Rows.Labels); Assert.Single(t.Columns[0].Defaults!); Assert.Equal(new[] { "Cu" },t.Columns[4].Items);
        Assert.Equal(4,d.Pages[0].Tables[0].Rows.Labels!.Count);
    }
    [Theory] [InlineData("{\"tables\":{\"fresh\":{\"rows\":{\"mode\":\"fixed\",\"labels\":[\"A\"],\"typo\":1},\"columns\":[{\"id\":\"x\"}]}}}")]
    [InlineData("{\"tables\":{\"t\":{\"columns\":{\"z\":{\"typo\":1}}}}}")]
    public void Unknown_properties_on_added_children_are_S420(string patch) => Assert.Contains(SuiteResolver.ResolveLayers(new() { Pages = { P() } },L(Patch(patch)),null).Problems,p => p.Code == "S420");
    [Fact] public void A_patch_of_a_missing_order_id_is_S418() => Assert.Contains(SuiteResolver.ResolveLayers(new() { Pages = { P() } },L(Patch("{\"tableOrder\":[\"absent\"]}")),null).Problems,p => p.Code == "S418");

    [Fact] public void A_page_patch_accepts_programmatically_created_integer_values()
    {
        var page = P(); page.Tables[0].Columns.Add(new() { Id = "calc", Kind = PageColumn.Calculated, Formula = "1" });
        var patch = new JsonObject { ["tables"] = new JsonObject { ["t"] = new JsonObject { ["columns"] = new JsonObject { ["calc"] = new JsonObject { ["decimals"] = 3 } } } } };
        var r = SuiteResolver.ResolveLayers(new() { Pages = { page } },L(new OverrideOp { Op = OverrideOp.PatchPage, Id = "p", Set = patch }),null);
        Assert.Empty(r.Problems); Assert.Equal(3,r.Pages[0].Tables[0].Columns[2].Decimals);
    }

    [Fact] public void Two_addPage_ops_for_an_existing_id_are_S419_not_S424()
    {
        var r = SuiteResolver.ResolveLayers(new() { Pages = { P() } },L(new OverrideOp { Op = OverrideOp.AddPage, Page = P() },new OverrideOp { Op = OverrideOp.AddPage, Page = P() }),null);
        Assert.Equal("S419",Assert.Single(r.Problems).Code);
    }
    [Fact] public void An_added_child_cannot_replace_its_keyed_identity()
    {
        var r = SuiteResolver.ResolveLayers(new() { Pages = { P() } },L(Patch("{\"cells\":{\"newCell\":{\"id\":\"other\"}}}")),null);
        Assert.Equal("S420",Assert.Single(r.Problems).Code);
    }

    /// <summary>
    /// What a page patch does to a page, pinned for a table of patches (WP-64 characterisation): the page JSON after a patch that
    /// applies, or the code and message of each problem. Covers the allowed keys of each page object type, identity keys, keyed
    /// collections, new children and the order arrays.
    /// </summary>
    [Fact]
    public void Page_patch_outcomes_are_unchanged()
    {
        var patches = new[]
        {
            """{"name":"N"}""", """{"id":"q"}""", """{"test":"a"}""", """{"typo":1}""", """{"tables":false}""", """{"tables":{"t":5}}""",
            """{"tables":{"missing":null}}""", """{"tables":{"fresh":{"id":"x"}}}""", """{"tables":{"fresh":{"columns":{}}}}""",
            """{"tables":{"fresh":{"rows":{"mode":"fixed","labels":["A"]},"columns":{"a":{"label":"A"}}}}}""",
            """{"tables":{"t":{"label":"L","rowLabel":"R","statColumns":["x"]}}}""", """{"tables":{"t":{"rows":{"mode":"open"}}}}""",
            """{"tables":{"t":{"rows":{"typo":1}}}}""", """{"tables":{"t":{"rows":{"labels":["C"],"start":2}}}}""",
            """{"tables":{"t":{"import":{"typo":1}}}}""", """{"tables":{"t":{"import":{"columns":{"x":["X"]},"skipRows":1}}}}""",
            """{"tables":{"t":{"columns":{"x":{"kind":"text"}}}}}""", """{"tables":{"t":{"columns":{"x":{"typo":1}}}}}""",
            """{"tables":{"t":{"columns":{"x":{"items":["a"],"unit":"kV"}}}}}""", """{"tables":{"t":{"columns":{"x":null,"z":{"label":"Z"}}}}}""",
            """{"tables":{"t":{"columns":{"x":{"id":"x"}}}}}""", """{"tables":{"t":{"columnOrder":["y","x"]}}}""",
            """{"tables":{"t":{"columnOrder":["y"]}}}""", """{"tables":{"t":{"columnOrder":"y"}}}""", """{"tables":{"t":{"columnOrder":[1]}}}""",
            """{"tables":{"t":{"tableOrder":["t"]}}}""", """{"cells":{"c":{"label":"C"}}}""", """{"cells":{"c":{"items":["a"]}}}""",
            """{"cells":{"c":{"kind":"calculated","formula":"1"}},"cellOrder":["c"]}""", """{"cellOrder":["absent"]}""", """{"tableOrder":["t","t"]}""",
            """{"cells":{"c":"text"}}""", """{"cells":{"c":{"label":"C"}},"tables":{"t":{"columns":{"x":{"label":"X"}}}},"tableOrder":["t"]}"""
        };
        var text = new System.Text.StringBuilder();
        foreach (var patch in patches)
        {
            var resolved = SuiteResolver.ResolveLayers(new() { Pages = { P() } }, L(Patch(patch)), null);
            text.Append(patch).Append(" => ");
            if (resolved.Problems.Count == 0) text.Append(SuiteJson.PageNode(resolved.Pages.Single()).ToJsonString());
            else text.Append(string.Join(" | ", resolved.Problems.Select(p => p.Code + ": " + p.Message)));
            text.Append('\n');
        }
        Assert.Equal("ECFA05785F5E374E557457D546D7AF88E1F547E50C1B883474FEDA884211FB63",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToString()))));
    }
}
