using System.Text;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Calculation;

/// <summary>The repeat and reject analysis (B3.23): reading a DR reject log, the rates and the TG-151 flags.</summary>
public class RejectAnalysisTests
{
    /// <summary>
    /// 200 images: room 1 takes 100 with 15 rejects (positioning 10, motion 5), room 2 takes 100 with 5 rejects (exposure 5).
    /// Chest is 120 images with 16 rejects, knee 80 with 4.
    /// </summary>
    private static string Log()
    {
        var text = new StringBuilder("Acquisition Date,Status,Reject Reason,Body Part,Operator,Station Name\n");
        for (var i = 0; i < 200; i++)
        {
            var room = i < 100 ? "DR1" : "DR2";
            var part = i % 5 < 3 ? "Chest" : "Knee";
            var (status, reason) = room == "DR1"
                ? i < 10 ? ("Rejected", "Positioning") : i < 15 ? ("Rejected", "Motion") : ("Accepted", "")
                : i < 105 ? ("Rejected", "Exposure") : ("Accepted", "");
            text.Append($"2026-11-{1 + i % 28:00},{status},{reason},{part},{(i % 2 == 0 ? "AB" : "CD")},{room}\n");
        }
        return text.ToString();
    }

    private static RejectSummary Analyse(string text, int? taken = null)
    {
        var table = CsvReader.Read(text);
        var mapping = Olympus_2.Models.Import.CsvMapping.Guess(table.Headers, RejectLogField.All, RejectLogField.Ignore);
        var (images, _) = RejectAnalysis.Read(table, mapping);
        return RejectAnalysis.Analyse(images, taken);
    }

    [Fact]
    public void Columns_are_guessed_from_common_headers()
    {
        var table = CsvReader.Read(Log());
        var mapping = Olympus_2.Models.Import.CsvMapping.Guess(table.Headers, RejectLogField.All, RejectLogField.Ignore);

        Assert.Equal([RejectLogField.Date, RejectLogField.Status, RejectLogField.Reason, RejectLogField.BodyPart, RejectLogField.Technologist, RejectLogField.Room], mapping);
    }

    [Fact]
    public void The_overall_rate_and_breakdowns()
    {
        var s = Analyse(Log());

        Assert.Equal(20, s.Rejected);
        Assert.Equal(200, s.Taken);
        Assert.Equal(10, s.RatePercent, precision: 9);
        Assert.False(s.IsOutOfRange);   // exactly 10 % is not above the investigation level
        Assert.Equal(["Positioning", "Exposure", "Motion"], s.ByReason.Select(g => g.Name));
        Assert.Equal(50, s.ByReason[0].RatePercent!.Value, precision: 9);   // a reason's share of the rejects

        var dr1 = s.ByRoom.Single(g => g.Name == "DR1");
        Assert.Equal(15, dr1.RatePercent!.Value, precision: 9);
        Assert.True(dr1.Flagged);
        Assert.False(s.ByRoom.Single(g => g.Name == "DR2").Flagged);
        Assert.Equal(new DateTime(2026, 11, 1), s.From);
    }

    [Fact]
    public void Rates_outside_5_to_10_percent_are_out_of_range_with_a_reason()
    {
        Assert.Contains("above the 10 %", Analyse(Log(), taken: 150).Verdict, StringComparison.Ordinal);
        var low = Analyse(Log(), taken: 1000);
        Assert.True(low.IsOutOfRange);
        Assert.Contains("being recorded", low.Verdict, StringComparison.Ordinal);
        Assert.True(low.TakenTyped);
        Assert.All(low.ByRoom, g => Assert.Null(g.RatePercent));   // a rejects-only count gives no per-room rate
    }

    [Theory]
    [InlineData("Rejected", false, true)]
    [InlineData("REPEAT", false, true)]
    [InlineData("Accepted", false, false)]
    [InlineData("Sent to PACS", false, false)]
    [InlineData("Y", false, true)]
    [InlineData("Y", true, false)]
    [InlineData("Unknown", false, null)]
    public void Status_words(string text, bool yesMeansAccepted, bool? rejected) =>
        Assert.Equal(rejected, RejectAnalysis.StatusOf(text, yesMeansAccepted));

    [Fact]
    public void Without_a_status_column_a_row_with_a_reason_is_a_reject()
    {
        var s = Analyse("Date,Reason\n2026-11-01,Positioning\n2026-11-01,\n2026-11-02,\n2026-11-02,Motion\n");

        Assert.Equal(2, s.Rejected);
        Assert.Equal(4, s.Taken);
    }

    [Fact]
    public void The_dialog_reads_a_log_and_makes_a_report()
    {
        var vm = new RejectAnalysisViewModel(null, "North Clinic");
        vm.Load(Log(), "rejects.csv");

        Assert.True(vm.HasSummary);
        Assert.Null(vm.Problem);
        Assert.True(vm.SaveReportCommand.CanExecute(null));

        vm.Columns.Single(c => (RejectLogField)c.Field == RejectLogField.Status).Field = RejectLogField.Ignore;
        vm.Columns.Single(c => (RejectLogField)c.Field == RejectLogField.Reason).Field = RejectLogField.Ignore;
        Assert.False(vm.HasSummary);
        Assert.Contains("reject reason column", vm.Problem, StringComparison.Ordinal);

        var pdf = RejectAnalysisPdf.GeneratePdf("North Clinic", "rejects.csv", Analyse(Log()));
        Assert.True(pdf.Length > 1000);
    }

    [Fact]
    public void A_rejects_only_log_asks_for_the_images_taken_instead_of_showing_100_percent()
    {
        var vm = new RejectAnalysisViewModel(null, "North Clinic");
        vm.Load("Date,Reason\n2026-11-01,Positioning\n2026-11-02,Motion\n", "rejects.csv");

        Assert.False(vm.HasSummary);
        Assert.Contains("number of images taken", vm.Problem, StringComparison.Ordinal);

        vm.TakenText = "40";
        Assert.True(vm.HasSummary);
        Assert.Equal(5, vm.Summary!.RatePercent, precision: 9);
    }
}
