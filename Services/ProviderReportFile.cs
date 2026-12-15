using System;
using System.Collections.Generic;
using System.Linq;
using Docnet.Core.Exceptions;
using Olympus.Sync.Contracts;

namespace Olympus_2.Services;

/// <summary>The page texts of a provider's report (Q38), and whether it has more pages than one import reads.</summary>
public sealed record ProviderReportText(IReadOnlyList<string> Pages, int PageCount)
{
    /// <summary>"Only the first 100 of 240 pages were read."; null when every page was.</summary>
    public string? LimitNotice => PageCount > Pages.Count ? $"Only the first {Pages.Count} of {PageCount} pages were read." : null;
}

/// <summary>
/// Opens the PDF of a provider's report (Q38) for its text only: nothing in it is run or followed, with limits on its size, pages and
/// text. A file that can't be used says why in plain words.
/// </summary>
public static class ProviderReportFile
{
    public const int MaxPages = 100;

    /// <summary>A page with more text than this is cut: no report page is this full.</summary>
    public const int MaxPageText = 100_000;

    public const string NotPdf = "This file is not a PDF. Choose the report as a PDF file.";
    public const string NoText = "This PDF has no text: it is a scan, so Olympus can't read it. Type its results into a spreadsheet and use Import Past Results.";

    public static ProviderReportText Read(byte[] data)
    {
        if (data.LongLength > SyncPayload.MaxBlobColumnBytes) throw new InvalidOperationException(Models.Testing.PastResults.PastResultFile.TooLarge);
        // The signature can stand a little behind the start of the file.
        if (data.AsSpan(0, Math.Min(data.Length, 1024)).IndexOf("%PDF-"u8) < 0) throw new InvalidOperationException(NotPdf);
        IReadOnlyList<string> pages;
        int count;
        try
        {
            pages = PdfText.PageTexts(data, MaxPages, out count);
        }
        catch (DocnetException e)
        {
            throw new InvalidOperationException("Olympus can't open this PDF. It can be damaged or protected with a password. Save a copy without a password and try again.", e);
        }

        if (!pages.Any(p => p.Count(char.IsLetterOrDigit) > 0)) throw new InvalidOperationException(NoText);
        return new ProviderReportText(pages.Select(p => p.Length > MaxPageText ? p[..MaxPageText] : p).ToList(), count);
    }
}
