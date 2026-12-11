using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// Draws a <see cref="PlainSummary"/> as the first page of a shielding report (SHD.14): a large headline with a Pass / Does not
/// pass / Not finished word, then "What we found" and "What to do". The caller breaks the page after it.
/// </summary>
public static class PlainSummaryPdf
{
    private const string Ink = "#111113", Muted = "#5F5F66", Rule = "#D4D4D8", Good = "#1E7B4D", Bad = "#B42318", Pending = "#B54708";

    public static void Compose(IContainer container, PlainSummary summary, string title, string subtitle)
    {
        var (word, colour) = summary.Passes switch
        {
            true => ("PASSES", Good),
            false => ("DOES NOT PASS", Bad),
            null => ("NOT FINISHED", Pending)
        };
        container.Column(col =>
        {
            col.Spacing(10);
            col.Item().Text("Summary in plain words").FontSize(9).FontColor(Muted);
            col.Item().Text(title).FontSize(16).SemiBold().FontColor(Ink);
            col.Item().Text(subtitle).FontSize(9).FontColor(Muted);
            col.Item().PaddingTop(6).BorderLeft(4).BorderColor(colour).PaddingLeft(10).Column(box =>
            {
                box.Spacing(4);
                box.Item().Text(word).FontSize(12).Bold().FontColor(colour);
                box.Item().Text(summary.Headline).FontSize(12).FontColor(Ink);
            });
            if (summary.Findings.Count > 0)
            {
                col.Item().PaddingTop(8).Text("What we found").FontSize(11).SemiBold();
                col.Item().LineHorizontal(0.5f).LineColor(Rule);
                foreach (var f in summary.Findings) col.Item().Text("•  " + f).FontSize(10);
            }

            if (summary.Actions.Count > 0)
            {
                col.Item().PaddingTop(8).Text("What to do").FontSize(11).SemiBold();
                col.Item().LineHorizontal(0.5f).LineColor(Rule);
                var n = 1;
                foreach (var a in summary.Actions) col.Item().Text($"{n++}.  {a}").FontSize(10);
            }

            col.Item().PaddingTop(10).Text("The pages after this one give the full working and measurements behind this summary.")
                .FontSize(8).FontColor(Muted);
        });
    }
}
