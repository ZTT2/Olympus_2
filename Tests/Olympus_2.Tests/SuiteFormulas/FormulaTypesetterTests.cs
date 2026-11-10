using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>The suite engine's typesetter: <see cref="Expr"/> to <see cref="MathNode"/>.</summary>
public class FormulaTypesetterTests
{
    private sealed class FakeSymbols : IFormulaSymbols
    {
        private readonly Dictionary<string, string> _symbols = new();
        private readonly Dictionary<string, string> _values = new();

        public FakeSymbols WithSymbol(string id, string typst)
        {
            _symbols[id] = typst;
            return this;
        }

        public FakeSymbols WithValue(string id, string text)
        {
            _values[id] = text;
            return this;
        }

        public string? SymbolFor(ReferencePath path) => _symbols.GetValueOrDefault(path.Id);

        public string? ValueTextFor(ReferencePath path) => _values.GetValueOrDefault(path.Id);
    }

    private static MathNode T(string source, IFormulaSymbols? symbols = null, bool substitute = false) =>
        FormulaTypesetter.TypesetOrRaw(source, symbols, substitute);

    [Fact]
    public void Fraction_from_slash()
    {
        var fraction = Assert.IsType<MathFraction>(T("{a} / {b}"));

        var numerator = Assert.IsType<MathText>(fraction.Numerator);
        Assert.Equal("a", numerator.Text);
        Assert.Equal("b", Assert.IsType<MathText>(fraction.Denominator).Text);
    }

    [Fact]
    public void Frac_call_is_a_fraction()
    {
        var fraction = Assert.IsType<MathFraction>(T("frac({a} + {b}, {c})"));

        Assert.IsType<MathRow>(fraction.Numerator);
        Assert.Equal("c", Assert.IsType<MathText>(fraction.Denominator).Text);
    }

    [Fact]
    public void Fraction_drops_the_brackets_around_its_parts()
    {
        var fraction = Assert.IsType<MathFraction>(T("({a} + {b}) / ({c} + 1)"));

        Assert.IsType<MathRow>(fraction.Numerator);
        Assert.IsType<MathRow>(fraction.Denominator);
    }

    [Fact]
    public void Power_and_subscript()
    {
        var power = Assert.IsType<MathScripts>(T("{x}^2"));
        Assert.Equal("x", Assert.IsType<MathText>(power.Base).Text);
        Assert.Null(power.Sub);
        var exponent = Assert.IsType<MathText>(power.Sup);
        Assert.Equal("2", exponent.Text);
        Assert.Equal(MathStyle.Normal, exponent.Style);

        var sub = Assert.IsType<MathScripts>(T("{x}_1"));
        Assert.Equal("1", Assert.IsType<MathText>(sub.Sub).Text);
        Assert.Null(sub.Sup);

        var bracketed = Assert.IsType<MathScripts>(T("({a} + {b})^2"));
        var bracket = Assert.IsType<MathBracket>(bracketed.Base);
        Assert.Equal("(", bracket.Open);
        Assert.IsType<MathRow>(bracket.Inner);
    }

    [Fact]
    public void Subscript_and_power_share_one_base()
    {
        var scripts = Assert.IsType<MathScripts>(T("{x}_1^2"));

        Assert.Equal("x", Assert.IsType<MathText>(scripts.Base).Text);
        Assert.Equal("1", Assert.IsType<MathText>(scripts.Sub).Text);
        Assert.Equal("2", Assert.IsType<MathText>(scripts.Sup).Text);
    }

    [Fact]
    public void Numbers_keep_their_written_form()
    {
        var text = Assert.IsType<MathText>(T("2.50"));
        Assert.Equal("2.50", text.Text);
    }

    [Fact]
    public void Typeset_of_a_tree_formats_numbers_from_their_value()
    {
        var parsed = FormulaParser.Parse("2.50");

        var text = Assert.IsType<MathText>(FormulaTypesetter.Typeset(parsed.Root!));

        Assert.Equal("2.5", text.Text);
    }

