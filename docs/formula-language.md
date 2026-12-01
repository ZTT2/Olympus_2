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

### 2.2 Other tests

`{test.hvl.result}` is the result of the test with id `hvl` in the same session. A test may refer to
any other test of the suite, in **any order**; cycles are rejected when the suite is published. If
the referenced test is Incomplete, this test is Incomplete too; if it is Not performed (for example it was left out of this unit's suite by its condition), this test is Not performed too.

### 2.3 Unit attributes

`{unit.maxKvp}`, `{unit.tomosynthesis}`, `{unit.make}`, `{unit.model}`, `{unit.serial}` — values from
the unit's reference model (its field values) and the unit record. Used for model-specific
constants and for conditions (section 6).

`{unit.manufactureDate}` is the unit's manufacture date as a number yyyymmdd (10 June 2006 is `20060610`), so
`{unit.manufactureDate} >= 20060610` reads "made on or after 10 June 2006". It has no value when the date is not entered.

### 2.3a Fleet values

`{fleet.output80.mean}` — a statistic of the latest result of test `output80` on each *other* unit of the same make
and model (the fleet of the Performance Averages tab). The statistics are `mean`, `min`, `max` and `count`. Allowed in
formulas and limits, not in conditions. The values are taken when the test session is created and kept with it. When no
other unit has a result, a formula that reads one is Incomplete (E306).

### 2.3b Component and hybrid values

A test can be marked **For each** X-ray detector, transducer or collimator (see the test suites guide). In such a test
the formula reads the component under test: `{probe.freqMax}` in an "Each transducer" test (probe is the formula name
of a transducer), `{detector.pixelPitch}` in an "Each X-ray detector" test, `{collimator.sensitivity}` in an "Each
collimator" test. The keys are the fields of that component's catalogue (link fields excluded) plus `make`, `model`,
`serial` and `label` of the fitted component. A number list reads as a list.

`{hybrid.detectorRows}` is a field of the CT or MR reference model named by the unit's Hybrid CT reference model
field, plus `make` and `model`. On a gamma camera it has the CT keys; on a PET unit it has the CT and MR keys.

* Component variables are allowed in formulas and limits of a for-each test of the same kind. They are not allowed in
  conditions, applies conditions or input page formulas. In a test not marked for each of that kind they are F228
  (`{probe.freqMax}` needs a test marked "Each transducer").
* Hybrid variables are allowed in formulas, limits and conditions, not in a report block's condition. In a suite whose
  modality has no hybrid link they are F230.
* An unknown key is F229, with a suggestion. A component or hybrid model with no value for the key makes the result
  Incomplete (E310). A component variable evaluated outside a for-each instance is E300.
* An input whose id is `probe`, `detector`, `collimator` or `hybrid` keeps its meaning: `{probe.average}` stays the input.
* A for-each test that reads no component variable in any formula or limit gets warning W513, because every row would
  give the same result.

Fleet values and Performance Averages of a for-each test pool all components of all units into one statistic.

### 2.4 Constants

`{const.mmAlPerMmCu}` — a constant from the suite's Constants table (id, value, unit, symbol).
Each id is used once, ignoring case: a repeated id is an error (S428) and the suite can't be published.
If an older suite version already has one, formulas read the first of them.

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

### 2.6 Input pages: `{data.…}` and `{row.…}`

An input page holds page cells and tables. A test reads a page through formula variables.

| Form | Meaning |
|---|---|
| `{data.<page>.<cell>}` | One page cell |
| `{data.<page>.<table>.<column>}` | A numeric list from used rows |
| `{data.<page>.<table>.<column>.<n>}` | A cell at row position n, counted from 1 |
| `{data.<page>.<table>.rows}` | The highest used row position; gaps count |
| `{data.<page>.<table>.r<n>}` | A row list over `statColumns` |
| `{data.<page>.<table>.r<n>.<stat>}` | One row statistic |
| `{row.<stat>}` / `{row.n}` | A statistic or row position inside a calculated column only |

A used row has a stored reading that differs from its default, or has no default.
In a table with a reading column, a choice or text entry never makes a row used. A table with no reading column
(a checklist of choices or notes) uses a row when any of its choice or text cells has an entry. A list skips unused row positions.
An indexed cell never skips a gap. `count` counts rows or `statColumns`, without reading their values.
It never raises E315 or E317. It still raises E316 when the table has no used row.

The row statistics are mean (also average), sd, cov, min, max, count, sum, median and range.
SD needs two values. CV needs two values and a nonzero mean.
Calculated values keep full precision. Their decimals affect display only.
A calculated value no test reads is still calculated wherever the page is shown (testing dialog, View Suite, page preview, report).
Yes/no calculated cells calculate for display even without formula readers.
A calculated column or cell may also give **text**: a `cases(…)` whose every value is a text literal, for a per-row verdict.
It calculates for display like a yes/no cell, prints as the text, and no formula can read it (F223). A test's result stays a number.
For example, a column `verdict` with the formula `cases("Pass" "if" abs({err}) <= 5, "Fail" "otherwise")`.

Compare a choice cell with a text literal using `=` or `!=`.
The comparison trims text, collapses spaces and ignores case. A stored choice uses its stored text;
without a stored choice it uses the row default. A text column cannot be read by any formula.
A whole calculated formula may be a comparison and show Yes or No.
Naming that yes/no column or cell in another formula is F227.
The live `applies` condition may use choice cells, unit attributes and constants.
False makes a test Not performed. A failure to evaluate `applies` keeps the test with a notice.

These examples use the definition example: set values 60, 80, 100 and 120;
Exposure 1 is set + 0.5, Exposure 2 is set, and Exposure 3 is set - 0.5.
All four rows are used. The temperature is 21 and the filter uses its None default.
The row example is evaluated in row 1 of a calculated column.

```
max({data.kvpRun.exposures.abserr})
```

Value: `0`.

```
{data.kvpRun.temp}
```

Value: `21`.

```
{data.kvpRun.exposures.kv1.1}
```

Value: `60.5`.

```
{data.kvpRun.exposures.kv1.2}
```

Value: `80.5`.

```
mean({data.kvpRun.exposures.kv1})
```

Value: `90.5`.

```
cases(1 "if" {data.kvpRun.exposures.filter.1} = "None", 2 "otherwise")
```

Value: `1`.

```
{data.kvpRun.exposures.filter.1} != "None"
```

Value: `false`.

```
{row.mean}
```

Value: `60`.

The following errors use the same example expressions with the indicated entries changed.

| Code | Cause | Example and changed entries |
|---|---|---|
| E314 | A read page cell is empty | Temperature expression, with no temperature entry |
| E315 | A reading cell in a used row is empty | Exposure 1 at row 1, with that entry cleared |
| E316 | A table has no used row | Mean expression, with no entered readings |
| E317 | A read calculated value failed | Maximum absolute-error expression, with set = 0 in row 1 |
| E318 | An indexed row position is unused | Exposure 1 at row 2, with all row 2 readings cleared |
| E319 | A read choice has no pick or default | Cases expression, with the filter default removed and no pick |
| E320 | The applies condition is false | Use the `!= "None"` expression as applies, with filter None |

E314–E319 make the test Incomplete when read in a formula or limit.
E316 is checked before E318. An empty choice in applies keeps the test with a notice.
A reader of an E320 test is Not performed with E307. A physicist's own mark has precedence over applies.

## 3. Typst syntax supported

The language is a strict subset of Typst's math mode (the content of `$ … $`, without the
dollars).

