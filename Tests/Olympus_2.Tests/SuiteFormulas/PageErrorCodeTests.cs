using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.SuiteFormulas;
public class PageErrorCodeTests
{
    public static IEnumerable<object[]> Errors()
    {
        yield return new object[] { FormulaError.UnknownPageItem("data.kvpRun.exposure.kv1",new[] { "exposures" },2,4),"F218","Unknown page item {data.kvpRun.exposure.kv1} — did you mean exposures?" };
        yield return new object[] { FormulaError.PageIndexOutOfRange("data.kvpRun.exposures.kv1.7","Exposures",4,true,2,4),"F219","{data.kvpRun.exposures.kv1.7}: the table \"Exposures\" has 4 row labels" };
        yield return new object[] { FormulaError.RowOutsideColumn("row.mean",2,4),"F220","{row.mean} can only be used in a calculated column" };
        yield return new object[] { FormulaError.OwnedPage("kvpRun","kvpAccuracy","hvl",2,4),"F221","'kvpRun' belongs to 'kvpAccuracy'; 'hvl' can't read it" };
        yield return new object[] { FormulaError.PageFamilyNotAllowed(2,4),"F222","A page formula can only use {data.…}, {row.…}, columns of its own table, {const.…} and {unit.…}" };
        yield return new object[] { FormulaError.PageTextNotAllowed("Notes",false,2,4),"F223","\"Notes\" is a text column and can't be used in a formula" };
        yield return new object[] { FormulaError.ChoiceItemNotAllowed("Filter","Ag",2,4),"F224","\"Ag\" is not an item of \"Filter\"" };
        yield return new object[] { FormulaError.AppliesVariableNotAllowed(2,4),"F225","applies can only use choice cells, {unit.…} and {const.…}" };
        yield return new object[] { FormulaError.PageReadingCountNotAllowed(2,4),"F226","n has no meaning in a page formula; write the number or count({…})" };
        yield return new object[] { FormulaError.PageBooleanNotAllowed("Matches",2,4),"F227","\"Matches\" is a yes/no column and can't be used in a formula" };
        yield return new object[] { FormulaError.EmptyPageCell("Room temperature",2,4),"E314","\"Room temperature\" is empty" };
        yield return new object[] { FormulaError.EmptyTableCell("Exposures","Exposure 2",3,2,4),"E315","Row 3 of \"Exposures\": \"Exposure 2\" is empty" };
        yield return new object[] { FormulaError.NoUsedRows("Exposures",2,4),"E316","No rows entered in \"Exposures\"" };
        yield return new object[] { FormulaError.FailedPageCell("Error",2,new("E302","Division by zero",0,0),2,4),"E317","\"Error\", row 2, couldn't be calculated: Division by zero" };
        yield return new object[] { FormulaError.UnusedRow("Exposures",3,2,4),"E318","Row 3 of \"Exposures\" has no readings entered" };
        yield return new object[] { FormulaError.EmptyChoice("Filter",2,2,4),"E319","\"Filter\", row 2, is not chosen" };
        yield return new object[] { FormulaError.NotApplicable("Filter","None",2,4),"E320","Not applicable: \"Filter\" is \"None\"" };
    }
    [Theory] [MemberData(nameof(Errors))]
    public void Each_new_code_factory_gives_its_code_and_message(FormulaError error, string code, string message)
    {
        Assert.Equal(code,error.Code); Assert.Equal(message,error.Message); Assert.Equal(2,error.Start); Assert.Equal(4,error.Length);
    }
    [Fact] public void E320_is_not_in_IsNotPerformed() => Assert.False(FormulaError.NotApplicable("Filter","None",0,0).IsNotPerformed);
    [Theory] [MemberData(nameof(Errors))]
    public void E314_to_E319_are_not_not_performed(FormulaError error, string code, string message) { Assert.Equal(code,error.Code); Assert.Equal(message,error.Message); Assert.False(error.IsNotPerformed); }
}
