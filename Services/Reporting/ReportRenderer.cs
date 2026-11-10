using System;
using System.Collections.Generic;
using Olympus_2.Models.Reporting;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting;

/// <summary>Makes the PDF of a test report from a layout (a template version) and a report context.</summary>
public static class ReportRenderer
{
    /// <summary>Makes the PDF of one test report. A failing block is drawn as a visible box; the report is still made.</summary>
    public static byte[] Render(ReportLayout layout, ReportContext context, RenderOptions options)
        => throw new NotImplementedException();

    /// <summary>Makes one PDF of several test reports, each with its own layout and context.</summary>
    public static byte[] RenderCombined(IReadOnlyList<(ReportLayout Layout, ReportContext Context)> reports, string title, RenderOptions options)
        => throw new NotImplementedException();

    internal static byte[] Render(ReportLayout layout, ReportContext context, RenderOptions options,
        IReadOnlyDictionary<string, IBlockRenderer> renderers)
        => throw new NotImplementedException();

    /// <summary>Draws a list of blocks one under the other (used by the columns block).</summary>
    internal static void ComposeBlocks(IContainer container, IReadOnlyList<ReportBlock> blocks, ReportContext context)
        => throw new NotImplementedException();
}
