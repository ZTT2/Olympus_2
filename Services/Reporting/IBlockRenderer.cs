using Olympus_2.Models.Reporting;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// How a test report is made: a client copy leaves out internal blocks; anchors mark blocks for the report designer preview; a PDF that gets
/// a certificate signature (Q88) is not made as PDF/A, because the signature ends that.
/// </summary>
public sealed record RenderOptions(bool ClientCopy = false, bool Anchors = false, bool NoArchive = false);

/// <summary>Draws one block type of a test report template into a PDF container.</summary>
public interface IBlockRenderer
{
    /// <summary>The block type this renderer draws (a name in the block catalogue).</summary>
    string Type { get; }

    /// <summary>Draws the block.</summary>
    void Compose(IContainer container, ReportBlock block, ReportContext context);

    /// <summary>True when the block has nothing to show, so "hide when empty" can leave it out.</summary>
    bool IsEmpty(ReportBlock block, ReportContext context) => false;
}
