using System;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The start-verification dialog (New verification): the date defaults to today and is required.</summary>
public class ShieldingVerificationStartTests
{
    [Fact]
    public void Date_defaults_to_today()
    {
        var vm = new ShieldingVerificationStartViewModel(new DialogManager(), "Site", "Unit", "Design", 2);
        Assert.Equal(DateTime.Today, vm.Date);
    }

    [Fact]
    public void Validate_requires_a_date()
    {
        Assert.NotNull(ShieldingVerificationStartViewModel.Validate(null));
        Assert.Null(ShieldingVerificationStartViewModel.Validate(DateTime.Today));
    }

    [Theory]
    [InlineData(1, "1 barrier to survey")]
    [InlineData(3, "3 barriers to survey")]
    public void Barrier_summary_pluralises(int count, string expected)
    {
        var vm = new ShieldingVerificationStartViewModel(new DialogManager(), "Site", "Unit", "Design", count);
        Assert.Equal(expected, vm.BarrierSummary);
    }
}
