using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>Session variables in a report block's <c>when</c> (Stage D spec §3.3).</summary>
public class SessionVariableTests
{
    private static FormulaScope SessionScope()
    {
        var scope = new FormulaScope();
        scope.Session["overall"] = FormulaValue.Of("Fail");
        scope.Session["testType"] = FormulaValue.Of("Acceptance");
        scope.Session["status"] = FormulaValue.Of("Signed");
        scope.Session["failCount"] = FormulaValue.Of(2.0);
        scope.Session["passCount"] = FormulaValue.Of(5.0);
        scope.Session["recordedCount"] = FormulaValue.Of(7.0);
        scope.Session["imageCount"] = FormulaValue.Of(3.0);
        scope.Session["instrumentCount"] = FormulaValue.Of(1.0);
        scope.Session["isRetest"] = FormulaValue.Of(false);
        scope.Session["isSigned"] = FormulaValue.Of(true);
        scope.Session["hasNotes"] = FormulaValue.Of(false);
        return scope;
    }

    [Theory]
    [InlineData("overall", "{session.overall} = \"Fail\"")]
    [InlineData("testType", "{session.testType} = \"Acceptance\"")]
    [InlineData("status", "{session.status} = \"Signed\"")]
    [InlineData("failCount", "{session.failCount} = 2")]
    [InlineData("passCount", "{session.passCount} = 5")]
    [InlineData("recordedCount", "{session.recordedCount} = 7")]
    [InlineData("imageCount", "{session.imageCount} = 3")]
    [InlineData("instrumentCount", "{session.instrumentCount} = 1")]
    [InlineData("isRetest", "not {session.isRetest}")]
    [InlineData("isSigned", "{session.isSigned}")]
    [InlineData("hasNotes", "not {session.hasNotes}")]
    public void Each_variable_validates_and_reads(string name, string formula)
    {
        Assert.Contains(name, formula);
        var check = FormulaValidator.ValidateBlockWhen(formula);
        Assert.True(check.Ok, string.Join("; ", check.Errors));
        var result = FormulaEvaluator.EvaluateBlockWhen(formula, SessionScope());
        Assert.True(result.Ok, result.Error?.ToString());
        Assert.True(result.Value!.Value.IsBoolean);
        Assert.True(result.Value!.Value.Boolean);
    }

    [Fact]
    public void Text_comparison_is_true_and_false()
    {
        var scope = SessionScope();
        Assert.True(FormulaEvaluator.EvaluateBlockWhen("{session.overall} = \"Fail\"", scope).Value!.Value.Boolean);
        scope.Session["overall"] = FormulaValue.Of("Pass");
        var result = FormulaEvaluator.EvaluateBlockWhen("{session.overall} = \"Fail\"", scope);
        Assert.True(result.Ok);
        Assert.False(result.Value!.Value.Boolean);
    }

    [Fact]
    public void Number_comparison_reads_the_count()
    {
        var scope = SessionScope();
        Assert.True(FormulaEvaluator.EvaluateBlockWhen("{session.failCount} > 0", scope).Value!.Value.Boolean);
        scope.Session["failCount"] = FormulaValue.Of(0.0);
        Assert.False(FormulaEvaluator.EvaluateBlockWhen("{session.failCount} > 0", scope).Value!.Value.Boolean);
    }

    [Fact]
    public void A_boolean_variable_is_a_whole_formula_and_not_negates_it()
    {
        var scope = SessionScope();
        Assert.True(FormulaValidator.ValidateBlockWhen("{session.isSigned}").Ok);
        Assert.True(FormulaEvaluator.EvaluateBlockWhen("{session.isSigned}", scope).Value!.Value.Boolean);
        Assert.True(FormulaValidator.ValidateBlockWhen("not {session.hasNotes}").Ok);
        Assert.True(FormulaEvaluator.EvaluateBlockWhen("not {session.hasNotes}", scope).Value!.Value.Boolean);
        scope.Session["hasNotes"] = FormulaValue.Of(true);
        Assert.False(FormulaEvaluator.EvaluateBlockWhen("not {session.hasNotes}", scope).Value!.Value.Boolean);
    }

