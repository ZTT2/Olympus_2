namespace Olympus_2.Models.Money;

/// <summary>Creates the tables of agreements and money (QoL D3). Only new tables: nothing here reads or changes a row that exists.</summary>
public static class MoneySchema
{
    public static void CreateTables()
    {
        ServiceAgreements.CreateTables();
        Quotes.CreateTables();
        Invoices.CreateTables();
        OutsideWork.CreateTables();
        VisitExpenses.CreateTables();
        ReplacementPlans.CreateTables();
    }
}