    [Fact]
    public void Greek_word_is_italic_letter()
    {
        var text = Assert.IsType<MathText>(T("pi"));
        Assert.Equal("π", text.Text);
        Assert.Equal(MathStyle.Italic, text.Style);
    }

    [Fact]
    public void Operators_use_math_signs()
    {
        var row = Assert.IsType<MathRow>(T("{a} times {b} - {c}"));
        Assert.Equal(3, row.Items.Count);
        var product = Assert.IsType<MathRow>(row.Items[0]);
        Assert.Equal("×", Assert.IsType<MathText>(product.Items[1]).Text);
        Assert.Equal("−", Assert.IsType<MathText>(row.Items[1]).Text);

        var compare = Assert.IsType<MathRow>(T("{a} <= {b}"));
        Assert.Equal("≤", Assert.IsType<MathText>(compare.Items[1]).Text);
    }

    [Fact]
    public void Multiplication_keeps_how_it_was_written()
    {
        var dot = Assert.IsType<MathRow>(T("{a} dot {b}"));
        Assert.Equal("·", Assert.IsType<MathText>(dot.Items[1]).Text);

        var star = Assert.IsType<MathRow>(T("{a} * {b}"));
        var starSign = Assert.IsType<MathText>(star.Items[1]);
        Assert.Equal(" ", starSign.Text);
        Assert.Equal(MathStyle.Normal, starSign.Style);

        var juxtaposed = Assert.IsType<MathRow>(T("2 {x}"));
        Assert.Equal(" ", Assert.IsType<MathText>(juxtaposed.Items[1]).Text);
    }

    [Fact]
    public void Unary_minus_uses_minus_sign()
    {
        var row = Assert.IsType<MathRow>(T("-{a}"));
        Assert.Equal("−", Assert.IsType<MathText>(row.Items[0]).Text);
    }

    [Fact]
    public void Group_keeps_its_bracket_kind()
    {
        var round = Assert.IsType<MathBracket>(T("({a})"));
        Assert.Equal("(", round.Open);
        Assert.Equal(")", round.Close);

        var square = Assert.IsType<MathBracket>(T("[{a} + 1]"));
        Assert.Equal("[", square.Open);
        Assert.Equal("]", square.Close);
    }

    [Fact]
    public void Average_is_overline_with_symbol()
    {
        var symbols = new FakeSymbols().WithSymbol("kvp80", "\"kVp\"_80");

        var overline = Assert.IsType<MathOverline>(T("{kvp80.average}", symbols));

        var scripts = Assert.IsType<MathScripts>(overline.Inner);
        var baseText = Assert.IsType<MathText>(scripts.Base);
        Assert.Equal("kVp", baseText.Text);
        Assert.Equal(MathStyle.Upright, baseText.Style);
        Assert.Equal(MathHue.Input, baseText.Hue);
        var sub = Assert.IsType<MathText>(scripts.Sub);
        Assert.Equal("80", sub.Text);
        Assert.Equal(MathStyle.Normal, sub.Style);
        Assert.Equal(MathHue.Input, sub.Hue);
        Assert.Null(scripts.Sup);
    }

    [Fact]
    public void Mean_is_overline_too()
    {
        Assert.IsType<MathOverline>(T("{x.mean}"));
    }

    [Fact]
    public void Greek_symbol_field_is_italic_letter_with_hue()
    {
        var symbols = new FakeSymbols().WithSymbol("perm", "mu_0");

        var scripts = Assert.IsType<MathScripts>(T("{perm}", symbols));

        var baseText = Assert.IsType<MathText>(scripts.Base);
        Assert.Equal("μ", baseText.Text);
        Assert.Equal(MathStyle.Italic, baseText.Style);
        Assert.Equal(MathHue.Input, baseText.Hue);
    }

