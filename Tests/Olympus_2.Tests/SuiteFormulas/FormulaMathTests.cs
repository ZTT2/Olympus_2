using Olympus_2.Models.Testing.Suites.Formulas;
using Xunit;

namespace Olympus_2.Tests.SuiteFormulas;

public class FormulaMathTests
{
    private static double Val(MathResult<double> r)
    {
        Assert.True(r.Ok, r.Message);
        return r.Value;
    }

    private static void Problem(MathResult<double> r, MathProblem expected)
    {
        Assert.False(r.Ok);
        Assert.Equal(expected, r.Problem);
        Assert.False(string.IsNullOrEmpty(r.Message));
    }

    // ------------------------------------------------------------------ rounding

    [Fact]
    public void Floor_and_ceil()
    {
        Assert.Equal(2, Val(FormulaMath.Floor(2.9)));
        Assert.Equal(-3, Val(FormulaMath.Floor(-2.1)));
        Assert.Equal(3, Val(FormulaMath.Ceil(2.1)));
        Assert.Equal(-2, Val(FormulaMath.Ceil(-2.9)));
    }

    [Theory]
    [InlineData(2.5, 0, 2)]
    [InlineData(3.5, 0, 4)]
    [InlineData(-2.5, 0, -2)]
    [InlineData(0.5, 0, 0)]
    [InlineData(1.005, 2, 1.0)]     // 1.005 is stored a little below the half, so it rounds down under either rule
    [InlineData(1.25, 1, 1.2)]
    [InlineData(-1.25, 1, -1.2)]
    [InlineData(1.35, 1, 1.4)]
    [InlineData(3.14159, 3, 3.142)]
    public void Round_takes_halves_to_the_even_digit_like_the_suite_engine(double a, double d, double expected) =>
        Assert.Equal(expected, Val(FormulaMath.Round(a, d)), 12);

    [Theory]
    [InlineData(1.5)]
    [InlineData(-1)]
    [InlineData(16)]
    public void Round_refuses_a_bad_number_of_decimals(double d) =>
        Problem(FormulaMath.Round(1.23, d), MathProblem.BadArgument);

    // ------------------------------------------------------------------ one list

    [Fact]
    public void Mean_min_max_count_median_worked_values()
    {
        var x = new[] { 3.0, 1.0, 4.0, 1.0, 5.0 };
        Assert.Equal(2.8, Val(FormulaMath.Mean(x)), 12);
        Assert.Equal(1, Val(FormulaMath.Min(x)));
        Assert.Equal(5, Val(FormulaMath.Max(x)));
        Assert.Equal(5, FormulaMath.Count(x));
        Assert.Equal(3, Val(FormulaMath.Median(x)));
        Assert.Equal(2.5, Val(FormulaMath.Median(new[] { 4.0, 1.0, 3.0, 2.0 })));
    }

    [Fact]
    public void Empty_list_has_too_few_values()
    {
        var none = new double[0];
        Problem(FormulaMath.Mean(none), MathProblem.TooFewValues);
        Problem(FormulaMath.Min(none), MathProblem.TooFewValues);
        Problem(FormulaMath.Max(none), MathProblem.TooFewValues);
        Problem(FormulaMath.Median(none), MathProblem.TooFewValues);
        Problem(FormulaMath.Worst(none), MathProblem.TooFewValues);
        Problem(FormulaMath.PercentError(none, 1.0), MathProblem.TooFewValues);
        Problem(FormulaMath.Deviation(none, 1.0), MathProblem.TooFewValues);
        Assert.Equal(0, FormulaMath.Count(none));
    }

    [Fact]
    public void Sd_is_the_sample_standard_deviation()
    {
        Assert.Equal(1.0, Val(FormulaMath.Sd(new[] { 1.0, 2.0, 3.0 })), 12);
        Assert.Equal(2.138089935299395, Val(FormulaMath.Sd(new[] { 2.0, 4.0, 4.0, 4.0, 5.0, 5.0, 7.0, 9.0 })), 12);
    }

    [Fact]
    public void Sd_and_cov_need_two_values()
    {
        Problem(FormulaMath.Sd(new[] { 5.0 }), MathProblem.TooFewValues);
        Problem(FormulaMath.Cov(new[] { 5.0 }), MathProblem.TooFewValues);
        Problem(FormulaMath.Sd(new double[0]), MathProblem.TooFewValues);
    }

    [Fact]
    public void Cov_is_sd_over_mean_and_a_zero_mean_is_not_a_number()
    {
        Assert.Equal(0.5, Val(FormulaMath.Cov(new[] { 1.0, 2.0, 3.0 })), 12);
        Problem(FormulaMath.Cov(new[] { -1.0, 1.0 }), MathProblem.NotANumber);
    }

