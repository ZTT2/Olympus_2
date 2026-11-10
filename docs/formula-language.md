# Olympus formula language

Every numeric test in a test suite is a **formula**: one expression that turns the readings a
physicist enters into the test's result. Limits and conditions are formulas too. Formulas are
written in **Typst math syntax** with variables in **braces**, and are typeset as proper
mathematics in the designer, the testing dialog and the report.

This file is the specification of the language. It is shown in the Test Designer's *Formula
reference* panel, and the parser's tests are generated from the examples in it, so what you read
here is what runs.

## 1. A first example

Percent error of measured kVp against the set value:

```
({kvp80.average} - {kvp80.target}) / {kvp80.target} times 100
```

* `{kvp80.average}` — the average of the readings entered for the input `kvp80`.
* `{kvp80.target}` — that input's target (the suite's nominal 80 kVp, or the value the
  physicist changed it to in this session).
* `/` is a fraction, `times` is multiplication. The designer typesets this as a fraction with
  k̄Vp₈₀ over kVp₈₀ˢᵉᵗ, times 100.

With limits `-5` and `5` and result unit `%`, the test passes when the error is within ±5 %.

## 2. Variables: `{path}` references

Every variable is written inside braces. Bare words are never variables; they are Typst functions
and symbols (section 3). This keeps a formula unambiguous and lets the editor colour variables
by kind.

### 2.1 Inputs

An input is one reading slot of the test (defined in the designer's Inputs grid, with an id such
as `kvp80`). An input may take one reading, a fixed number of readings, or as many as entered.

| Reference | Value |
|---|---|
| `{kvp80}` | the readings as a list (or the single reading) |
| `{kvp80.average}` or `{kvp80.mean}` | arithmetic mean |
| `{kvp80.sd}` | sample standard deviation |
| `{kvp80.cov}` | coefficient of variation, sd ÷ mean |
| `{kvp80.min}` `{kvp80.max}` `{kvp80.range}` | minimum, maximum, max − min |
| `{kvp80.sum}` `{kvp80.count}` `{kvp80.median}` | sum, number of readings, median |
| `{kvp80.first}` `{kvp80.last}` | first and last reading |
| `{kvp80.worst}` | the reading of largest magnitude, sign kept |
| `{kvp80.target}` | the target (session override or suite nominal) |
| `{kvp80.1}` `{kvp80.2}` … | one reading, counted from 1 |
| `{kvp80.i}` | the reading at index `i` inside `sum`/`product` |

An input with a single reading behaves as a one-item list: `{kvp80.average}` is that reading.

> **Stage A:** inputs take one reading. `{kvp80}`, `{kvp80.average}` (or `{kvp80.mean}`) and `{kvp80.target}` work. The other input properties in the table above arrive in a later stage.

### 2.2 Other tests

`{test.hvl.result}` is the result of the test with id `hvl` in the same session. A test may only
refer to tests **earlier** in the suite, and cycles are rejected when the suite is published. If
the referenced test is Incomplete or Not performed, this test is Incomplete too.

> **Stage A:** `{test.hvl.result}` works and uses the stored result, rounded to the test's decimals plus two. Other properties, such as `{test.hvl.passed}`, and references to another session arrive in a later stage.

### 2.3 Unit attributes

`{unit.kvpMax}`, `{unit.hasTomo}`, `{unit.make}`, `{unit.model}`, `{unit.serial}` — values from
the unit's reference model (its field values) and the unit record. Used for model-specific
constants and for conditions (section 6).

> **Later stage:** unit attributes are not in Stage A. Override layers cover model-specific values for now.

### 2.4 Constants

`{const.mmAlPerMmCu}` — a constant from the suite's Constants table (id, value, unit, symbol).

> **Stage A:** suite constants (`{const.name}`) are available.
Built in: `{const.pi}`, `{const.e}`.

### 2.5 Typesetting of references

Each input, constant and attribute has a **Symbol**: Typst math for how it prints, for example
`"kVp"_80` or `mu_0`. If none is set, the id is printed upright. Properties decorate the symbol:

| Property | Typeset as |
|---|---|
| `.average` / `.mean` | overline |
| `.sd` | `sigma_(symbol)` |
| `.cov` | `"CV"_(symbol)` |
| `.count` | `n_(symbol)` |
| `.target` | symbol with superscript `"set"` |
| `.1`, `.i` | symbol with that subscript |
| `.max` `.min` `.sum` `.median` `.range` | upright operator applied to the symbol |

"Shown work" on a report substitutes the session's values for the references.

> **Stage B:** typeset rendering of the symbols and properties in this section. Stage A shows formulas as text.

