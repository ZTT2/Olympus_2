using Olympus.Sync.Contracts;

namespace Olympus.Sync.Tests;

/// <summary>The tables an older app can't name in a delete of their unit (catalogue 79 to 84).</summary>
public class NewerTablesTests
{
    [Theory]
    [InlineData("MammoExams", 81, true)]
    [InlineData("MammoExams", 82, false)]
    [InlineData("MrSeriesRecords", 81, true)]
    [InlineData("DoseDrlSets", 82, true)]
    [InlineData("CtCenteringSeries", 82, true)]
    [InlineData("CtCenteringUnits", 83, false)]
    [InlineData("ContractSpecs", 83, true)]
    [InlineData("contractspecs", 84, false)]
    [InlineData("Units", 1, false)]
    public void A_table_is_unknown_to_an_app_from_before_its_catalogue(string table, int appCatalogue, bool unknown) =>
        Assert.Equal(unknown, NewerTables.IsUnknownTo(table, appCatalogue));
}
