namespace Olympus.Sync.Contracts;

/// <summary>The tables of agreements and money (QoL D3, catalogue 72). All staff only: no client or trainee account ever receives one.</summary>
public static partial class SyncSchema
{
    private static TableDef[] MoneyTableDefs()
    {
        const SyncGroup B = SyncGroup.EditableRecords;
        return
        [
            Root(MoneyTables.Agreements, B,
                "ID# Title SiteID>?Sites HealthSystemID>?HealthSystems StartDate EndDate Renews NoticeDays Reference Notes CreatedBy CreatedDate ModifiedDate",
                note: "Q30: what a client's service agreement includes. For one site or one health system. EndDate is the renewal date (Renews = 1) or the last day. " +
                      "No price is in this table or its lines (AgreementPrices). Every staff account reads it, administrators write it."),
            Child("ServiceAgreementLines", MoneyTables.Agreements, "AgreementID",
                "ID# AgreementID>ServiceAgreements LineKey SortOrder Description Covers Modality UnitID>?Units TimesPerYear Per", sortKey: "SortOrder",
                note: "Covers: Unit, Modality or Any. A line for a unit that is gone covers nothing. Per: what one price pays for (Test, Visit or Year)."),
            Root(MoneyTables.Prices, B, "ID# AgreementID>ServiceAgreements Currency ModifiedDate", natural: ["AgreementID"],
                note: "Q30: the price list of one agreement, apart from it so a staff account without price access never receives it (PriceReadCheck)."),
            Child("AgreementPriceLines", MoneyTables.Prices, "PriceID", "ID# PriceID>AgreementPrices LineKey Price NoTax", sortKey: "LineKey",
                note: "The price of the agreement line with the same LineKey, as a decimal text."),
            Root(MoneyTables.Quotes, B,
                "ID# Number State AgreementID>?ServiceAgreements SiteID>?Sites HealthSystemID>?HealthSystems ClientName BillTo Currency TaxLabel TaxRate QuoteDate ValidUntil Notes " +
                "IssuedBy IssuedDate DecidedBy DecidedDate DecisionNote PlannedDate CreatedBy CreatedDate ModifiedDate",
                note: "Q92: State Draft, Issued, Accepted, Declined or Withdrawn. Number is given by the sync service when it accepts an issued quote. An issued quote is locked."),
            Child("QuoteLines", MoneyTables.Quotes, "QuoteID",
                "ID# QuoteID>Quotes SortOrder LineKey Description SiteID>?Sites UnitID>?Units Modality Quantity UnitPrice NoTax Amount TaxAmount IsWork", sortKey: "SortOrder",
                note: "IsWork = 1: the line becomes planned work when the quote is accepted."),
            Root(MoneyTables.Invoices, B,
                "ID# Kind Number State CreditsID>?Invoices AgreementID>?ServiceAgreements SiteID>?Sites HealthSystemID>?HealthSystems ClientName BillTo Currency TaxLabel TaxRate " +
                "InvoiceDate DueDate PaymentText Notes Reason IssuedBy IssuedDate SentDate PaidDate PaidReference VoidedBy VoidedDate VoidReason CreatedBy CreatedDate ModifiedDate",
                note: "Q93: Kind Invoice or Credit; State Draft, Issued or Void. Number is given by the sync service when it accepts an issued document, one series for each kind. " +
                      "An issued document is locked: only its sent date, its payment mark and Void with a reason come after (MoneyWriteCheck)."),
            Child("InvoiceLines", MoneyTables.Invoices, "InvoiceID",
                "ID# InvoiceID>Invoices SortOrder VisitDate SiteID>?Sites Description Quantity UnitPrice NoTax Amount TaxAmount", sortKey: "SortOrder",
                note: "VisitDate with SiteID is the visit the line bills: a visit is on one invoice only."),
            Root(MoneyTables.OutsideWork, B, "ID# Kind SiteID>Sites VisitDate SessionID>?TestSessions Reason MarkedBy MarkedDate", site: "SiteID", siteIsParent: true,
                note: "Q30: work outside the agreement, marked on a visit (Kind Visit: site and day) or a test (Kind Test: SessionID) with a reason. It blocks nothing. Staff only."),
            Root(MoneyTables.Expenses, B,
                "ID# SiteID>Sites VisitDate UserID>?Users PersonName Kind Amount Currency Note ReceiptName Receipt CreatedDate ModifiedDate", site: "SiteID",
                owner: "UserID", privateRows: "1 = 1", administratorsReadPrivate: true,
                note: "Q47: parking, hotel, meal and other costs of a visit with the receipt photo inside the row (a small JPEG with no metadata). Its own account and administrators " +
                      "read it, nobody else. It outlives its account (UserID empty, PersonName stays)."),
            Root(MoneyTables.ReplacementPlans, B,
                "ID# UnitID>Units EndOfSupport EndOfSupportSource ReplaceByYear ReplaceByReason ModifiedBy ModifiedDate", natural: ["UnitID"], site: "UnitID>Units.SiteID",
                note: "Q94: what staff typed for the capital planning report: a unit's end of support with its source, and a replace-by year with its reason. Staff only.")
        ];
    }
}