## 3. Typst syntax supported

The language is a strict subset of Typst's math mode (the content of `$ … $`, without the
dollars).

| Write | Meaning | Typesets as |
|---|---|---|
| `a + b`, `a - b`, `-a` | add, subtract, negate | as written |
| `a / b` | divide | a fraction |
| `a times b`, `a dot b`, `a * b` | multiply | ×, ·, (nothing) |
| `2 {x}`, `{a} {b}` | juxtaposition multiplies | side by side |
| `a^b`, `a^(b + c)` | power | superscript |
| `(…)`, `[…]` | grouping | stretched brackets |
| `sqrt(a)`, `root(3, a)` | square root, nth root | radical |
| `abs(a)`, `floor(a)`, `ceil(a)` | absolute value, floor, ceiling | \|a\|, ⌊a⌋, ⌈a⌉ |
| `round(a, 2)` | round to 2 decimals | round(a, 2) |
| `exp(a)`, `ln(a)`, `log(a)` | eˣ, natural log, log₁₀ | upright names |
| `sum_(i=1)^({x.count}) …` | sum over an index | Σ with limits |
| `product_(i=1)^(n) …` | product over an index | Π with limits |
| `max(…)`, `min(…)`, `avg(…)`, `sd(…)`, `median(…)` | over a list `max({x})` or arguments `max({a}, {b})` | upright names |
| `a < b`, `a <= b`, `a > b`, `a >= b`, `a = b`, `a != b` | comparisons (also `lt.eq`, `gt.eq`, `eq.not`) | <, ≤, >, ≥, =, ≠ |
| `a and b`, `a or b`, `not a` | logic | ∧, ∨, ¬ |
| `cases(a "if" c, b "otherwise")` | conditional: the first branch whose condition is true | brace with rows |
| `"text"` | a string, only for labels in `cases` | upright text |
| `1.5`, `1e-3`, `1 times 10^(-3)` | numbers | as written |
| `pi`, `alpha`, `mu` … | Greek letters as *symbols* in typesetting only; use `{const.pi}` for the value | Greek |
| `// comment` | ignored to end of line | not shown |

Inside `sum` and `product`, `n` is a shorthand for the count of the test's first list input, and
`{x.i}` indexes the list with the bound variable.

> **Stage A:** implements `frac`, `sqrt`, `root`, `abs`, `exp`, `ln`, `log`, `min`, `max`, `mean`, `sd`, `worst`, comparisons, `and`, `or`, `not`, `times`, `dot`, `*`, `/`, `^`, parentheses and juxtaposition, and numbers such as `1.5`. Stage A writes `mean` where this table says `avg`. **Later stage:** `floor`, `ceil`, `round`, `avg`, `median`, `cases`, `sum`, `product`, strings, `1e-3`, `//` comments, `[ ]` grouping and Greek letters as values.

### 3.1 Physics helpers

| Function | Meaning |
|---|---|
| `percenterror({x}, {x.target})` | worst `(reading − target) / target × 100`, sign kept |
| `deviation({x}, {x.target})` | worst `reading − target`, sign kept |
| `cov({x})` | sd ÷ mean of the readings |
| `linearity({x}, {x.target})` | `(max − min) / (max + min)` of reading ÷ target |
| `worst({x})` | the value of largest magnitude, sign kept |
| `interpolate({xs}, {ys}, at)` | linear interpolation of `ys` against `xs` at `at` |
| `halfvalue({thickness}, {reading})` | thickness at which the reading falls to half of the unattenuated value, log-linear interpolation |
| `linfit({xs}, {ys})` | least-squares line; `linfit(…)_1` slope, `_2` intercept, `_3` r² |
| `count({x})` | number of readings |

> **Later stage:** none of the physics helpers is in Stage A. The worked examples in section 7 that use them are marked.

### 3.2 What is *not* Typst here

* Juxtaposition only multiplies *values*; `sqrt 2` is an error (write `sqrt(2)`).
* Operator precedence is the usual arithmetic one for evaluation; `/` typesets as a fraction of
  the two operands exactly as parsed, so what you see is what runs.
* No `#` code mode, markup, `let`, user-defined functions, or attachments other than `_` and `^`.
* Multi-letter bare words that are not functions or Greek letters are errors — a variable always
  needs braces.

Anything unsupported is a clear "not supported" error at the position, never a silently
different meaning.

## 4. Values and what can go wrong

Values are numbers, booleans (from comparisons and logic) and lists (a multi-reading input, or the
result of `linfit`). A formula's result must be a number for a Numeric test and a boolean for a
limit or condition.