    [Fact]
    public void Unknown_session_variable_is_reported_by_name()
    {
        var check = FormulaValidator.ValidateBlockWhen("{session.fails} > 0");
        Assert.False(check.Ok);
        Assert.Contains(check.Errors, e => e.Message == "Unknown variable {session.fails}");
    }

    [Fact]
    public void A_formula_that_is_not_true_or_false_is_an_error()
    {
        Assert.False(FormulaValidator.ValidateBlockWhen("{session.failCount}").Ok);
        Assert.False(FormulaValidator.ValidateBlockWhen("{session.overall}").Ok);
        Assert.False(FormulaValidator.ValidateBlockWhen("{session.failCount} + 1").Ok);
    }

    [Theory]
    [InlineData("{x} > 0")]
    [InlineData("{x.average} > 0")]
    [InlineData("{result} > 0")]
    [InlineData("{test.other.result} > 0")]
    [InlineData("{unit.make} = \"a\"")]
    [InlineData("{const.limit} > 0")]
    public void Other_variables_are_not_allowed_in_a_block_when(string formula)
    {
        var check = FormulaValidator.ValidateBlockWhen(formula);
        Assert.False(check.Ok);
        Assert.Contains(check.Errors, e => e.Code == "F216");
    }

    [Fact]
    public void A_built_in_constant_is_allowed_in_a_block_when()
    {
        Assert.True(FormulaValidator.ValidateBlockWhen("{session.failCount} < {const.pi}").Ok);
    }

    [Fact]
    public void In_a_test_formula_session_is_an_input_and_is_validated_as_one()
    {
        var parsed = FormulaParser.Parse("{session.overall}");
        Assert.True(parsed.Ok);
        var variable = Assert.IsType<VariableExpr>(parsed.Root);
        Assert.Equal(VariableKind.Input, variable.Kind);
        Assert.Equal("session", variable.Name);
        Assert.Equal("overall", variable.Property);

        var context = new ValidationContext(FormulaPart.Formula, "t", new[] { "session" }, Array.Empty<string>(), new Dictionary<string, bool>());
        Assert.Contains("session", FormulaValidator.Validate("{session.average}", context).UsedInputs);
        var without = new ValidationContext(FormulaPart.Formula, "t", new[] { "x" }, Array.Empty<string>(), new Dictionary<string, bool>());
        Assert.Contains(FormulaValidator.Validate("{session.average}", without).Errors, e => e.Code == "F201");
    }

    [Fact]
    public void A_session_variable_is_never_accepted_outside_a_block_when()
    {
        var parsed = FormulaParser.Parse("{session.failCount} > 0", sessionVariables: true);
        Assert.True(parsed.Ok);
        foreach (var part in new[] { FormulaPart.Formula, FormulaPart.Min, FormulaPart.Max, FormulaPart.Pass, FormulaPart.When })
        {
            var context = new ValidationContext(part, "t", new[] { "x" }, Array.Empty<string>(), new Dictionary<string, bool>());
            Assert.False(FormulaValidator.Validate(parsed.Root!, context).Ok, part.ToString());
        }
    }

    [Fact]
    public void A_block_when_is_not_a_limit()
    {
        var context = new ValidationContext(FormulaPart.BlockWhen, "", Array.Empty<string>(), Array.Empty<string>(), new Dictionary<string, bool>());
        Assert.False(context.IsLimit);
    }

    [Fact]
    public void A_missing_session_entry_is_an_error_value_not_an_exception()
    {
        var result = FormulaEvaluator.EvaluateBlockWhen("{session.failCount} > 0", new FormulaScope());
        Assert.False(result.Ok);
        Assert.NotNull(result.Error);
        Assert.True(result.Error!.IsEvaluation);
    }

    [Fact]
    public void A_bad_formula_text_is_an_error_value()
    {
        var result = FormulaEvaluator.EvaluateBlockWhen("{session.failCount} >", SessionScope());
        Assert.False(result.Ok);
        Assert.NotNull(result.Error);
    }
}