| Write | Meaning | Typesets as |
|---|---|---|
| `a + b`, `a - b`, `-a` | add, subtract, negate | as written |
| `a / b`, `frac(a, b)` | divide | a fraction |
| `a times b`, `a dot b`, `a * b` | multiply | ×, ·, (nothing) |
| `2 {x}`, `{a} {b}` | juxtaposition multiplies | side by side |
| `a^b`, `a^(b + c)` | power | superscript |
| `(…)`, `[…]` | grouping | stretched brackets |
| `sqrt(a)`, `root(3, a)` | square root, nth root | radical |
| `abs(a)`, `floor(a)`, `ceil(a)` | absolute value, floor, ceiling | \|a\|, ⌊a⌋, ⌈a⌉ |
| `round(a, 2)` | round to 2 decimals; a half goes to the even digit (2.5 → 2, 3.5 → 4) | round(a, 2) |
| `exp(a)`, `ln(a)`, `log(a)` | eˣ, natural log, log₁₀ | upright names |
| `sum_(i=1)^({x.count}) …` | sum over an index | Σ with limits |
| `product_(i=1)^(n) …` | product over an index | Π with limits |
| `max(…)`, `min(…)`, `avg(…)`, `mean(…)`, `sd(…)`, `median(…)` | over a list `max({x})` or arguments `max({a}, {b})` | upright names |
| `a < b`, `a <= b`, `a > b`, `a >= b`, `a = b`, `a != b` | comparisons (also `lt.eq`, `gt.eq`, `eq.not`) | <, ≤, >, ≥, =, ≠ |
| `a and b`, `a or b`, `not a` | logic | ∧, ∨, ¬ |
| `cases(a "if" c, b "otherwise")` | conditional: the first branch whose condition is true | brace with rows |
| `"text"` | a string: a label in `cases`, or compared with a text unit attribute | upright text |
| `1.5`, `1e-3`, `1 times 10^(-3)` | numbers | as written |
| `pi`, `alpha`, `mu` … | Greek letters as *symbols* in typesetting only; use `{const.pi}` for the value | Greek |
| `// comment` | ignored to end of line | not shown |

