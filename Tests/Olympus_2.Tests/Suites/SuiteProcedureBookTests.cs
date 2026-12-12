using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.Tests.Suites;

/// <summary>SUI.17 the printable procedure book of a suite version.</summary>
public class SuiteProcedureBookTests
{
    [Fact]
    public void The_book_lists_each_test_with_its_steps_limits_and_source_and_draws_a_pdf()
    {
        var definition = new SuiteDefinition
        {
            Equipment = { "Ion chamber" },
            Tests =
            {
                new SuiteTest
                {
                    Id = "kvp", Name = "kVp accuracy", Section = "Tube", Reference = "AAPM TG-233", Minutes = 15,
                    Walkthrough = new TestWalkthrough { Purpose = "Check the tube voltage.", Steps = { new WalkthroughStep { Text = "Set 80 kV" }, new WalkthroughStep { Text = " " } } }
                }
            }
        };

        var book = ProcedureBook.For(definition, "CT annual", 3, "CT", new ReportLetterhead("Test Practice", Array.Empty<string>(), null), _ => "maximum 5 %", t => t.Reference ?? "", _ => null, new DateTime(2026, 12, 11));

        var test = book.Tests.Single();
        Assert.Equal("Tube", test.Group);
        Assert.Single(test.Steps);
        Assert.Equal("maximum 5 %", test.Limits);
        Assert.Equal("AAPM TG-233", test.Source);
        Assert.Contains("Version 3", book.Subtitle, StringComparison.Ordinal);
        Assert.Contains("about 15 min", book.Subtitle, StringComparison.Ordinal);
        Assert.Equal("CT annual_Procedure Book.pdf", SuiteProcedureBookService.FileName(book));

        var pdf = SuiteProcedureBookService.GeneratePdf(book);
        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
