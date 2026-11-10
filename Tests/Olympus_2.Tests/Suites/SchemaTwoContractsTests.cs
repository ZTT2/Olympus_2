using System.Globalization;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>Schema-2 contracts of Stage B step 2: Recorded in the overall result, reading keys, id sets, the snapshot column, the format.</summary>
public class SchemaTwoContractsTests
{
    // ------------------------------------------------------------------ Overall with Recorded

    [Fact]
    public void Overall_fails_when_any_test_failed_even_with_recorded_results()
        => Assert.Equal(TestStatus.Fail, TestStatus.Overall(new[] { TestStatus.Recorded, TestStatus.Fail, TestStatus.Pass }));

    [Fact]
    public void Overall_is_incomplete_when_any_test_is_incomplete_even_with_recorded_results()
    {
        Assert.Equal(TestStatus.Incomplete, TestStatus.Overall(new[] { TestStatus.Recorded, TestStatus.Incomplete }));
        Assert.Equal(TestStatus.Incomplete, TestStatus.Overall(new string?[] { TestStatus.Recorded, null }));
    }

    [Fact]
    public void Overall_passes_with_one_recorded_result_and_nothing_else_counting()
    {
        Assert.Equal(TestStatus.Pass, TestStatus.Overall(new[] { TestStatus.Recorded }));
        Assert.Equal(TestStatus.Pass, TestStatus.Overall(new[] { TestStatus.Recorded, TestStatus.NotPerformed }));
        Assert.Equal(TestStatus.Pass, TestStatus.Overall(new[] { TestStatus.Recorded, TestStatus.Pass }));
    }

    [Fact]
    public void Overall_is_incomplete_when_nothing_passed_or_was_recorded()
    {
        Assert.Equal(TestStatus.Incomplete, TestStatus.Overall(new[] { TestStatus.NotPerformed }));
        Assert.Equal(TestStatus.Incomplete, TestStatus.Overall(Array.Empty<string?>()));
    }

    // ------------------------------------------------------------------ reading keys

    [Fact]
    public void Keys_are_the_plain_id_for_a_single_reading_and_id_hash_n_for_a_multi_reading_input()
    {
        Assert.Equal("kvp#3", ReadingKeys.Key("kvp", 3));
        Assert.Equal("kvp", ReadingKeys.Key(new SuiteInput { Id = "kvp" }, 1));
        Assert.Equal("kvp#2", ReadingKeys.Key(new SuiteInput { Id = "kvp", Readings = "3" }, 2));
        Assert.Equal("kvp:target", ReadingKeys.TargetKey("kvp"));
    }

    [Fact]
    public void TryParse_splits_keys_and_rejects_targets_and_bad_indexes()
    {
        Assert.True(ReadingKeys.TryParse("kvp", out var id, out var index));
        Assert.Equal(("kvp", 1), (id, index));
        Assert.True(ReadingKeys.TryParse("kvp#12", out id, out index));
        Assert.Equal(("kvp", 12), (id, index));
        Assert.False(ReadingKeys.TryParse("kvp:target", out _, out _));
        Assert.False(ReadingKeys.TryParse("kvp#0", out _, out _));
        Assert.False(ReadingKeys.TryParse("kvp#x", out _, out _));
        Assert.False(ReadingKeys.TryParse("#2", out _, out _));
        Assert.False(ReadingKeys.TryParse("", out _, out _));
    }

    [Fact]
    public void An_open_ended_input_counts_up_to_the_highest_index_with_a_value_and_keeps_holes_null()
    {
        var input = new SuiteInput { Id = "r", Readings = "n" };
        var values = new Dictionary<string, string?> { ["r#1"] = "1.0", ["r#4"] = "4.0", ["r#6"] = " ", ["r#2:target"] = "9" };

        var list = ReadingKeys.ReadList(input, values);

        Assert.Equal(new string?[] { "1.0", null, null, "4.0" }, list);
        Assert.Empty(ReadingKeys.ReadList(input, new Dictionary<string, string?>()));
    }

    [Fact]
    public void A_fixed_count_input_gives_exactly_that_many_slots()
    {
        var input = new SuiteInput { Id = "r", Readings = "3" };
        var values = new Dictionary<string, string?> { ["r#2"] = "2.0", ["r#5"] = "5.0" };

        Assert.Equal(new string?[] { null, "2.0", null }, ReadingKeys.ReadList(input, values));
    }

