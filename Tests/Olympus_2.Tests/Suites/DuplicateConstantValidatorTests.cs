using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Suites;

/// <summary>S428 (WP-69, A07-09): a constant id used twice is an error in a draft; a published version that already has one still loads.</summary>
public sealed class DuplicateConstantValidatorTests
{
    private static SuiteDefinition Definition(params string[] constantIds) => new()
    {
        Constants = constantIds.Select((id, i) => new SuiteConstant { Id = id, Value = i + 1 }).ToList(),
        Tests = { new SuiteTest { Id = "a", Name = "A", Formula = "{x} * {const.k}", Decimals = 2, Inputs = { new SuiteInput { Id = "x", Label = "x" } },
            Limits = new SuiteLimits { Max = "10" } } }
    };

    [Fact]
    public void A_repeated_constant_id_is_S428()
    {
        var problem = Assert.Single(SuiteValidator.Validate(Definition("k", "k")), p => p.Code == "S428");
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
        Assert.Equal("base", problem.Scope);
        Assert.Contains("'k'", problem.Message);
        Assert.Single(SuiteValidator.Validate(Definition("k", "K")), p => p.Code == "S428");   // as the suite file reader, case is ignored
        Assert.Single(SuiteValidator.Validate(Definition("k", "k", "k"), forPublish: true), p => p.Code == "S428");
    }

    [Fact]
    public void Distinct_constant_ids_are_not_S428()
    {
        Assert.DoesNotContain(SuiteValidator.Validate(Definition("k", "m")), p => p.Code == "S428");
    }

    [Fact]
    public void A_stored_version_with_a_repeated_constant_still_loads_and_resolves()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        SignInAsAdmin(db);
        var suite = SuiteManager.GetSuites().First();
        var draft = SuiteManager.CreateDraft(suite.Id, null, replaceExistingDraft: true);
        SuiteManager.SaveDraft(draft.Id, Definition("k", "k"));
        Olympus_2.Data.Db.Execute("UPDATE TestSuiteVersions SET State = 'Published' WHERE ID = $id", ("$id", draft.Id));

        var version = SuiteManager.GetVersion(draft.Id)!;
        var session = new TestSession { UnitId = 1, UnitType = "CT", Status = TestSession.Complete, FormulaRules = null, SuiteVersionId = version.Id };
        var resolved = ReleaseManager.AssignmentFor(session)!.Resolved!;

        Assert.Equal(SuiteStates.Published, version.State);
        Assert.Equal(2, resolved.Constants.Count);
        var result = SuiteTestEvaluator.EvaluateSuite(resolved.TestList, resolved.Constants,
            new Dictionary<string, IReadOnlyDictionary<string, string?>> { ["a"] = new Dictionary<string, string?> { ["x"] = "2" } }, rules: session.Rules).Single();
        Assert.Equal(2, result.StoredValue);   // the first k (1) in a test formula, under both rules
    }
}