Inside `sum` and `product`, `n` is a shorthand for the count of the test's first list input, and
`{x.i}` indexes the list with the bound variable.

### 3.1 Physics helpers

| Function | Meaning |
|---|---|
| `percenterror({x}, {x.target})` | worst `(reading − target) / target × 100`, sign kept; the target is a number or a list of the same length |
| `deviation({x}, {x.target})` | worst `reading − target`, sign kept; the target is a number or a list of the same length |
| `cov({x})` | sd ÷ mean of the readings |
| `linearity({x}, {x.target})` | `(max − min) / (max + min)` of reading ÷ target; the target is a number or a list of the same length (`{x.target}` itself is a single number) |
| `worst({x})` | the value of largest magnitude, sign kept |
| `interpolate({xs}, {ys}, at)` | linear interpolation of `ys` against `xs` at `at` |
| `halfvalue({thickness}, {reading})` | thickness at which the reading falls to half of the unattenuated value, log-linear interpolation |
| `linfit({xs}, {ys})` | least-squares line; `linfit(…)_1` slope, `_2` intercept, `_3` r² |
| `polyval({xs}, {ys}, d, x)` | value at `x` of the least-squares polynomial of degree `d` (1 to 4) through `ys` against `xs` |
| `polyrsq({xs}, {ys}, d)` | r² of that polynomial fit |
| `polycoef({xs}, {ys}, d, k)` | coefficient of `x^k` (k from 0 to d) of that polynomial fit |
| `count({x})` | number of readings |

### 3.2 What is *not* Typst here

* Juxtaposition only multiplies *values*; `sqrt 2` is an error (write `sqrt(2)`).
* Operator precedence is the usual arithmetic one for evaluation; `/` typesets as a fraction of
  the two operands exactly as parsed, so what you see is what runs.
* No `#` code mode, markup, `let`, user-defined functions, or attachments other than `_` and `^`.
* Multi-letter bare words that are not functions or Greek letters are errors — a variable always
  needs braces.

Anything unsupported is a clear "not supported" error at the position, never a silently
different meaning.

### 3.3 Comparisons and logic

* Two numbers are **equal** when they differ by at most 1e-9 of the larger one, plus 1e-12
  (so `0.0000000001 = 0` is false, and `1000000.0001 = 1000000` is true).
* The other comparisons follow from that: `a < b` is true only when a and b are not equal and
  a is smaller; `a <= b` when they are equal or a is smaller; `>` and `>=` the same way. So
  `5.000000002 <= 5` is true, because the two are equal.
* `and` and `or` stop as soon as the left side decides: in `{x} > 0 or 1 / 0 > 0` a positive
  reading passes without the division ever running. `not` applies to what follows it.
* These are the formula rules a test session is saved with. A test session signed before
  these rules came in keeps the earlier ones, so it still shows and reports exactly what was
  signed: equality within 1e-9 (at least 1e-9 near zero), `<` and `>` exact, `<=` and `>=`
  within 1e-9, both sides of `and` and `or` always evaluated, and in page cells and applies
  conditions the last of a repeated constant id. Saving an amendment of such a test session
  re-evaluates it with the current rules; the testing dialog lists the tests, results and
  calculated page cells that change when it opens. If the current rules add or leave out a
  test, the dialog shows the new list of tests first and you save again.
* An infinity or a value that is not a number is compared exactly: infinity equals infinity
  and nothing equals a value that is not a number (only `!=` is true for it).
* A test session saved by a newer Olympus with newer formula rules opens read-only; open it in
  that newer Olympus to change it. Its report says so.

## 4. Values and what can go wrong

Values are numbers, booleans (from comparisons and logic), text (a `"text"` or a text unit attribute) and lists (a multi-reading input, or the
result of `linfit`). A formula's result and a `min` or `max` limit must be numbers; `pass` and a condition must be booleans.

A test becomes **Incomplete** (with a message the physicist sees) rather than Pass or Fail when:

* a reading it needs is empty, or a referenced test has no result;
* it divides by zero or produces an infinite or undefined value;
* a list function gets an empty list, or `interpolate` is asked outside its range;
* a property is used on the wrong kind of value.

The formula never crashes the app and never silently returns 0.

## 5. Limits

Each test has an optional minimum and maximum. Either may be a number or a formula; a result on
the boundary passes unless the limit is strict (below). Formulas let limits depend on the target or the unit:

```
min: -0.1 times {kvp80.target}      max: 0.1 times {kvp80.target}
max: cases(3 "if" {unit.maxKvp} > 125, 2.5 "otherwise")
```

A **strict** limit fails a result that equals it. Set `minExclusive: true` and/or `maxExclusive: true` beside `min`/`max` in the
suite file (in the designer: the "Strict" boxes under the limits). The report then prints `> 250` or `< 10 %` instead of `≥`/`≤`,
and a range with a strict end prints both ends (`> 1.00 and < 2.00`). A strict flag without its limit is an error in the suite file.
For example `"limits": { "max": "250", "maxExclusive": true }` passes 249.9, fails 250 and prints "< 250.00".

The designer's "within ± % of target" quick-fill writes the first pair for you. Results are
rounded to the test's decimals before comparison, with a half going to the even digit, the same
rule as `round()`.

## 6. Conditions

A test's **when** field is a boolean formula over unit attributes. When it is false the test is
left out of that unit's resolved suite entirely (it is not shown as Not performed):

```
{unit.tomosynthesis}
{unit.maxKvp} >= 125 and {unit.make} != "Siemens"
```

## 7. Worked examples

Each example is a complete test: inputs, formula, limits.

### 7.1 kVp accuracy (percent error)

Input `kvp80`, one reading, nominal 80. Result unit `%`, 1 decimal, limits −5 … 5.

```
percenterror({kvp80}, {kvp80.target})
```

Equivalent long form: `({kvp80.average} - {kvp80.target}) / {kvp80.target} times 100`.

### 7.2 Exposure reproducibility (coefficient of variation)

Input `exposure`, 5 readings, unit mGy. Result unit `%`, 2 decimals, max 5.

```
{exposure.cov} times 100
```

Written out with Σ, if you want the report to show the definition:

```
sqrt(sum_(i=1)^({exposure.count}) ({exposure.i} - {exposure.average})^2 / ({exposure.count} - 1)) / {exposure.average} times 100
```

### 7.3 Half-value layer by interpolation

Inputs `thickness` (n readings, mm Al) and `reading` (n readings, mGy, the first with no added
filtration). Result unit `mm Al`, 2 decimals, min from the limits table (for example 2.9 at 80 kVp).

```
halfvalue({thickness}, {reading})
```

### 7.4 mAs linearity

Two inputs with the same number of readings (n readings each): `output` (the reading at each mAs station, mGy) and `mas` (the mAs set at each station). Result
unitless, 3 decimals, max 0.1.

```
linearity({output}, {mas})
```

### 7.5 CT noise

Inputs `mean` (mean CT number of the water ROI) and `sd` (its standard deviation), one reading
each. Result `%`, 2 decimals, max 0.6.

```
{sd.average} / ({mean.average} + 1000) times 100
```

### 7.6 Collimation, a conditional limit

Input `misalignment` (mm, 4 readings: each edge). Limit depends on the source-image distance
input `sid`:

```
formula: {misalignment.worst}
max:     0.02 times {sid.average}
```

### 7.7 A derived result from another test

Test `ctdi` (Informational) records the measured CTDIvol per 100 mAs, body, in mGy. Test `ctdiCheck`
compares it with the model's expected value:

```
({test.ctdi.result} - {unit.ctdiBody}) / {unit.ctdiBody} times 100
```

### 7.8 Choosing by model

```
cases({dose.max} "if" {unit.make} = "GE", {dose.average} "otherwise")
```

### 7.9 Checklist tests

Checklist tests have no formula: they list items answered Pass, Fail or N/A and pass when no item
is Fail.

## 8. Editor help

* Type `{` to list inputs, `test.`, `unit.` and `const.` (and `probe.`, `detector.` or `collimator.` in a for-each test, `hybrid.` where the modality has a hybrid link); type `.` after an input to list its
  properties; Ctrl+Space lists functions.
* Colours: inputs blue, tests purple, unit attributes teal, constants orange, functions bold,
  numbers green, strings grey, comments muted; errors are underlined in red — hover for the
  message, click for a fix when one is offered ("`.avg` — did you mean `.average`?").
* The typeset preview updates as you type and uses the same colours for variables.
* The live preview below the formula evaluates sample readings through the real evaluator.