    [Fact]
    public void A_single_reading_input_gives_one_slot_from_the_plain_key()
    {
        var input = new SuiteInput { Id = "r" };
        Assert.Equal(new string?[] { "7" }, ReadingKeys.ReadList(input, new Dictionary<string, string?> { ["r"] = "7" }));
        Assert.Equal(new string?[] { null }, ReadingKeys.ReadList(input, new Dictionary<string, string?>()));
    }

    [Fact]
    public void Reading_numbers_parse_invariantly_under_a_comma_decimal_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(12.5, ReadingKeys.ParseNumber("12.5"));
            Assert.Null(ReadingKeys.ParseNumber("12,5"));                // a comma is never read as a decimal mark
            Assert.Null(ReadingKeys.ParseNumber("abc"));
            Assert.Null(ReadingKeys.ParseNumber(null));
            Assert.Equal(2, new SuiteInput { Readings = "2" }.FixedReadingCount);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void Input_reading_rules_default_to_one_reading()
    {
        var single = new SuiteInput();
        Assert.Equal("1", single.ReadingRule);
        Assert.False(single.IsMultiReading);
        Assert.Equal(1, single.FixedReadingCount);

        var open = new SuiteInput { Readings = "n" };
        Assert.True(open.IsMultiReading);
        Assert.True(open.IsOpenEnded);
        Assert.Null(open.FixedReadingCount);
    }

    // ------------------------------------------------------------------ id sets

    private static ResolvedSuite SuiteOf(params SuiteTest[] tests) =>
        new() { Tests = tests.Select(t => new ResolvedTest(t, ResolvedOrigin.Base)).ToList() };

    [Fact]
    public void IdsOf_is_the_id_followed_by_its_previous_ids()
    {
        var suite = SuiteOf(new SuiteTest { Id = "kvpAccuracy", PreviousIds = new List<string> { "kvp", "kvpOld" } });
        Assert.Equal(new[] { "kvpAccuracy", "kvp", "kvpOld" }, suite.IdsOf("kvpAccuracy"));
    }

    [Fact]
    public void IdsOf_is_just_the_id_without_previous_ids_or_for_an_unknown_test()
    {
        var suite = SuiteOf(new SuiteTest { Id = "a" }, new SuiteTest { Id = "b", PreviousIds = new List<string>() });
        Assert.Equal(new[] { "a" }, suite.IdsOf("a"));
        Assert.Equal(new[] { "b" }, suite.IdsOf("b"));
        Assert.Equal(new[] { "zzz" }, suite.IdsOf("zzz"));
        Assert.Empty(suite.Notices);
    }

    // ------------------------------------------------------------------ the column

    [Fact]
    public void An_older_TestSessions_table_gains_UnitAttributes_and_keeps_its_rows()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        var id = AddSession("CT");
        Assert.False(HasColumn(db, "TestSessions", "UnitAttributes"));

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.True(HasColumn(db, "TestSessions", "UnitAttributes"));
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {id} AND UnitAttributes IS NULL"));
    }

    // ------------------------------------------------------------------ the format

    [Fact]
    public void An_input_and_a_test_with_no_schema_2_values_write_none_of_the_new_names()
    {
        var definition = new SuiteDefinition
        {
            Constants = { new SuiteConstant { Id = "c", Value = 1 } },
            Tests = { new SuiteTest { Id = "t", Name = "T", Inputs = { new SuiteInput { Id = "i", Label = "I" } } } }
        };

        var json = definition.ToJson();

        foreach (var name in new[] { "readings", "symbol", "dicom", "when", "previousIds", "informational", "isInformational", "readingRule", "isMultiReading", "isOpenEnded", "fixedReadingCount" })
            Assert.DoesNotContain($"\"{name}\"", json);
    }

    [Fact]
    public void Schema_2_values_round_trip_and_the_dicom_object_is_kept_unchanged()
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "t", When = "{unit.maxKvp} > 100", PreviousIds = new List<string> { "old" }, Kind = SuiteTest.Informational,
                    Inputs = { new SuiteInput { Id = "i", Readings = "n", Symbol = "x_1", Dicom = new JsonObject { ["tag"] = "0018,0060" } } }
                }
            }
        };

        var back = SuiteDefinition.FromJson(definition.ToJson()).Tests[0];

        Assert.True(back.IsInformational);
        Assert.Equal("{unit.maxKvp} > 100", back.When);
        Assert.Equal(new[] { "old" }, back.PreviousIds);
        Assert.Equal("n", back.Inputs[0].Readings);
        Assert.Equal("x_1", back.Inputs[0].Symbol);
        Assert.Equal("0018,0060", back.Inputs[0].Dicom!["tag"]!.GetValue<string>());
    }
}
