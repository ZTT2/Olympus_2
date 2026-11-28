using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Xunit;
namespace Olympus_2.Tests.Suites;

public class DerivePageTests
{
    private static readonly string[] TableIds = { "t1", "t2", "t3" };
    private static readonly string[] ColumnIds = { "a", "b", "c", "d", "e" };
    private static readonly string[] CellIds = { "c1", "c2", "c3" };
    private static readonly string[] Words = { "Alpha", "Beta", "Gamma", "Delta" };

    // Identity is a function of the id, so two independent pages never disagree on kind or rows.mode.
    private static string KindOf(string columnId) => columnId switch
    {
        "c" => PageColumn.Choice, "d" => PageColumn.Text, "e" => PageColumn.Calculated, _ => PageColumn.Reading
    };

    private static T? Pick<T>(Random r, params T[] values) where T : class => r.Next(3) == 0 ? null : values[r.Next(values.Length)];

    private static List<T> Subset<T>(Random r, T[] pool) => pool.Where(_ => r.Next(2) == 0).OrderBy(_ => r.Next()).ToList();

    private static SuitePage Generate(Random r)
    {
        var page = new SuitePage { Id = "p", Name = Words[r.Next(Words.Length)], Test = "tx" };
        foreach (var tableId in Subset(r, TableIds))
        {
            var open = tableId == "t2";
            var table = new PageTable
            {
                Id = tableId, Label = Pick(r, Words), RowLabel = Pick(r, "Row", "Technique"),
                Rows = open
                    ? new PageRows { Mode = PageRows.Open, Start = r.Next(2) == 0 ? null : r.Next(1, 4), MaxRows = r.Next(2) == 0 ? null : r.Next(4, 9) }
                    : new PageRows { Mode = PageRows.Fixed, Labels = r.Next(4) == 0 ? null : Subset(r, Words) },
                StatColumns = r.Next(2) == 0 ? null : Subset(r, ColumnIds)
            };
            if (r.Next(3) == 0)
                table.Import = new PageImport { Columns = new() { ["a"] = new() { Words[r.Next(Words.Length)] } }, RowHeader = Pick(r, "Row", "Name"), SkipRows = r.Next(2) == 0 ? null : r.Next(3) };
            foreach (var columnId in Subset(r, ColumnIds))
            {
                var kind = KindOf(columnId);
                var column = new PageColumn { Id = columnId, Kind = kind, Label = Pick(r, Words), Unit = Pick(r, "kV", "mGy"), Decimals = r.Next(2) == 0 ? null : r.Next(4) };
                if (kind == PageColumn.Calculated) column.Formula = Pick(r, "{a} times 2", "{b}");
                if (kind == PageColumn.Reading && r.Next(2) == 0) column.Defaults = Enumerable.Range(0, r.Next(1, 4)).Select(_ => (JsonNode?)JsonValue.Create(r.Next(100))).ToList();
                if (kind == PageColumn.Choice)
                {
                    column.Items = Subset(r, Words);
                    if (r.Next(2) == 0) column.Defaults = column.Items.Select(i => (JsonNode?)JsonValue.Create(i)).ToList();
                }
                table.Columns.Add(column);
            }
            page.Tables.Add(table);
        }
        foreach (var cellId in Subset(r, CellIds))
            page.Cells.Add(new PageCell { Id = cellId, Label = Pick(r, Words), Unit = Pick(r, "kV", "mGy"), Decimals = r.Next(2) == 0 ? null : r.Next(4), Demo = r.Next(2) == 0 ? null : r.Next(50) });
        return page;
    }

    private static string Text(SuitePage page) => SuiteJson.PageNode(page).ToJsonString();

    private static OverrideLayer Layer(OverrideOp op) => new() { Make = "Acme", Ops = { op } };

    private static SuitePage? Resolve(SuitePage? basePage, OverrideOp? op)
    {
        var definition = new SuiteDefinition();
        if (basePage is not null) definition.Pages.Add(TestPageCopier.Clone(basePage));
        var resolved = op is null ? SuiteResolver.ResolveLayers(definition, null, null) : SuiteResolver.ResolveLayers(definition, Layer(op), null);
        Assert.Empty(resolved.Problems);
        return resolved.Pages.SingleOrDefault();
    }

    private static SuitePage Sample() => new()
    {
        Id = "p", Name = "Page", Test = "tx",
        Tables =
        {
            new PageTable
            {
                Id = "t", Label = "Table", Rows = new PageRows { Labels = new() { "A", "B" } },
                Columns =
                {
                    new PageColumn { Id = "x", Label = "X", Unit = "kV" },
                    new PageColumn { Id = "y", Label = "Y", Unit = "kV" },
                    new PageColumn { Id = "z", Label = "Z", Unit = "kV" }
                }
            }
        },
        Cells = { new PageCell { Id = "temp", Label = "Temperature" } }
    };

