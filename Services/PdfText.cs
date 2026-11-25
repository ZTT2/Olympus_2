using System.Collections.Generic;
using Docnet.Core;
using Docnet.Core.Models;

namespace Olympus_2.Services;

/// <summary>Reads the text of a PDF file page by page (PDFium through Docnet), for the report fixtures and the golden test.</summary>
public static class PdfText
{
    /// <summary>The text of each page of the PDF, in page order. An empty page gives an empty string.</summary>
    /// <param name="pdf">The bytes of a PDF file.</param>
    public static IReadOnlyList<string> PageTexts(byte[] pdf)
    {
        // PDFium is not thread-safe: every PDF reader takes the same gate.
        lock (PdfRenderer.Gate)
        {
            using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(1.0));
            var pages = new List<string>();
            for (var index = 0; index < reader.GetPageCount(); index++)
            {
                using var page = reader.GetPageReader(index);
                pages.Add(page.GetText());
            }

            return pages;
        }
    }
}