A test becomes **Incomplete** (with a message the physicist sees) rather than Pass or Fail when:

* a reading it needs is empty, or a referenced test has no result;
* it divides by zero or produces an infinite or undefined value;
* a list function gets an empty list, or `interpolate` is asked outside its range;
* a property is used on the wrong kind of value.

The formula never crashes the app and never silently returns 0.

## 5. Limits

> **Stage A:** limits may be numbers or formulas over the target. The example below uses `cases` and `{unit.kvpMax}`, which arrive in a later stage.

Each test has an optional minimum and maximum. Either may be a number or a formula; a result on
the boundary passes. Formulas let limits depend on the target or the unit:

```
min: -0.1 times {kvp80.target}      max: 0.1 times {kvp80.target}
max: cases(3 "if" {unit.kvpMax} > 125, 2.5 "otherwise")
```

The designer's "within ± % of target" quick-fill writes the first pair for you. Results are
rounded to the test's decimals before comparison.

## 6. Conditions

> **Later stage:** conditional tests (the **when** field) are not in Stage A.

A test's **when** field is a boolean formula over unit attributes. When it is false the test is
left out of that unit's resolved suite entirely (it is not shown as Not performed):

```
{unit.hasTomo}
{unit.kvpMax} >= 125 and {unit.make} != "Siemens"
```

## 7. Worked examples

> Examples marked *Later stage* use features that Stage A does not yet implement.

Each example is a complete test: inputs, formula, limits.

### 7.1 kVp accuracy (percent error)

*Later stage: `percenterror`.*

Input `kvp80`, one reading, nominal 80. Result unit `%`, 1 decimal, limits −5 … 5.

```
percenterror({kvp80}, {kvp80.target})
```

Equivalent long form: `({kvp80.average} - {kvp80.target}) / {kvp80.target} times 100`.

### 7.2 Exposure reproducibility (coefficient of variation)

*Later stage: `.cov`.*

Input `exposure`, 5 readings, unit mGy. Result unit `%`, 2 decimals, max 5.

```
{exposure.cov} times 100
```

Written out with Σ, if you want the report to show the definition:

```
sqrt(sum_(i=1)^({exposure.count}) ({exposure.i} - {exposure.average})^2 / ({exposure.count} - 1)) / {exposure.average} times 100
```

### 7.3 Half-value layer by interpolation

*Later stage: `halfvalue`.*

Inputs `thickness` (n readings, mm Al) and `reading` (n readings, mGy, the first with no added
filtration). Result unit `mm Al`, 2 decimals, min from the limits table (for example 2.9 at 80 kVp).

```
halfvalue({thickness}, {reading})
```

### 7.4 mAs linearity

*Later stage: `linearity`.*

Inputs `mas` (readings at several mAs stations, mGy) with targets set per station. Result
unitless, 3 decimals, max 0.1.

```
linearity({mas}, {mas.target})
```

### 7.5 CT noise

Inputs `mean` (mean CT number of the water ROI) and `sd` (its standard deviation), one reading
each. Result `%`, 2 decimals, max 0.6.

```
{sd.average} / ({mean.average} + 1000) times 100
```

### 7.6 Collimation, a conditional limit

*Later stage: `.worst`.*

Input `misalignment` (mm, 4 readings: each edge). Limit depends on the source-image distance
input `sid`:

```
formula: {misalignment.worst}
max:     0.02 times {sid.average}
```

### 7.7 A derived result from another test

*Later stage: `{unit.expectedOutput}`.*

Test `output` (Informational) records tube output in mGy/mAs at 80 kVp. Test `outputCheck`
compares it with the model's expected value:

```
({test.output.result} - {unit.expectedOutput}) / {unit.expectedOutput} times 100
```

### 7.8 Choosing by model

*Later stage: `cases` and `{unit.make}`.*

```
cases({dose.max} "if" {unit.make} = "GE", {dose.average} "otherwise")
```

### 7.9 Checklist tests

Checklist tests have no formula: they list items answered Pass, Fail or N/A and pass when no item
is Fail.

## 8. Editor help

* Type `{` to list inputs, `test.`, `unit.` and `const.`; type `.` after an input to list its
  properties; Ctrl+Space lists functions.
* Colours: inputs blue, tests purple, unit attributes teal, constants orange, functions bold,
  numbers green, strings grey, comments muted; errors are underlined in red — hover for the
  message, click for a fix when one is offered ("`.avg` — did you mean `.average`?").
* The typeset preview updates as you type and uses the same colours for variables.
* The live preview below the formula evaluates sample readings through the real evaluator.
