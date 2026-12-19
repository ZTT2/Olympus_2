using Olympus.Sync.Contracts;

namespace Olympus.Sync.Tests;

/// <summary>The tables an older app can't name in a delete of their unit (catalogue 79 to 81).</summary>
public class NewerTablesTests
{
    [Theory]
    [InlineData("MammoExams", 78, true)]
    [InlineData("MammoExams", 79, false)]
    [InlineData("MrSeriesRecords", 78, true)]
    [InlineData("DoseDrlSets", 79, true)]
    [InlineData("CtCenteringSeries", 79, true)]
    [InlineData("CtCenteringUnits", 80, false)]
    [InlineData("ContractSpecs", 80, true)]
    [InlineData("contractspecs", 81, false)]
    [InlineData("Units", 1, false)]
    public void A_table_is_unknown_to_an_app_from_before_its_catalogue(string table, int appCatalogue, bool unknown) =>
        Assert.Equal(unknown, NewerTables.IsUnknownTo(table, appCatalogue));
}