    [Fact]
    public void Symbol_text_may_use_bare_letters()
    {
        // The suite parser reports a bare non-Greek letter as F101; the symbol reader accepts it.
        var symbols = new FakeSymbols().WithSymbol("volt", "V_1").WithSymbol("ratio", "mu/rho");

        var scripts = Assert.IsType<MathScripts>(T("{volt}", symbols));
        var letter = Assert.IsType<MathText>(scripts.Base);
        Assert.Equal("V", letter.Text);
        Assert.Equal(MathStyle.Italic, letter.Style);
        Assert.Equal("1", Assert.IsType<MathText>(scripts.Sub).Text);

        var fraction = Assert.IsType<MathFraction>(T("{ratio}", symbols));
        Assert.Equal("μ", Assert.IsType<MathText>(fraction.Numerator).Text);
        Assert.Equal("ρ", Assert.IsType<MathText>(fraction.Denominator).Text);
    }

    [Fact]
    public void Symbol_text_with_both_scripts()
    {
        var symbols = new FakeSymbols().WithSymbol("area", "A_0^2");

        var scripts = Assert.IsType<MathScripts>(T("{area}", symbols));

        Assert.Equal("0", Assert.IsType<MathText>(scripts.Sub).Text);
        Assert.Equal("2", Assert.IsType<MathText>(scripts.Sup).Text);
    }

    [Fact]
    public void Target_gets_set_superscript()
    {
        var scripts = Assert.IsType<MathScripts>(T("{x.target}"));

        Assert.Equal("x", Assert.IsType<MathText>(scripts.Base).Text);
        Assert.Null(scripts.Sub);
        var sup = Assert.IsType<MathText>(scripts.Sup);
        Assert.Equal("set", sup.Text);
        Assert.Equal(MathStyle.Upright, sup.Style);
        Assert.Equal(MathHue.Input, sup.Hue);
    }

    [Fact]
    public void Reading_index_is_subscript()
    {
        var scripts = Assert.IsType<MathScripts>(T("{x.1}"));

        Assert.Equal("1", Assert.IsType<MathText>(scripts.Sub).Text);
    }

    [Fact]
    public void Standard_deviation_uses_sigma_with_base_subscript()
    {
        var scripts = Assert.IsType<MathScripts>(T("{x.sd}"));

        Assert.Equal("σ", Assert.IsType<MathText>(scripts.Base).Text);
        Assert.Equal("x", Assert.IsType<MathText>(scripts.Sub).Text);
    }

    [Fact]
    public void Count_and_cov_are_subscripted_names()
    {
        var count = Assert.IsType<MathScripts>(T("{x.count}"));
        Assert.Equal("n", Assert.IsType<MathText>(count.Base).Text);

        var cov = Assert.IsType<MathScripts>(T("{x.cov}"));
        Assert.Equal("CV", Assert.IsType<MathText>(cov.Base).Text);
    }

    [Fact]
    public void Maximum_is_operator_name_with_bracket()
    {
        var row = Assert.IsType<MathRow>(T("{x.max}"));

        var name = Assert.IsType<MathText>(row.Items[0]);
        Assert.Equal("max", name.Text);
        Assert.Equal(MathStyle.Operator, name.Style);
        Assert.Equal(MathHue.Input, name.Hue);
        Assert.IsType<MathBracket>(row.Items[1]);
    }

    [Fact]
    public void Reference_hues_follow_kind()
    {
        Assert.Equal(MathHue.Test, Assert.IsType<MathText>(T("{test.hvl.result}")).Hue);
        Assert.Equal(MathHue.Unit, Assert.IsType<MathText>(T("{unit.kvpMax}")).Hue);
        Assert.Equal(MathHue.Const, Assert.IsType<MathText>(T("{const.pi}")).Hue);
    }

