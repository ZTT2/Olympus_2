using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Calculation;

/// <summary>Voice entry's number reader: what Whisper hears for a reading becomes one number, or nothing.</summary>
public class SpokenNumberTests
{
    [Theory]
    [InlineData("one point two five", "1.25")]
    [InlineData("One point two five.", "1.25")]
    [InlineData("minus three", "-3")]
    [InlineData("Minus 3.", "-3")]
    [InlineData("negative zero point five", "-0.5")]
    [InlineData("12.4", "12.4")]
    [InlineData(" 12.4. ", "12.4")]
    [InlineData("-3", "-3")]
    [InlineData("−2.5", "-2.5")]
    [InlineData("12 point 4", "12.4")]
    [InlineData("twenty-five", "25")]
    [InlineData("twenty five point five", "25.5")]
    [InlineData("one hundred and five", "105")]
    [InlineData("a hundred twenty", "120")]
    [InlineData("two thousand three hundred", "2300")]
    [InlineData("1,250", "1250")]
    [InlineData("point five", "0.5")]
    [InlineData("zero point oh five", "0.05")]
    [InlineData("zero", "0")]
    [InlineData("thirteen", "13")]
    [InlineData("eighty kV", "80")]
    [InlineData("The reading is 2.84 millimetres", "2.84")]
    [InlineData("two point eight four mm aluminium", "2.84")]
    public void Spoken_readings_become_one_number(string heard, string expected) =>
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), SpokenNumber.Parse(heard));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Thank you.")]
    [InlineData("minus")]
    [InlineData("one two")]
    [InlineData("12 and 14")]
    [InlineData("one point")]
    [InlineData("twenty thirty")]
    public void No_number_or_two_numbers_give_nothing(string? heard) => Assert.Null(SpokenNumber.Parse(heard));
}
