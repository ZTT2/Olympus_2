using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Suites;

/// <summary>The test library: save, list, get, rename, update, delete, independent copies into a suite, and the administrator rule (spec §8.4).</summary>
public sealed class TestLibraryTests : IDisposable
{
    private readonly TestDatabase _db;

    public TestLibraryTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static SuiteTest CoefficientTest(string id = "cc", string formula = "{x.cov} times 100") => new()
    {
        Id = id,
        Name = "Coefficient of variation",
        Section = "Uniformity",
        Formula = formula,
        Decimals = 1,
        Inputs = { new SuiteInput { Id = "x", Label = "Reading", Readings = "n" } },
        Limits = new SuiteLimits { Max = "2" }
    };

    [Fact]
    public void Save_then_get_round_trips_the_name_formula_and_inputs()
    {
        var id = TestLibrary.Save("CC test", "CT", CoefficientTest());

        var entry = TestLibrary.Get(id);
        Assert.NotNull(entry);
        Assert.Equal("CC test", entry.Name);
        Assert.Equal("CT", entry.Modality);
        Assert.Equal("cc", entry.Test.Id);
        Assert.Equal("{x.cov} times 100", entry.Test.Formula);
        Assert.Equal("Coefficient of variation", entry.Test.Name);
        Assert.Equal(1, entry.Test.Decimals);
        var input = Assert.Single(entry.Test.Inputs);
        Assert.Equal("x", input.Id);
        Assert.Equal("Reading", input.Label);
        Assert.Equal("n", input.Readings);
        Assert.Equal("2", entry.Test.Limits!.Max);
        Assert.Equal("Admin", entry.ModifiedBy);
        Assert.NotNull(entry.ModifiedDate);
        Assert.Null(TestLibrary.Get(999_999));
    }

    [Fact]
    public void Save_refuses_an_empty_name_and_allows_duplicate_names()
    {
        Assert.Throws<ArgumentException>(() => TestLibrary.Save("  ", null, CoefficientTest()));
        var first = TestLibrary.Save("Same", null, CoefficientTest());
        var second = TestLibrary.Save("Same", null, CoefficientTest());
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void List_filters_by_modality_and_includes_entries_with_no_modality()
    {
        TestLibrary.Save("Alpha", "CT", CoefficientTest());
        TestLibrary.Save("Beta", null, CoefficientTest());
        TestLibrary.Save("Gamma", "MRI", CoefficientTest());

        Assert.Equal(new[] { "Alpha", "Beta" }, TestLibrary.List("CT").Select(e => e.Name));
        Assert.Equal(new[] { "Beta", "Gamma" }, TestLibrary.List("MRI").Select(e => e.Name));
        Assert.Equal(new[] { "Alpha", "Beta", "Gamma" }, TestLibrary.List().Select(e => e.Name));
    }

    [Fact]
    public void Rename_changes_only_the_name()
    {
        var id = TestLibrary.Save("Old name", "CT", CoefficientTest());

        TestLibrary.Rename(id, "New name");

        var entry = TestLibrary.Get(id)!;
        Assert.Equal("New name", entry.Name);
        Assert.Equal("CT", entry.Modality);
        Assert.Equal("{x.cov} times 100", entry.Test.Formula);
    }

    [Fact]
    public void Update_replaces_the_name_modality_and_test()
    {
        var id = TestLibrary.Save("Before", "CT", CoefficientTest());

        TestLibrary.Update(id, "After", "MRI", CoefficientTest(formula: "{x.average}"));

        var entry = TestLibrary.Get(id)!;
        Assert.Equal("After", entry.Name);
        Assert.Equal("MRI", entry.Modality);
        Assert.Equal("{x.average}", entry.Test.Formula);
    }

    [Fact]
    public void Delete_removes_the_entry_and_a_second_delete_is_refused()
    {
        var id = TestLibrary.Save("Gone", null, CoefficientTest());

        TestLibrary.Delete(id);

        Assert.Null(TestLibrary.Get(id));
        Assert.Throws<InvalidOperationException>(() => TestLibrary.Delete(id));
    }

    [Fact]
    public void Copy_into_keeps_the_id_when_free_and_appends_numbers_when_taken()
    {
        var id = TestLibrary.Save("CC", null, CoefficientTest("cc"));
        var draft = new SuiteDefinition();

        var first = TestLibrary.CopyInto(id, draft);
        Assert.Equal("cc", first.Id);
        draft.Tests.Add(first);

        var second = TestLibrary.CopyInto(id, draft);
        Assert.Equal("cc_2", second.Id);
        draft.Tests.Add(second);

        var third = TestLibrary.CopyInto(id, draft);
        Assert.Equal("cc_3", third.Id);
    }

    [Fact]
    public void Copy_into_treats_ids_case_insensitively()
    {
        var id = TestLibrary.Save("CC", null, CoefficientTest("cc"));
        var draft = new SuiteDefinition { Tests = { CoefficientTest("CC") } };

        Assert.Equal("cc_2", TestLibrary.CopyInto(id, draft).Id);
    }

    [Fact]
    public void An_edited_copy_does_not_change_the_library_entry()
    {
        var id = TestLibrary.Save("Independent", "CT", CoefficientTest());
        var draft = new SuiteDefinition();

        var copy = TestLibrary.CopyInto(id, draft);
        copy.Formula = "changed";
        copy.Inputs[0].Label = "changed";
        copy.Limits!.Max = "9";

        var entry = TestLibrary.Get(id)!;
        Assert.Equal("{x.cov} times 100", entry.Test.Formula);
        Assert.Equal("Reading", entry.Test.Inputs[0].Label);
        Assert.Equal("2", entry.Test.Limits!.Max);
    }

    [Fact]
    public void Copy_into_a_missing_entry_throws_a_readable_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => TestLibrary.CopyInto(424_242, new SuiteDefinition()));
        Assert.Contains("424242", ex.Message);
    }

    [Fact]
    public void Writes_by_a_non_administrator_are_refused_and_change_nothing()
    {
        var id = TestLibrary.Save("Kept", "CT", CoefficientTest());
        var physicist = UserManager.GetUser(UserManager.AddUser(new User { Username = "phys", FirstName = "Pat", AccessLevel = AccessLevels.Physicist }, "phys-pass"))!;
        GlobalConfig.currentUser = physicist;

        Assert.Throws<UnauthorizedAccessException>(() => TestLibrary.Save("Nope", null, CoefficientTest()));
        Assert.Throws<UnauthorizedAccessException>(() => TestLibrary.Rename(id, "Nope"));
        Assert.Throws<UnauthorizedAccessException>(() => TestLibrary.Update(id, "Nope", null, CoefficientTest()));
        Assert.Throws<UnauthorizedAccessException>(() => TestLibrary.Delete(id));

        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        Assert.Equal("Kept", TestLibrary.Get(id)!.Name);
        Assert.Single(TestLibrary.List());
    }
}
