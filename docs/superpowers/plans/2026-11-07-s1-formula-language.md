# S1 — Formula Language Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

## Execution method (decided 2026-11-07): subagent-driven, Opus lead

- **The main chat (Opus) is the lead architect** (`CLAUDE.md` §2): it reads this plan and the spec once, dispatches one implementer sub-agent per task, reviews each task's result, then **builds and runs the tests itself** with Desktop Commander (`CLAUDE.md` §0) before committing. Sub-agents do not build, test or commit.
- **Implementer briefs are self-contained and small**: paste the task's own section of this plan (Files, Interfaces, Steps) plus the Global Constraints, and *only* the excerpts of neighbouring tasks' Interfaces blocks the task consumes. Do not paste the spec, the guide, `CODEBASE.md`, `glossary.md` or `architecture.md`; point at the exact line ranges to read with `grep -n`/`sed -n` instead.
- **Model choice**: Sonnet for Tasks 1, 3, 4, 5, 6, 7 and the Task 10 doc edits (well-specified by tests and signatures); Opus for Tasks 2 (parser), 8 (MathBlock layout) and 9 (FormulaEditor control), and for any task whose reviewer rejects it twice.
- **Sub-agents return ≤ 10 lines**: files touched, public signatures added if they differ from the plan, anything they could not do. Never file contents, diffs or test output.
- **Reviewer sub-agent per task** (Sonnet): reads the task section and the diff (`git diff` limited to the task's files), checks signatures against the Interfaces block and tests against the Step 1 list, and returns ≤ 10 lines: approve / reject with the exact mismatch. The lead fixes trivial mismatches itself rather than re-dispatching.
- **Token discipline**: the lead posts one-line status per `CLAUDE.md` §3; reads test output only for failures; never dumps files into the main chat; keeps the task list current; one `--no-incremental` build and one full run at the end of Task 10, incremental and filtered runs in between.
- **Accuracy over speed**: every task ends green before the next starts; a red task is fixed by the implementer that wrote it (same brief + the failing test's message), not patched blind by the lead.


**Goal:** A pure, tested formula language (Typst-math subset with `{path}` references) with evaluator, validator, typesetter, an Avalonia `MathBlock` control and a colour-coded `FormulaEditor` control, plus the embedded language guide — ready for S2 to replace `TestEvaluator`.

**Architecture:** Hand-written lexer → parser → AST in `Models/Testing/Formulas/` (no UI, no database). The AST is walked by three independent consumers: `FormulaEvaluator` (values), `FormulaValidator` (static checks against a schema) and `FormulaTypesetter` (layout tree). Two controls in `Controls/` draw the layout tree (`MathBlock`) and highlight source text from lexer tokens (`FormulaEditor`); their logic lives in UI-free model classes so it is unit-tested without a window. Nothing in S1 changes existing behaviour: `TestEvaluator` stays until S2.

**Tech Stack:** C# 13 / .NET 10, Avalonia 12.1.1 (`DrawingContext`, `FormattedText`, `RenderTargetBitmap`), xUnit + `Avalonia.Headless.XUnit`, embedded resources via `LogicalName`.

**Spec:** `docs/superpowers/specs/2026-11-07-test-suite-designer-design.md` §4 and `docs/formula-language.md` (the language specification; its examples drive the tests).

## Global Constraints

- Build with 0 errors, 0 warnings; the full suite green before every commit (`CLAUDE.md` §0/§4). Commit on `master` after each green build: `Formulas: <summary>`.
- `Models/Testing/Formulas/` has no reference to Avalonia, SQLite or `GlobalConfig`.
- Every parse or evaluation problem is a value (`FormulaError` / `FormulaResult.Problem`), never an exception escaping the public API. Fuzz test enforces it.
- Positions are 0-based character offsets into the source string with a length; error messages are complete sentences without a trailing period, e.g. `Unknown property ".avg" — did you mean ".average"?`.
- Numbers parse and format with `CultureInfo.InvariantCulture` inside formulas (the source text is code); display formatting of results is the caller's job.
- Identifiers in `{path}` are case-sensitive; property names are lower-case as listed in the guide §2.1.
- Theme colours come from `Styles/Theme.axaml` resources (both variants) and may be overridden by the JSON themes; no hard-coded colours in controls.
- Glossary rows and CODEBASE/architecture sections are edited by appending or editing only the affected rows (`CLAUDE.md` §7–8).

## Review Focus

1. A reading list that is empty or has one element where a statistic needs two (`.sd`, `.cov`, `linfit`) → Incomplete with a message naming the input, not NaN or an exception. *(Task 4 tests.)*
2. Deep nesting or a 10 kB pasted formula → parser returns an error or a tree in bounded time; recursion depth capped at 64 with a "Formula is nested too deeply" error. *(Task 2 tests.)*
3. Unicode in source: `×`, `≤`, `−` (U+2212), non-breaking spaces and curly quotes typed or pasted from a PDF → accepted as `times`, `<=`, `-`, space, `"`. *(Task 1 tests.)*
4. `{x.1}` on an input whose session has fewer readings than the index, and `{x.i}` outside `sum`/`product` → Incomplete / validation error respectively, never index out of range. *(Tasks 3 and 5 tests.)*
5. Typesetting a formula the parser rejected, or one whose Symbol field is itself invalid Typst → `MathBlock` shows the raw text in the error colour, never throws during `Render`. *(Task 8 tests.)*

---

### Task 1: Lexer

**Files:**
- Create: `Models/Testing/Formulas/FormulaToken.cs`, `Models/Testing/Formulas/FormulaLexer.cs`
- Test: `Tests/Olympus_2.Tests/Formulas/FormulaLexerTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum TokenKind { Number, Word, Symbol, String, Reference, Comment, Whitespace, Error }
  public enum ReferenceKind { Input, Test, Unit, Const }
  public sealed record FormulaToken(TokenKind Kind, int Start, int Length, string Text,
                                    ReferenceKind? Reference = null, string? Message = null);
  public static class FormulaLexer
  {
      public static IReadOnlyList<FormulaToken> Tokenize(string source);   // covers every character; never throws
      public static string Normalize(string source);                        // Unicode → ASCII operators (Review Focus 3)
  }
  ```
- `Symbol` tokens: `+ - * / ^ ( ) [ ] , _ < <= > >= = != !`; `Word` tokens: letters/digits/`.` starting with a letter (`lt.eq`, `times`, `sqrt`); `Reference`: from `{` to the matching `}` with `Text` = the inner path trimmed, `Reference` kind from the first segment (`test.`, `unit.`, `const.`, else Input); an unterminated `{` is one `Error` token to end of line with `Message = "Missing closing brace"`.

- [ ] **Step 1: Write the failing tests** (`[Theory]` with `[InlineData]` where several inputs share one assertion)

```csharp
[Fact] public void Reference_token_carries_kind_and_path()
  // "{kvp80.average} + {test.hvl.result} + {unit.make} + {const.pi}"
  // → 4 Reference tokens with kinds Input, Test, Unit, Const and Texts "kvp80.average", "test.hvl.result", …
[Fact] public void Numbers_words_symbols_strings_and_comments()
  // "1.5e-3 times sqrt(2) \"if\" // note" → Number "1.5e-3", Word "times", Word "sqrt", Symbol "(", Number "2", Symbol ")", String "if", Comment
[Fact] public void Dotted_words_stay_one_token()        // "lt.eq" is one Word
[Fact] public void Tokens_cover_every_character()        // Sum of Lengths == source.Length for 6 samples incl. whitespace runs
[Fact] public void Unterminated_brace_is_an_error_token() // "{kvp80" → one Error token, Message "Missing closing brace"
[Theory] [InlineData("a × b", "a times b")] [InlineData("a ≤ b", "a <= b")] [InlineData("a − b", "a - b")]
[InlineData("“if”", "\"if\"")] [InlineData("a b", "a b")]
public void Normalize_maps_unicode_operators(string input, string expected)
[Fact] public void Tokenize_never_throws_on_random_input() // 500 random strings from the alphabet "{}().^_+-*/<>=!\"ab1 \n" → no exception
```

- [ ] **Step 2: Run to verify they fail** — `dotnet test Olympus_2.sln --no-build … --filter "FullyQualifiedName~FormulaLexerTests"` after a build: FAIL (types missing).
- [ ] **Step 3: Implement `FormulaToken`, `FormulaLexer.Normalize`, `FormulaLexer.Tokenize`** as specified. `Tokenize` calls `Normalize` first and returns positions into the normalized string (the controls display the normalized text).
- [ ] **Step 4: Run tests — PASS.**
- [ ] **Step 5: Commit** — `Formulas: lexer with reference, word, number, string and comment tokens`

### Task 2: Parser and AST

**Files:**
- Create: `Models/Testing/Formulas/FormulaNode.cs`, `Models/Testing/Formulas/FormulaError.cs`, `Models/Testing/Formulas/FormulaParser.cs`, `Models/Testing/Formulas/ReferencePath.cs`
- Test: `Tests/Olympus_2.Tests/Formulas/FormulaParserTests.cs`

**Interfaces:**
- Consumes: `FormulaLexer.Tokenize`.
- Produces:
  ```csharp
  public sealed record FormulaError(int Start, int Length, string Message, string? Suggestion = null, string? Replacement = null);
  public sealed record ReferencePath(ReferenceKind Kind, string Id, string? Property, int Start, int Length);
      // Input: Id=input id, Property = "average" | "1" | "i" | null …; Test: Id=test id, Property="result"; Unit: Id=attribute; Const: Id=constant
  public abstract record FormulaNode(int Start, int Length);
  public sealed record NumberNode(double Value, int Start, int Length) : FormulaNode(Start, Length);
  public sealed record StringNode(string Value, …);
  public sealed record ReferenceNode(ReferencePath Path, …);
  public sealed record SymbolNode(string Name, …);                       // bare word with no call: pi, alpha, n, i
  public sealed record UnaryNode(string Op, FormulaNode Operand, …);    // "-", "not"
  public sealed record BinaryNode(string Op, string Spelling, FormulaNode Left, FormulaNode Right, …);
      // Op ∈ "+", "-", "*", "/", "^", "<", "<=", ">", ">=", "=", "!=", "and", "or"; Spelling is the source text ("times", "dot", "*", "" for juxtaposition, "lt.eq" …)
  public sealed record CallNode(string Name, IReadOnlyList<FormulaNode> Args, …);
  public sealed record ScriptNode(FormulaNode Base, FormulaNode? Sub, FormulaNode? Sup, …);  // x_1, linfit(..)_2, a^(b) when base is not a plain power
  public sealed record BigOperatorNode(string Name, string IndexVariable, FormulaNode From, FormulaNode To, FormulaNode Body, …); // sum, product
  public sealed record CasesNode(IReadOnlyList<(FormulaNode Value, FormulaNode? Condition)> Branches, …); // Condition null = "otherwise"
  public sealed record ParseResult(FormulaNode? Node, IReadOnlyList<FormulaError> Errors) { public bool Ok => Node is not null && Errors.Count == 0; }
  public static class FormulaParser { public static ParseResult Parse(string source); public const int MaxDepth = 64; }
  ```
- Grammar (lowest to highest precedence): `or` → `and` → `not` → comparison (non-associative) → `+ -` → `* / times dot` and juxtaposition → unary `-` → `^` (right-assoc) → postfix `_` → primary (number, string, reference, word, call `word(…)`, `(…)`, `[…]`, `cases(…)`, `sum`/`product` with `_(i=1)^(…)` followed by one multiplicative-level term as Body). `a^b` with a plain base is `BinaryNode("^")`; `_` always produces `ScriptNode`. A `Word` immediately followed by a Number or Reference without parentheses (`sqrt 2`) is error `"sqrt" needs parentheses: sqrt(2)` with `Replacement`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Precedence_and_fraction()            // "{a} + {b} / {c} times 2" → Binary(+, a, Binary(*, Binary(/, b, c), 2))
[Fact] public void Juxtaposition_multiplies()           // "2 {x}" → Binary("*") with Spelling ""
[Fact] public void Power_is_right_associative()         // "2^3^2" → Binary(^, 2, Binary(^, 3, 2))
[Fact] public void Subscript_on_call()                  // "linfit({xs}, {ys})_2" → ScriptNode(Call, Sub=Number 2)
[Fact] public void Sum_with_limits_and_body()           // "sum_(i=1)^({x.count}) ({x.i} - {x.average})^2" → BigOperatorNode("sum","i", 1, Ref x.count, Binary(^…))
[Fact] public void Cases_with_otherwise()               // cases(3 "if" {unit.kvpMax} > 125, 2.5 "otherwise") → 2 branches, second Condition null
[Fact] public void Comparison_words()                   // "{a} lt.eq {b}" → Binary("<=")
[Fact] public void Reference_path_parts()               // "{kvp80.1}" → Input, Id kvp80, Property "1"; "{test.hvl.result}" → Test, hvl, result
[Theory] [InlineData("sqrt 2", "needs parentheses")] [InlineData("{a} +", "Expected a value")] [InlineData("(1", "Missing closing parenthesis")]
[InlineData("#let x = 1", "not supported")] [InlineData("{a} < {b} < {c}", "Comparisons can't be chained")]
public void Errors_have_position_and_message(string src, string fragment)   // Errors[0].Message contains fragment; Start within source
[Fact] public void Nesting_beyond_64_is_an_error()      // new string('(', 70) + "1" + new string(')', 70) → "nested too deeply"
[Fact] public void Parse_never_throws_on_random_token_soup() // 1000 random strings; also 200 random valid-ish mutations of guide examples
[Fact] public void Every_guide_example_parses()         // reads docs/formula-language.md (see Task 6 helper) — initially written here, moved in Task 6
```

- [ ] **Step 2: Run — FAIL.**
- [ ] **Step 3: Implement** `ReferencePath.Parse(FormulaToken)` (splits on `.`; `test.` requires `result` as the third segment), the recursive-descent `FormulaParser` with depth counter, error recovery that stops at the first error (one error per parse is enough for the editor; the validator adds more).
- [ ] **Step 4: Run — PASS.**
- [ ] **Step 5: Commit** — `Formulas: parser and AST for the Typst subset`

### Task 3: Values, scope and evaluator core

**Files:**
- Create: `Models/Testing/Formulas/FormulaValue.cs`, `Models/Testing/Formulas/IFormulaScope.cs`, `Models/Testing/Formulas/FormulaEvaluator.cs`
- Test: `Tests/Olympus_2.Tests/Formulas/FormulaEvaluatorTests.cs`, `Tests/Olympus_2.Tests/Formulas/FakeScope.cs`

**Interfaces:**
- Produces:
  ```csharp
  public abstract record FormulaValue;
  public sealed record NumberValue(double Value) : FormulaValue;
  public sealed record BoolValue(bool Value) : FormulaValue;
  public sealed record ListValue(IReadOnlyList<double> Values) : FormulaValue;
  public sealed record TextValue(string Value) : FormulaValue;
  public sealed record InputValues(IReadOnlyList<double> Readings, double? Target);
  public interface IFormulaScope
  {
      bool TryGetInput(string id, out InputValues values);          // false = no such input
      bool TryGetTestResult(string id, out double? result);          // true with null = test Incomplete / Not performed
      bool TryGetUnitAttribute(string name, out FormulaValue value);
      bool TryGetConstant(string id, out double value);              // includes pi, e
  }
  public sealed record FormulaResult(FormulaValue? Value, string? Problem) { public bool Ok => Problem is null; }
  public static class FormulaEvaluator
  {
      public static FormulaResult Evaluate(FormulaNode node, IFormulaScope scope);
      public static FormulaResult Evaluate(string source, IFormulaScope scope);   // parse + evaluate; parse errors → Problem
      public static FormulaResult Property(InputValues v, string property);     // the {x.prop} semantics, shared with the validator's type table
  }
  ```
- Semantics: input reference without property → `ListValue` (a one-reading input is a one-element list); a `NumberValue` is accepted wherever a list is needed (as one element) and a one-element list where a number is needed; `.1`/`.i` index 1-based; `.target` without a target → Problem `"kvp80" has no target`; missing reading → `"kvp80" has no readings yet`; `{test.x.result}` null → `Waiting for "x"`; division by zero / NaN / ∞ → `The result is not a number (division by zero?)`; bool/number mismatch → `"and" needs true/false values`; `SymbolNode` outside a big operator → `"pi" has no value; use {const.pi}`; `i` inside a big operator binds to the index. Comparison on the boundary: `<=`/`>=` are inclusive. `cases` with no true branch and no otherwise → Problem `No case matched`.

- [ ] **Step 1: Write `FakeScope`** (dictionaries for inputs, results, attributes, constants; builder methods `WithInput(id, target, params double[] readings)`, `WithResult(id, double?)`, `WithAttribute(name, FormulaValue)`, `WithConstant(id, double)`), then the failing tests:

```csharp
[Fact] public void Percent_error_long_form()  // scope kvp80 target 80 readings 82 → "({kvp80.average} - {kvp80.target}) / {kvp80.target} times 100" == 2.5
[Theory] [InlineData("average", 2.0)] [InlineData("sd", 1.0)] [InlineData("min", 1.0)] [InlineData("max", 3.0)] [InlineData("range", 2.0)]
[InlineData("sum", 6.0)] [InlineData("count", 3.0)] [InlineData("median", 2.0)] [InlineData("first", 1.0)] [InlineData("last", 3.0)] [InlineData("worst", 3.0)]
public void Input_properties(string prop, double expected)   // readings 1,2,3
[Fact] public void Worst_keeps_sign()                          // readings -4, 3 → worst = -4
[Fact] public void Cov_is_sd_over_mean()                       // readings 2,4 → sd 1.4142…/3
[Fact] public void Index_and_out_of_range()                    // {x.2} with 1,2,3 → 2; {x.5} → Problem mentions "5" and "x"
[Fact] public void Index_variable_outside_sum_is_a_problem()   // "{x.i}" → Problem
[Fact] public void Missing_reading_and_missing_target_are_problems()
[Fact] public void Waiting_on_another_test()                   // WithResult("hvl", null) → Problem "Waiting for \"hvl\""
[Fact] public void Division_by_zero_is_a_problem_not_infinity()
[Fact] public void Comparisons_are_inclusive_and_logic_works()  // "{a.average} <= 5 and not ({b.average} > 1)"
[Fact] public void Cases_picks_first_true_then_otherwise()
[Fact] public void Unit_attribute_text_compares_with_string()  // {unit.make} = "GE"
[Fact] public void Bare_greek_word_is_a_problem()              // "pi times 2" → Problem contains "{const.pi}"
[Fact] public void Juxtaposition_and_unicode_input_evaluate()  // "2 {x.average}" and "2 × {x.average}" both 4 with x=2
```

- [ ] **Step 2: Run — FAIL.**
- [ ] **Step 3: Implement** `FormulaValue` records, `IFormulaScope`, `FormulaEvaluator` as a recursive walk with an environment for big-operator index variables; coercions as specified; `Property` as a static switch used for inputs.
- [ ] **Step 4: Run — PASS.**
- [ ] **Step 5: Commit** — `Formulas: values, scope and evaluator core`

### Task 4: Function library and big operators

**Files:**
- Create: `Models/Testing/Formulas/FormulaFunctions.cs`
- Modify: `Models/Testing/Formulas/FormulaEvaluator.cs` (CallNode and BigOperatorNode dispatch)
- Test: `Tests/Olympus_2.Tests/Formulas/FormulaFunctionsTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed record FunctionInfo(string Name, string Signature, string Description, int MinArgs, int MaxArgs, bool ListFirstArg);
  public static class FormulaFunctions
  {
      public static IReadOnlyList<FunctionInfo> All { get; }                 // for autocomplete and the reference panel
      public static bool TryGet(string name, out FunctionInfo info);
      public static FormulaResult Invoke(string name, IReadOnlyList<FormulaValue> args);
      public static IReadOnlyList<string> GreekSymbols { get; }             // pi alpha beta gamma delta mu sigma theta lambda rho tau omega …
  }
  ```
- Functions (guide §3, §3.1): `sqrt root abs floor ceil round exp ln log`; `max min avg sd median count` (one list arg or ≥ 2 numbers); `percenterror(x, t)` worst `(r−t)/t×100` sign kept where `t` is a number or a list aligned with `x`; `deviation(x, t)`; `cov(x)`; `linearity(x, t)` = `(max−min)/(max+min)` of `r/t`; `worst(x)`; `interpolate(xs, ys, at)` linear, Problem outside range; `halfvalue(thickness, reading)` log-linear interpolation to half of `reading[0]`, Problem if never reached; `linfit(xs, ys)` → `ListValue[slope, intercept, r2]`, Problem with < 2 points. `sd` with < 2 readings → Problem `"x" needs at least 2 readings for sd` (Review Focus 1). Big operators: `sum`/`product` evaluate `From`/`To` to integers, bind the index, evaluate `Body`; `n` as `SymbolNode` inside a body resolves to the count of the first list input seen in the body (or Problem if none).

- [ ] **Step 1: Write the failing tests** — one `[Fact]` per function with the guide's numbers where it gives them, plus:

```csharp
[Fact] public void Guide_7_2_sigma_form_equals_cov_times_100()  // exposure 10,10.2,9.8,10.1,9.9 → both expressions equal within 1e-9
[Fact] public void Halfvalue_log_linear()                        // thickness 0,1,2,3 readings 100,70,49,34 → 1.93 ± 0.02
[Fact] public void Interpolate_outside_range_is_a_problem()
[Fact] public void Linfit_slope_intercept_r2()                   // xs 1..4 ys 2,4,6,8 → _1 = 2, _2 = 0, _3 = 1
[Fact] public void Sd_with_one_reading_is_a_problem()            // Review Focus 1
[Fact] public void Six_legacy_methods_match_TestEvaluator()      // for 200 random reading/target sets: percenterror/deviation/cov/linearity/avg equal TestEvaluator.Evaluate(...) value within 1e-9 (see CODEBASE §8.3)
[Fact] public void Unknown_function_is_a_problem_with_suggestion() // "sqr(4)" → Problem contains "sqrt"
```

- [ ] **Step 2: Run — FAIL.**
- [ ] **Step 3: Implement** `FormulaFunctions` and the evaluator dispatch; Levenshtein ≤ 2 for the suggestion.
- [ ] **Step 4: Run — PASS.**
- [ ] **Step 5: Commit** — `Formulas: function library, sum and product`

### Task 5: Validator

**Files:**
- Create: `Models/Testing/Formulas/FormulaSchema.cs`, `Models/Testing/Formulas/FormulaValidator.cs`
- Test: `Tests/Olympus_2.Tests/Formulas/FormulaValidatorTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum FormulaKind { Number, Condition }        // test formula and limits → Number; when/limit comparisons → Condition
  public sealed record InputSchema(string Id, string Readings /* "1" | "3" | "n" */, bool HasTarget, string? Symbol);
  public sealed record FormulaSchema(IReadOnlyList<InputSchema> Inputs, IReadOnlyList<string> EarlierTestIds,
                                     IReadOnlyList<string> UnitAttributes, IReadOnlyList<string> Constants);
  public static class FormulaValidator
  {
      public static IReadOnlyList<FormulaError> Validate(string source, FormulaSchema schema, FormulaKind expected);
      public static IReadOnlyList<ReferencePath> ReferencesOf(FormulaNode node);         // for S2's dependency graph and diff
      public static IReadOnlyList<string> InputProperties { get; }                       // average mean sd cov min max range sum count median first last worst target
  }
  ```
- Rules (spec §4): parse errors pass through; unknown input / test / attribute / constant → error with Levenshtein suggestion and `Replacement`; unknown property → `Unknown property ".avg" — did you mean ".average"?`; `.target` on an input with `HasTarget=false`; `.i` outside a big operator; a numeric index larger than a fixed `Readings` count; `{test.x}` where x not in `EarlierTestIds` → `"x" must come earlier in the suite` (or unknown); result type: top-level comparison/logic in a `Number` formula → `This formula gives true/false, not a number`, and the reverse for `Condition`; call arity from `FunctionInfo`; `sd`/`cov`/`linfit` on an input with `Readings == "1"` → warning-level error `"x" has one reading, so sd is always undefined`.

- [ ] **Step 1: Write the failing tests** — one `[Theory]` row per rule above (source, expected message fragment, expected Replacement or null), plus `[Fact] Valid_guide_examples_have_no_errors()` against a schema that declares the guide's inputs, tests, attributes and constants, and `[Fact] ReferencesOf_lists_every_path_once()`.
- [ ] **Step 2: Run — FAIL.**
- [ ] **Step 3: Implement** `FormulaValidator` as an AST walk with a small inferred type per node (Number / Bool / List / Text / Unknown).
- [ ] **Step 4: Run — PASS.**
- [ ] **Step 5: Commit** — `Formulas: validator with suggestions`

### Task 6: Guide as embedded resource, guide-driven tests, help model

**Files:**
- Modify: `Olympus_2.csproj` (add `<EmbeddedResource Include="docs\formula-language.md" LogicalName="Docs.formula-language.md" />`)
- Create: `Models/Testing/Formulas/FormulaGuide.cs`
- Test: `Tests/Olympus_2.Tests/Formulas/FormulaGuideTests.cs`; move `Every_guide_example_parses` here from Task 2.

**Interfaces:**
- Produces:
  ```csharp
  public static class FormulaGuide
  {
      public static string Markdown { get; }                                        // the embedded guide
      public static IReadOnlyList<string> Examples { get; }                         // every fenced code block line that contains "{" or a function call, "formula:"/"max:" prefixes stripped
      public static string? DescriptionFor(string functionName);                    // from the §3 / §3.1 tables' second column
  }
  ```
- [ ] **Step 1: Tests**: `Markdown_is_embedded_and_starts_with_title()`; `Examples_are_found_and_count_at_least_15()`; `[Theory] [MemberData(nameof(ExampleData))] Every_example_parses(string example)` → `FormulaParser.Parse(example).Ok`; `Every_function_in_FormulaFunctions_All_has_a_guide_description()`; `Every_guide_function_exists_in_FormulaFunctions()` (parse the §3/§3.1 tables' first-column code spans, strip arguments).
- [ ] **Step 2: Run — FAIL.**
- [ ] **Step 3: Implement** the resource and `FormulaGuide` (simple line scanner for fenced blocks and pipe tables; no Markdown library).
- [ ] **Step 4: Run — PASS.** Fix either the guide or the functions where they disagree — the test is the contract.
- [ ] **Step 5: Commit** — `Formulas: embed the language guide and test from its examples`

### Task 7: Typesetter (AST → layout tree)

**Files:**
- Create: `Models/Testing/Formulas/MathLayout.cs`, `Models/Testing/Formulas/FormulaTypesetter.cs`
- Test: `Tests/Olympus_2.Tests/Formulas/FormulaTypesetterTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum MathStyle { Normal, Italic, Upright, Operator }
  public enum MathHue { None, Input, Test, Unit, Const, Error }
  public abstract record MathNode;
  public sealed record MathText(string Text, MathStyle Style, MathHue Hue = MathHue.None) : MathNode;
  public sealed record MathRow(IReadOnlyList<MathNode> Items) : MathNode;
  public sealed record MathFraction(MathNode Numerator, MathNode Denominator) : MathNode;
  public sealed record MathScripts(MathNode Base, MathNode? Sub, MathNode? Sup) : MathNode;
  public sealed record MathRadical(MathNode Radicand, MathNode? Index) : MathNode;
  public sealed record MathBracket(string Open, string Close, MathNode Inner) : MathNode;     // "(", ")" | "|", "|" | "⌊","⌋" …
  public sealed record MathOverline(MathNode Inner) : MathNode;
  public sealed record MathBigOperator(string Symbol, MathNode? Below, MathNode? Above, MathNode Body) : MathNode;  // "∑", "∏"
  public sealed record MathCases(IReadOnlyList<(MathNode Value, MathNode? Condition)> Rows) : MathNode;
  public interface IFormulaSymbols { string? SymbolFor(ReferencePath path); string? ValueTextFor(ReferencePath path); }  // Symbol field (Typst) and shown-work value
  public static class FormulaTypesetter
  {
      public static MathNode Typeset(FormulaNode node, IFormulaSymbols? symbols = null, bool substituteValues = false);
      public static MathNode TypesetOrRaw(string source, IFormulaSymbols? symbols = null, bool substituteValues = false); // parse failure → MathText(source, Upright, Error)
  }
  ```
- Mapping (guide §2.5, §3): `/` → `MathFraction`; `^` → `MathScripts(Sup)`; `_` → `MathScripts(Sub)`; `sqrt`/`root` → `MathRadical`; `abs`/`floor`/`ceil` → `MathBracket("|"…)`; `times`→"×", `dot`→"·", `*`/juxtaposition → thin space; comparisons → "≤ ≥ ≠ ="; `and or not` → "∧ ∨ ¬"; `sum`/`product` → `MathBigOperator` with `i=1` below and the upper limit above; `cases` → `MathCases` with "if"/"otherwise" as upright text; Greek words → the Greek letter italic; function names → `MathText(name, Operator)`; numbers as written. References: base = `SymbolFor(path)` parsed as Typst and typeset (fallback: id upright), then decorated: average/mean → `MathOverline`; sd → `σ` with the base as subscript; cov → `"CV"` subscript base; count → `n` subscript base; target → `MathScripts(base, Sup: "set")`; `.1`/`.i` → subscript; max/min/sum/median/range → `MathText(op, Operator)` + bracket; every piece of a reference carries `Hue` for its kind. With `substituteValues`, a reference becomes `MathText(ValueTextFor(path) ?? "?", Upright, hue)`.

- [ ] **Step 1: Tests** — tree-shape assertions: `Fraction_from_slash()`, `Power_and_subscript()`, `Average_is_overline_with_symbol()` (symbols: kvp80 → `"kVp"_80` → `MathOverline(MathScripts(MathText("kVp",Upright), Sub "80"))` with Hue Input), `Target_gets_set_superscript()`, `Sum_has_limits()`, `Cases_rows()`, `Abs_is_bars()`, `Invalid_symbol_falls_back_to_id()`, `Substitute_values_uses_value_text()`, `TypesetOrRaw_on_parse_error_is_error_text()` (Review Focus 5).
- [ ] **Step 2: Run — FAIL.** **Step 3: Implement.** **Step 4: Run — PASS.**
- [ ] **Step 5: Commit** — `Formulas: typesetter to a layout tree`

### Task 8: `MathBlock` control and PNG rendering

**Files:**
- Create: `Controls/MathBlock.cs`, `Controls/MathRenderer.cs`
- Modify: `Styles/Theme.axaml` (add, in both variants: `FormulaInputColor`, `FormulaTestColor`, `FormulaUnitColor`, `FormulaConstantColor`, `FormulaFunctionColor`, `FormulaNumberColor`, `FormulaStringColor`, `FormulaCommentColor`, `FormulaErrorColor` as `SolidColorBrush`; dark: blue #FF6FA8DC, purple #FFB38BE0, teal #FF5EC2B7, orange #FFE0A05C, function = AccentColor value, green #FF8FBF6A, string #FF9A9AA0, comment #FF6B6B70, error = ErrorColor value; light: the same hues darkened for contrast ≥ 4.5:1 on CardBackgroundColor)
- Test: `Tests/Olympus_2.Tests/Views/MathBlockTests.cs` (`[AvaloniaFact]`)

**Interfaces:**
- Produces:
  ```csharp
  public sealed class MathPalette { public required IBrush Foreground, Input, Test, Unit, Const, Error; public static MathPalette Print { get; } /* all black except Error */ }
  public static class MathRenderer
  {
      public static Size Measure(MathNode node, double fontSize);                     // layout boxes cached per node
      public static void Draw(DrawingContext ctx, MathNode node, Point origin, double fontSize, MathPalette palette);
      public static byte[] RenderPng(MathNode node, double fontSize, double scale = 3) // RenderTargetBitmap on the UI thread → PNG bytes, Print palette; for QuestPDF
  }
  public sealed class MathBlock : Control
  {
      public static readonly StyledProperty<string?> FormulaProperty;       // Typst source
      public static readonly StyledProperty<IFormulaSymbols?> SymbolsProperty;
      public static readonly StyledProperty<bool> SubstituteValuesProperty;
      public static readonly StyledProperty<double> FontSizeProperty;       // default 14
      public static readonly StyledProperty<bool> UseColorsProperty;        // default true; false → Print palette
  }
  ```
- Layout rules: fraction bar 1 px at the maths axis (0.35 × font size above the baseline), numerator/denominator at 0.8 × size with 2 px gaps; scripts at 0.7 × size, sub shifted down 0.25 em, sup up 0.45 em; radical drawn as a polyline with a 1.5 px overbar; brackets stretch to the inner height; big operators at 1.6 × size with limits at 0.7 ×; cases brace as a polyline. Text via `FormattedText` with `FontFamily.Default`, italic for `MathStyle.Italic`. Palette from `this.FindResource(...)` of the keys above with `MathPalette.Print` fallback; `MeasureOverride` returns `MathRenderer.Measure`; `Render` draws `TypesetOrRaw(Formula, Symbols, SubstituteValues)`; invalidates on property change and theme variant change.

- [ ] **Step 1: Tests** (headless): `Measures_a_fraction_taller_than_a_row()`; `Renders_each_guide_example_without_throwing()` (window 800×600 with a `StackPanel` of `MathBlock`s, `Show`, `UpdateLayout` — the pattern in `ViewAndCanvasTests.Show`); `Invalid_formula_renders_raw_text()`; `RenderPng_returns_png_bytes()` (starts with 0x89 'P' 'N' 'G'; width > 10).
- [ ] **Step 2: Run — FAIL.** **Step 3: Implement** `MathRenderer`, `MathBlock`, the theme keys. **Step 4: Run — PASS.**
- [ ] **Step 5: Check by eye**: add `[AvaloniaFact] Preview_png_for_eyeballing()` (marked `Skip` after this task) that renders every guide example to `%TEMP%\Olympus\math-preview.png` via `RenderPng`; stage and view the PNG with `Read`; adjust the spacing constants once if needed; delete the file. No running-app check is needed in S1.
- [ ] **Step 6: Commit** — `Formulas: MathBlock control and PNG rendering`

### Task 9: `FormulaEditor` control

**Files:**
- Create: `Models/Testing/Formulas/FormulaEditorModel.cs`, `Controls/FormulaEditor.cs`, `Controls/FormulaEditor.axaml` (template: `TextBox` named `PART_Input` with transparent foreground over a `TextBlock` named `PART_Highlight` with `Inlines`; `Popup` named `PART_Completions` with a `ListBox`; `Border` for the error tooltip)
- Test: `Tests/Olympus_2.Tests/Formulas/FormulaEditorModelTests.cs`, `Tests/Olympus_2.Tests/Views/FormulaEditorTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum HighlightClass { Input, Test, Unit, Const, Function, Symbol, Number, String, Comment, Error, Plain }
  public sealed record HighlightRun(int Start, int Length, HighlightClass Class, string? Message);
  public sealed record Completion(string Label, string Insert, string? Detail);     // Detail = description or symbol
  public static class FormulaEditorModel
  {
      public static IReadOnlyList<HighlightRun> Highlight(string source, FormulaSchema? schema, FormulaKind kind);  // tokens + validator errors merged
      public static IReadOnlyList<Completion> Completions(string source, int caret, FormulaSchema? schema);           // after "{": inputs then test./unit./const.; after "{id.": properties; after "{test.": earlier ids; word prefix: functions
      public static (int Start, int Length)? MatchingBracket(string source, int caret);
      public static string? ApplyFix(string source, FormulaError error);               // Replacement applied, or null
  }
  public sealed class FormulaEditor : TemplatedControl
  {
      public static readonly StyledProperty<string?> TextProperty;                   // two-way
      public static readonly StyledProperty<FormulaSchema?> SchemaProperty;
      public static readonly StyledProperty<FormulaKind> KindProperty;
      public static readonly StyledProperty<IReadOnlyList<FormulaError>> ErrorsProperty;   // read-only output for the Problems strip
      public event EventHandler? FormulaChanged;
  }
  ```
- Behaviour: highlight recomputed on every text change (debounce 150 ms for validation, immediate for tokens); brace chip: the `{`/`}` drawn in the reference hue at 60 % opacity; matching bracket pair underlined; Ctrl+Space opens completions, `{` and `.` open them automatically, Enter/Tab accepts, Escape closes; hovering an error run shows its message; clicking an error with a `Replacement` applies it (`ApplyFix`); Ctrl+Enter raises `FormulaChanged` (callers use it for "reformat/apply"). The two text layers share font, padding and wrapping (`TextWrapping.Wrap`, monospace `FontFamily` "Cascadia Mono, Consolas, Menlo, monospace").

- [ ] **Step 1: Model tests**: `Highlight_classes_for_reference_kinds_functions_numbers()`; `Validator_errors_become_error_runs_with_message()`; `Completions_after_open_brace_list_inputs_then_namespaces()`; `Completions_after_dot_list_properties()`; `Completions_for_word_prefix_list_functions()` ("sq" → sqrt); `MatchingBracket_finds_pair()`; `ApplyFix_replaces_text()`. Control tests (headless): `Typing_updates_highlight_runs()` (set `Text`, assert `PART_Highlight.Inlines.Count > 1`), `Errors_property_updates_for_unknown_input()`.
- [ ] **Step 2: Run — FAIL.** **Step 3: Implement** model then control. The `ControlTheme` lives in `Controls/FormulaEditor.axaml` and is included with a `<ResourceInclude Source="avares://Olympus_2/Controls/FormulaEditor.axaml" />` beside the `Styles/Theme.axaml` include in `App.axaml`. **Step 4: Run — PASS.**
- [ ] **Step 5: Commit** — `Formulas: FormulaEditor with colour coding, completions and fixes`

### Task 10: Documentation, glossary, architecture, final verification

**Files:**
- Modify: `glossary.md` (Testing section: rows Formula, Reference (path), Symbol, Result kind; Overloaded words: "reference" now also means a formula variable — distinguish from "Reference model" and "regulatory reference"), `architecture.md` (§5.6 bullet "Formulas"; §13 rows "A formula function" → `FormulaFunctions` + guide row + tests, "A math layout node" → `MathLayout` + `MathRenderer`; decision record row D27 "Typst-subset formula language with brace references; hand-written parser; no NuGet"), `CODEBASE.md` (new §8.18 "Formula language (`Models/Testing/Formulas/`, `Controls/MathBlock.cs`, `Controls/FormulaEditor.cs`)" with the public types table; §14.2 row "Add a formula function"; §15 history row), `CLAUDE.md` §0 expected test count.
- [ ] **Step 1: Write the doc edits** (append/edit affected rows only).
- [ ] **Step 2: Final build** `dotnet build Olympus_2.sln -nologo -v q --no-incremental` → 0 errors, 0 warnings; full `dotnet test …` → all pass; record the count.
- [ ] **Step 3: Delete any temp files** (`%TEMP%\Olympus\math-preview.png`).
- [ ] **Step 4: Commit** — `Docs for S1: formula language in glossary, architecture D27, CODEBASE 8.18`
- [ ] **Step 5: Update the Project doc** `claude/test-suite-designer-plan.md` with a one-line S1 status (date, commit, test count).