    [Fact]
    public void Unit_attribute_prints_as_its_label_upright()
    {
        var symbols = new FakeSymbols().WithSymbol("kvpMax", "Max kVp");

        var labelled = Assert.IsType<MathText>(T("{unit.kvpMax}", symbols));
        Assert.Equal("Max kVp", labelled.Text);
        Assert.Equal(MathStyle.Upright, labelled.Style);
        Assert.Equal(MathHue.Unit, labelled.Hue);

        var plain = Assert.IsType<MathText>(T("{unit.kvpMax}"));
        Assert.Equal("kvpMax", plain.Text);
        Assert.Equal(MathStyle.Upright, plain.Style);
    }

    [Fact]
    public void Constant_uses_its_symbol()
    {
        var symbols = new FakeSymbols().WithSymbol("mmAl", "\"mm\"_Al");

        var scripts = Assert.IsType<MathScripts>(T("{const.mmAl}", symbols));

        Assert.Equal("mm", Assert.IsType<MathText>(scripts.Base).Text);
        Assert.Equal(MathHue.Const, Assert.IsType<MathText>(scripts.Base).Hue);
    }

    [Fact]
    public void Invalid_symbol_falls_back_to_id()
    {
        var symbols = new FakeSymbols().WithSymbol("kvp80", "\"unterminated");

        var text = Assert.IsType<MathText>(T("{kvp80}", symbols));

        Assert.Equal("kvp80", text.Text);
        Assert.Equal(MathStyle.Upright, text.Style);
        Assert.Equal(MathHue.Input, text.Hue);
    }

    [Fact]
    public void Missing_symbol_falls_back_to_id()
    {
        var text = Assert.IsType<MathText>(T("{kvp80}", new FakeSymbols()));

        Assert.Equal("kvp80", text.Text);
    }

    [Fact]
    public void Sum_has_limits()
    {
        var big = Assert.IsType<MathBigOperator>(T("sum_(i=1)^(n) i"));

        Assert.Equal("∑", big.Symbol);
        var below = Assert.IsType<MathRow>(big.Below);
        Assert.Equal("i", Assert.IsType<MathText>(below.Items[0]).Text);
        Assert.Equal("1", Assert.IsType<MathText>(below.Items[2]).Text);
        var above = Assert.IsType<MathText>(big.Above);
        Assert.Equal("n", above.Text);
        Assert.Equal(MathStyle.Italic, above.Style);
        var body = Assert.IsType<MathText>(big.Body);
        Assert.Equal("i", body.Text);
        Assert.Equal(MathStyle.Italic, body.Style);
    }

    [Fact]
    public void Product_uses_the_product_sign()
    {
        var big = Assert.IsType<MathBigOperator>(T("product_(i=1)^(3) i"));

        Assert.Equal("∏", big.Symbol);
    }

    [Fact]
    public void Sum_body_may_read_the_index_of_a_variable()
    {
        var big = Assert.IsType<MathBigOperator>(T("sum_(i=1)^(3) {x.i}"));

        var scripts = Assert.IsType<MathScripts>(big.Body);
        Assert.Equal("i", Assert.IsType<MathText>(scripts.Sub).Text);
    }

    [Fact]
    public void Cases_rows()
    {
        var cases = Assert.IsType<MathCases>(T("cases(1 \"if\" {x} > 0, 0 \"otherwise\")"));

        Assert.Equal(2, cases.Rows.Count);
        var condition = Assert.IsType<MathRow>(cases.Rows[0].Condition);
        Assert.Equal("if", Assert.IsType<MathText>(condition.Items[0]).Text);
        var otherwise = Assert.IsType<MathText>(cases.Rows[1].Condition);
        Assert.Equal("otherwise", otherwise.Text);
        Assert.Equal(MathStyle.Upright, otherwise.Style);
    }

    [Fact]
    public void Abs_is_bars()
    {
        var bracket = Assert.IsType<MathBracket>(T("abs({x})"));

        Assert.Equal("|", bracket.Open);
        Assert.Equal("|", bracket.Close);
    }

