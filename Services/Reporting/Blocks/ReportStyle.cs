using System;
using Olympus_2.Models.Testing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>The fixed report colours and the section and table helpers shared by the block renderers of a test report.</summary>
internal static class ReportStyle
{
    public const string Ink = "#111113";
    public const string Muted = "#5F5F66";
    public const string Rule = "#D4D4D8";
    public const string Fill = "#F4F4F5";
    public const string HeaderFill = "#E4E4E7";
    public const string FailColor = "#B42318";
    public const string PassColor = "#1E7B4B";

    /// <summary>The colour of a result status: green for Pass, red for Fail, muted for anything else.</summary>
    public static string StatusColor(string? status) => status switch
    {
        TestStatus.Pass => PassColor,
        TestStatus.Fail => FailColor,
        _ => Muted
    };

    /// <summary>A section: its title in small capitals above the body, as the test report prints each section.</summary>
    public static void Section(IContainer container, string title, Action<IContainer> body)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text(title.ToUpperInvariant()).FontSize(8).SemiBold().FontColor(Muted).LetterSpacing(0.06f);
            col.Item().Element(body);
        });
    }

    /// <summary>A table header cell.</summary>
    public static IContainer HeaderCell(IContainer container) => container.Background(HeaderFill).PaddingVertical(4).PaddingHorizontal(5);

    /// <summary>A table body cell; <paramref name="shade"/> gives the striped background when the template's table stripe is on.</summary>
    public static IContainer Cell(TableDescriptor table, bool shade, ReportContext context) =>
        table.Cell().Background(shade && context.Layout.Styles.TableStripe ? Fill : Colors.White)
            .BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(4).PaddingHorizontal(5);
}