    [Fact]
    public void Worst_keeps_the_sign_of_the_largest_magnitude()
    {
        Assert.Equal(-5, Val(FormulaMath.Worst(new[] { 1.0, -5.0, 4.0 })));
        Assert.Equal(5, Val(FormulaMath.Worst(new[] { 1.0, 5.0, -4.0 })));
        Assert.Equal(7, Val(FormulaMath.Worst(new[] { 7.0 })));
    }

    // ------------------------------------------------------------------ with a target

    [Fact]
    public void Percenterror_with_a_number_or_a_list()
    {
        Assert.Equal(-5, Val(FormulaMath.PercentError(new[] { 100.0, 95.0, 102.0 }, 100.0)), 12);
        Assert.Equal(10, Val(FormulaMath.PercentError(new[] { 11.0, 19.0 }, new[] { 10.0, 20.0 })), 12);
        Assert.Equal(-12.5, Val(FormulaMath.PercentError(new[] { 11.0, 17.5 }, new[] { 10.0, 20.0 })), 12);
    }

    [Fact]
    public void Deviation_with_a_number_or_a_list()
    {
        Assert.Equal(-5, Val(FormulaMath.Deviation(new[] { 100.0, 95.0, 102.0 }, 100.0)), 12);
        Assert.Equal(2.5, Val(FormulaMath.Deviation(new[] { 11.0, 22.5 }, new[] { 10.0, 20.0 })), 12);
    }

    [Fact]
    public void Linearity_is_max_minus_min_over_max_plus_min_of_the_ratios()
    {
        // ratios 1.0, 1.1 -> (1.1 - 1.0) / (1.1 + 1.0)
        Assert.Equal(0.1 / 2.1, Val(FormulaMath.Linearity(new[] { 10.0, 22.0 }, new[] { 10.0, 20.0 })), 12);
        Assert.Equal(0, Val(FormulaMath.Linearity(new[] { 5.0, 10.0, 15.0 }, new[] { 1.0, 2.0, 3.0 })), 12);
        Assert.Equal(0.1 / 2.1, Val(FormulaMath.Linearity(new[] { 10.0, 11.0 }, 10.0)), 12);
    }

    [Fact]
    public void Linearity_needs_two_values()
    {
        Problem(FormulaMath.Linearity(new[] { 1.0 }, 1.0), MathProblem.TooFewValues);
    }

    [Fact]
    public void Mismatched_list_lengths_report_both_counts()
    {
        var r = FormulaMath.PercentError(new[] { 1.0, 2.0, 3.0 }, new[] { 1.0, 2.0, 3.0, 4.0 });
        Problem(r, MathProblem.LengthMismatch);
        Assert.Equal(3, r.CountA);
        Assert.Equal(4, r.CountB);
        Problem(FormulaMath.Deviation(new[] { 1.0, 2.0 }, new[] { 1.0 }), MathProblem.LengthMismatch);
        Problem(FormulaMath.Linearity(new[] { 1.0, 2.0 }, new[] { 1.0, 2.0, 3.0 }), MathProblem.LengthMismatch);
    }

    [Fact]
    public void A_zero_divisor_is_not_a_number()
    {
        Problem(FormulaMath.PercentError(new[] { 1.0, 2.0 }, 0.0), MathProblem.NotANumber);
        Problem(FormulaMath.PercentError(new[] { 1.0, 2.0 }, new[] { 1.0, 0.0 }), MathProblem.NotANumber);
        Problem(FormulaMath.Linearity(new[] { 1.0, 2.0 }, 0.0), MathProblem.NotANumber);
        Problem(FormulaMath.Linearity(new[] { 1.0, -1.0 }, 1.0), MathProblem.NotANumber);
        Problem(FormulaMath.Linearity(new[] { 10.0, 12.0 }, -1.0), MathProblem.NotANumber);
        Problem(FormulaMath.Linearity(new[] { 10.0, 12.0 }, new[] { -1.0, -1.0 }), MathProblem.NotANumber);
    }

    // ------------------------------------------------------------------ curves