    private static bool HasKey(JsonNode? node, params string[] keys) => node switch
    {
        JsonObject o => o.Any(p => keys.Contains(p.Key) || HasKey(p.Value, keys)),
        JsonArray a => a.Any(n => HasKey(n, keys)),
        _ => false
    };

    [Fact]
    public void Resolving_the_base_plus_the_derived_op_gives_the_edited_page_for_generated_pairs()
    {
        var r = new Random(20261110);
        var kinds = new HashSet<string>();
        for (var i = 0; i < 400; i++)
        {
            var basePage = r.Next(6) == 0 ? null : Generate(r);
            var edited = r.Next(6) == 0 ? null : Generate(r);
            var op = OverrideOpBuilder.DerivePage(basePage, edited);
            if (basePage is null && edited is null) { Assert.Null(op); continue; }
            if (basePage is null) Assert.Equal(OverrideOp.AddPage, op!.Op);
            else if (edited is null) Assert.Equal(OverrideOp.RemovePage, op!.Op);
            else if (Text(basePage) == Text(edited)) { Assert.Null(op); }
            else Assert.Equal(OverrideOp.PatchPage, op!.Op);
            if (op is not null) kinds.Add(op.Op);
            var resolved = Resolve(basePage, op);
            if (edited is null) Assert.Null(resolved);
            else Assert.Equal(Text(edited), Text(resolved!));
        }
        Assert.Equal(3, kinds.Count);
    }

    [Fact]
    public void Equal_pages_give_no_op_and_the_op_does_not_share_objects_with_the_edit()
    {
        Assert.Null(OverrideOpBuilder.DerivePage(Sample(), Sample()));
        var edited = Sample();
        var add = OverrideOpBuilder.DerivePage(null, edited)!;
        Assert.NotSame(edited, add.Page);
    }

    [Fact]
    public void A_change_to_one_column_gives_a_patch_for_that_column_alone()
    {
        var edited = Sample(); edited.Tables[0].Columns[1].Unit = "mGy";
        var op = OverrideOpBuilder.DerivePage(Sample(), edited)!;
        Assert.Equal("p", op.Id);
        Assert.Equal("""{"tables":{"t":{"columns":{"y":{"unit":"mGy"}}}}}""", op.Set!.ToJsonString());
        Assert.Equal(Text(edited), Text(Resolve(Sample(), op)!));
    }

    [Fact]
    public void A_change_to_the_row_labels_gives_the_whole_labels_array()
    {
        var edited = Sample(); edited.Tables[0].Rows.Labels = new() { "A", "B", "C" };
        var op = OverrideOpBuilder.DerivePage(Sample(), edited)!;
        Assert.Equal("""{"tables":{"t":{"rows":{"labels":["A","B","C"]}}}}""", op.Set!.ToJsonString());
        Assert.Equal(Text(edited), Text(Resolve(Sample(), op)!));
    }

    [Fact]
    public void Removed_ids_are_null_added_ids_are_keyed_and_order_arrays_appear_only_when_the_order_changed()
    {
        var edited = Sample();
        edited.Tables[0].Columns.RemoveAt(0);
        edited.Tables[0].Columns.Add(new PageColumn { Id = "w", Label = "W" });
        edited.Cells.Clear();
        var op = OverrideOpBuilder.DerivePage(Sample(), edited)!;
        var table = op.Set!["tables"]!["t"]!.AsObject();
        Assert.Null(table["columns"]!["x"]);
        Assert.True(table["columns"]!.AsObject().ContainsKey("x"));
        Assert.Equal("W", (string?)table["columns"]!["w"]!["label"]);
        Assert.False(table.ContainsKey("columnOrder"));
        Assert.True(op.Set.AsObject().ContainsKey("cells") && op.Set["cells"]!["temp"] is null);
        Assert.False(op.Set.ContainsKey("cellOrder") || op.Set.ContainsKey("tableOrder"));
        Assert.Equal(Text(edited), Text(Resolve(Sample(), op)!));

        var moved = Sample(); moved.Tables[0].Columns.Reverse();
        var moveOp = OverrideOpBuilder.DerivePage(Sample(), moved)!;
        Assert.Equal("""{"tables":{"t":{"columnOrder":["z","y","x"]}}}""", moveOp.Set!.ToJsonString());
        Assert.Equal(Text(moved), Text(Resolve(Sample(), moveOp)!));
    }

