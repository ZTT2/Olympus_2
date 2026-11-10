using System;
using System.Collections.Generic;
using Olympus_2.Models.Reporting;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>The block renderers that lay out other content: columns, a typeset formula and a chart.</summary>
public static class LayoutBlocks
{
    /// <summary>The columns, formula and chart block renderers.</summary>
    public static IReadOnlyList<IBlockRenderer> All { get; } = new IBlockRenderer[]
    {
        new ColumnsBlockRenderer(),
        new FormulaBlockRenderer(),
        new ChartBlockRenderer()
    };
}

/// <summary>Draws the children of a columns block side by side, in the relative widths of the block.</summary>
internal sealed class ColumnsBlockRenderer : IBlockRenderer
{
    /// <inheritdoc />
    public string Type => "columns";

    /// <inheritdoc />
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var widths = block.Numbers("widths");
        if (widths.Count == 0) widths = new[] { 1.0, 1.0 };
        var children = block.Children;
        container.Row(row =>
        {
            row.Spacing(12);
            for (var i = 0; i < widths.Count; i++)
            {
                var cell = row.RelativeItem((float)Math.Max(widths[i], 0.01));
                var blocks = children is not null && i < children.Count ? children[i] : new List<ReportBlock>();
                ReportRenderer.ComposeBlocks(cell, blocks, context);
            }
        });
    }
}

/// <summary>Draws the typeset formula of one test, and its shown work when the block asks for it.</summary>
internal sealed class FormulaBlockRenderer : IBlockRenderer
{
    private const float FormulaShare = 6f;
    private const float RestShare = 4f;

    /// <inheritdoc />
    public string Type => "formula";

    /// <inheritdoc />
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var testId = block.Str("testId") ?? string.Empty;
        if (!context.Bitmaps.TryGetValue($"formula:{testId}", out var formula)) return;
        context.Bitmaps.TryGetValue($"work:{testId}", out var work);
        var showWork = block.Flag("showWork") && work is not null;
        container.Column(col =>
        {
            col.Spacing(4);
            col.Item().Row(row =>
            {
                row.RelativeItem(FormulaShare).MaxHeight(200).Image(formula).FitArea();
                row.RelativeItem(RestShare);
            });
            if (showWork)
                col.Item().Row(row =>
                {
                    row.RelativeItem(FormulaShare).MaxHeight(200).Image(work!).FitArea();
                    row.RelativeItem(RestShare);
                });
        });
    }
}

/// <summary>Draws a chart bitmap made by the report context builder, under the block's title.</summary>
internal sealed class ChartBlockRenderer : IBlockRenderer
{
    /// <inheritdoc />
    public string Type => "chart";

    /// <inheritdoc />
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var title = block.Str("title");
        if (string.IsNullOrWhiteSpace(title)) Body(container, block, context);
        else ReportStyle.Section(container, title, c => Body(c, block, context));
    }

    private static void Body(IContainer container, ReportBlock block, ReportContext context)
    {
        if (context.Bitmaps.TryGetValue($"chart:{block.Id}", out var bitmap))
        {
            var height = (float)Math.Max(block.Num("height") ?? 160, 20);
            container.Height(height).Image(bitmap).FitHeight();
        }
        else
        {
            container.Text("No chart data").FontSize(8).FontColor(ReportStyle.Muted);
        }
    }
}