    [Fact]
    public void Interpolate_worked_values()
    {
        var xs = new[] { 0.0, 1.0, 2.0, 3.0 };
        var ys = new[] { 0.0, 10.0, 20.0, 40.0 };
        Assert.Equal(15, Val(FormulaMath.Interpolate(xs, ys, 1.5)), 12);
        Assert.Equal(30, Val(FormulaMath.Interpolate(xs, ys, 2.5)), 12);
        Assert.Equal(20, Val(FormulaMath.Interpolate(xs, ys, 2.0)), 12);
        Assert.Equal(0, Val(FormulaMath.Interpolate(xs, ys, 0.0)), 12);
        Assert.Equal(40, Val(FormulaMath.Interpolate(xs, ys, 3.0)), 12);
    }

    [Fact]
    public void Interpolate_outside_the_range_names_the_range()
    {
        var r = FormulaMath.Interpolate(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { 0.0, 1.0, 2.0, 3.0 }, 3.2);
        Problem(r, MathProblem.OutOfRange);
        Assert.Equal("The value 3.2 is outside the measured range 0 to 3", r.Message);
        Problem(FormulaMath.Interpolate(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, -0.1), MathProblem.OutOfRange);
    }

    [Fact]
    public void Interpolate_with_too_few_points_or_mismatched_lists()
    {
        Problem(FormulaMath.Interpolate(new[] { 1.0 }, new[] { 1.0 }, 1.0), MathProblem.TooFewValues);
        Problem(FormulaMath.Interpolate(new[] { 1.0, 2.0 }, new[] { 1.0 }, 1.5), MathProblem.LengthMismatch);
    }

    [Fact]
    public void Halfvalue_interpolates_log_linearly()
    {
        // 100 -> 50 exactly at thickness 2
        Assert.Equal(2, Val(FormulaMath.HalfValue(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { 100.0, 70.0, 50.0, 35.0 })), 12);
        // 100 -> 25 over 0..2: halves at 1 (exponential decay)
        Assert.Equal(1, Val(FormulaMath.HalfValue(new[] { 0.0, 2.0 }, new[] { 100.0, 25.0 })), 12);
        // 100, 40: target 50, fraction = ln(0.5)/ln(0.4)
        Assert.Equal(System.Math.Log(0.5) / System.Math.Log(0.4), Val(FormulaMath.HalfValue(new[] { 0.0, 1.0 }, new[] { 100.0, 40.0 })), 12);
    }

    [Fact]
    public void Halfvalue_problems()
    {
        Problem(FormulaMath.HalfValue(new[] { 0.0, 1.0 }, new[] { 100.0, 80.0 }), MathProblem.OutOfRange);
        Problem(FormulaMath.HalfValue(new[] { 0.0 }, new[] { 100.0 }), MathProblem.TooFewValues);
        Problem(FormulaMath.HalfValue(new[] { 0.0, 1.0 }, new[] { 100.0 }), MathProblem.LengthMismatch);
        Problem(FormulaMath.HalfValue(new[] { 0.0, 1.0 }, new[] { 0.0, 0.0 }), MathProblem.BadArgument);
    }

    [Fact]
    public void Linfit_gives_slope_intercept_and_r_squared()
    {
        var r = FormulaMath.LinFit(new[] { 1.0, 2.0, 3.0, 4.0 }, new[] { 3.0, 5.0, 7.0, 9.0 });
        Assert.True(r.Ok);
        Assert.Equal(2, r.Value.Slope, 12);
        Assert.Equal(1, r.Value.Intercept, 12);
        Assert.Equal(1, r.Value.RSquared, 12);

        var noisy = FormulaMath.LinFit(new[] { 1.0, 2.0, 3.0 }, new[] { 1.0, 3.0, 2.0 });
        Assert.Equal(0.5, noisy.Value.Slope, 12);
        Assert.Equal(1.0, noisy.Value.Intercept, 12);
        Assert.Equal(0.25, noisy.Value.RSquared, 12);
    }

    [Fact]
    public void Linfit_problems()
    {
        Assert.Equal(MathProblem.TooFewValues, FormulaMath.LinFit(new[] { 1.0 }, new[] { 1.0 }).Problem);
        Assert.Equal(MathProblem.LengthMismatch, FormulaMath.LinFit(new[] { 1.0, 2.0 }, new[] { 1.0 }).Problem);
        Assert.Equal(MathProblem.NotANumber, FormulaMath.LinFit(new[] { 2.0, 2.0 }, new[] { 1.0, 3.0 }).Problem);
    }

    [Fact]
    public void Linfit_of_constant_y_has_r_squared_one()
    {
        var r = FormulaMath.LinFit(new[] { 1.0, 2.0, 3.0 }, new[] { 4.0, 4.0, 4.0 });
        Assert.Equal(0, r.Value.Slope, 12);
        Assert.Equal(1, r.Value.RSquared, 12);
    }
}