    [Fact]
    public void Floor_and_ceil_use_corner_brackets()
    {
        Assert.Equal("⌊", Assert.IsType<MathBracket>(T("floor({x})")).Open);
        Assert.Equal("⌉", Assert.IsType<MathBracket>(T("ceil({x})")).Close);
    }

    [Fact]
    public void Sqrt_and_root_are_radicals()
    {
        var sqrt = Assert.IsType<MathRadical>(T("sqrt({x})"));
        Assert.Null(sqrt.Index);

        var root = Assert.IsType<MathRadical>(T("root(3, {x})"));
        Assert.Equal("3", Assert.IsType<MathText>(root.Index).Text);
        Assert.Equal("x", Assert.IsType<MathText>(root.Radicand).Text);
    }

    [Fact]
    public void Named_function_is_operator_text_with_bracket()
    {
        var row = Assert.IsType<MathRow>(T("round({x}, 2)"));

        var name = Assert.IsType<MathText>(row.Items[0]);
        Assert.Equal("round", name.Text);
        Assert.Equal(MathStyle.Operator, name.Style);
        var bracket = Assert.IsType<MathBracket>(row.Items[1]);
        Assert.IsType<MathRow>(bracket.Inner);
    }

    [Fact]
    public void Linfit_subscript()
    {
        var scripts = Assert.IsType<MathScripts>(T("linfit({x}, {y})_2"));

        Assert.IsType<MathRow>(scripts.Base);
        Assert.Equal("2", Assert.IsType<MathText>(scripts.Sub).Text);
    }

    [Fact]
    public void Lower_precedence_operand_of_a_product_is_bracketed()
    {
        var row = Assert.IsType<MathRow>(T("({a} + {b}) times {c}"));

        Assert.IsType<MathBracket>(row.Items[0]);
    }

    [Fact]
    public void Text_literal_is_upright()
    {
        var text = Assert.IsType<MathText>(T("\"Mo\""));

        Assert.Equal("Mo", text.Text);
        Assert.Equal(MathStyle.Upright, text.Style);
    }

    [Fact]
    public void Substitute_values_uses_value_text()
    {
        var symbols = new FakeSymbols().WithValue("x", "80.5");

        var text = Assert.IsType<MathText>(T("{x}", symbols, substitute: true));
        Assert.Equal("80.5", text.Text);
        Assert.Equal(MathStyle.Upright, text.Style);
        Assert.Equal(MathHue.Input, text.Hue);

        var unknown = Assert.IsType<MathText>(T("{y}", symbols, substitute: true));
        Assert.Equal("?", unknown.Text);
    }

    [Fact]
    public void TypesetOrRaw_on_parse_error_is_error_text()
    {
        var text = Assert.IsType<MathText>(T("1 + * 2"));

        Assert.Equal("1 + * 2", text.Text);
        Assert.Equal(MathStyle.Upright, text.Style);
        Assert.Equal(MathHue.Error, text.Hue);
    }

    [Fact]
    public void TypesetOrRaw_never_throws_on_empty_or_null()
    {
        Assert.IsType<MathText>(FormulaTypesetter.TypesetOrRaw(string.Empty));
        Assert.IsType<MathText>(FormulaTypesetter.TypesetOrRaw(null!));
    }

    [Fact]
    public void Long_flat_chain_typesets()
    {
        // The parser stops at 2000 characters (F101), so the left-leaning tree is built directly.
        Expr tree = new NumberExpr(1, 0, 1);
        for (var i = 1; i < 5000; i++) tree = new BinaryExpr("+", tree, new NumberExpr(1, 0, 1), 0, 1);

        var row = Assert.IsType<MathRow>(FormulaTypesetter.Typeset(tree));

        Assert.Equal(9999, row.Items.Count);
    }
}