    [Fact]
    public void Identity_fields_never_appear_in_a_patch_and_an_identity_change_is_refused()
    {
        var edited = Sample();
        edited.Name = "Renamed"; edited.Tables[0].Label = "Other"; edited.Tables[0].Rows.Start = 2; edited.Tables[0].Columns[0].Label = "Changed"; edited.Cells[0].Unit = "mGy";
        var op = OverrideOpBuilder.DerivePage(Sample(), edited)!;
        Assert.False(HasKey(op.Set, "id", "test", "kind", "mode"));

        var kind = Sample(); kind.Tables[0].Columns[0].Kind = PageColumn.Text;
        Assert.Throws<InvalidOperationException>(() => OverrideOpBuilder.DerivePage(Sample(), kind));
        var mode = Sample(); mode.Tables[0].Rows.Mode = PageRows.Open;
        Assert.Throws<InvalidOperationException>(() => OverrideOpBuilder.DerivePage(Sample(), mode));
        var owner = Sample(); owner.Test = "other";
        Assert.Throws<InvalidOperationException>(() => OverrideOpBuilder.DerivePage(Sample(), owner));
        var id = Sample(); id.Id = "q";
        Assert.Throws<InvalidOperationException>(() => OverrideOpBuilder.DerivePage(Sample(), id));
    }

    [Fact]
    public void Revert_To_Base_on_a_column_returns_the_base_column_and_keeps_the_other_changes()
    {
        var edited = Sample();
        edited.Name = "Renamed"; edited.Tables[0].Label = "Other";
        edited.Tables[0].Columns[0].Label = "X changed"; edited.Tables[0].Columns[1].Unit = "mGy";
        var dropped = PageRevert.Drop(edited, Sample(), new PageItemPath("p", "t", "x"));
        Assert.Equal("X", dropped.Tables[0].Columns[0].Label);
        Assert.Equal("mGy", dropped.Tables[0].Columns[1].Unit);
        Assert.Equal("Other", dropped.Tables[0].Label);
        Assert.Equal("Renamed", dropped.Name);
        Assert.Equal("X changed", edited.Tables[0].Columns[0].Label);

        var op = OverrideOpBuilder.DerivePage(Sample(), dropped)!;
        Assert.False(HasKey(op.Set!["tables"]!["t"]!["columns"], "x"));
        Assert.Equal(Text(dropped), Text(Resolve(Sample(), op)!));
    }

    [Fact]
    public void Revert_To_Base_restores_a_removed_column_a_table_and_the_whole_page_and_drops_an_added_column()
    {
        var edited = Sample();
        edited.Tables[0].Columns.RemoveAt(1);
        edited.Tables[0].Columns.Add(new PageColumn { Id = "w" });
        var restored = PageRevert.Drop(edited, Sample(), new PageItemPath("p", "t", "y"));
        Assert.Equal(new[] { "x", "y", "z", "w" }, restored.Tables[0].Columns.Select(c => c.Id));
        var withoutAdded = PageRevert.Drop(edited, Sample(), new PageItemPath("p", "t", "w"));
        Assert.Equal(new[] { "x", "z" }, withoutAdded.Tables[0].Columns.Select(c => c.Id));

        edited.Tables.Clear(); edited.Cells[0].Label = "Changed";
        Assert.Equal("t", Assert.Single(PageRevert.Drop(edited, Sample(), new PageItemPath("p", "t")).Tables).Id);
        Assert.Equal("Temperature", PageRevert.Drop(edited, Sample(), new PageItemPath("p", null, "temp")).Cells[0].Label);
        Assert.Null(OverrideOpBuilder.DerivePage(Sample(), PageRevert.Drop(edited, Sample(), new PageItemPath("p"))));
    }

    /// <summary>
    /// The stored text of every derived page op (addPage, removePage, patchPage with keyed tables, cells and columns, new children,
    /// removed children and order arrays) and the message of every refused identity change, for generated pairs. Page ops are stored
    /// override JSON, so this text is pinned (WP-64 characterisation).
    /// </summary>
    [Fact]
    public void Stored_page_op_text_for_generated_pairs_is_unchanged()
    {
        var r = new Random(20261127);
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < 500; i++)
        {
            var basePage = r.Next(8) == 0 ? null : Generate(r);
            var edited = r.Next(8) == 0 ? null : Generate(r);
            if (edited is not null && r.Next(15) == 0) edited.Test = "other";
            if (edited is not null && r.Next(15) == 0 && edited.Tables.FirstOrDefault()?.Columns.FirstOrDefault() is { } column) column.Kind = PageColumn.Text;
            if (edited is not null && r.Next(15) == 0 && edited.Tables.FirstOrDefault() is { } table) table.Rows.Mode = table.Rows.Mode == PageRows.Open ? PageRows.Fixed : PageRows.Open;
            try
            {
                var op = OverrideOpBuilder.DerivePage(basePage, edited);
                if (op is null) { text.Append("none\n"); continue; }
                var stored = new SuiteDefinition { Overrides = { new OverrideLayer { Make = "M", Ops = { op } } } };
                text.Append(stored.ToJson()).Append('\n');
            }
            catch (InvalidOperationException ex)
            {
                text.Append("refused: ").Append(ex.Message).Append('\n');
            }
        }
        Assert.Equal("A02E687E93C4CD7A3FF11DA9733EB50D9B9A2B921A4A070A0A16C962CE05C784", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToString()))));
    }
}
