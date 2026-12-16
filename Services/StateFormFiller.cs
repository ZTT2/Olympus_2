using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PdfSharp.Pdf;
using PdfSharp.Pdf.AcroForms;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Fonts;
using PdfSharp.Pdf.IO;

namespace Olympus_2.Services;

/// <summary>One fillable field of a PDF form: its name, its kind (Text, Check box, Choice, Other) and the values a choice offers.</summary>
public sealed record FormFieldInfo(string Name, string Kind, IReadOnlyList<string> Options)
{
    public bool IsFillable => Kind is "Text" or "Check box" or "Choice";
}

/// <summary>What a fill did: the PDF, the fields that were left as they were with the reason, and what was taken out of the copy (an XFA part, JavaScript).</summary>
public sealed record FormFillResult(byte[] Pdf, IReadOnlyList<string> Left, IReadOnlyList<string> Removed);

/// <summary>
/// Reads the AcroForm fields of a state's PDF form and fills them (Q50; PDFsharp, MIT licence). The filled form is a file for the person to check and save: Olympus never sends it, and it
/// is not signed or flattened here. A PDF with no fillable fields says so.
/// </summary>
public static class StateFormFiller
{
    static StateFormFiller()
    {
        // PDFsharp asks for a font when it reads a field's default appearance; one bundled face answers for every family (the reader draws the form's own font).
        if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.FontResolver = new BundledFontResolver();
    }

    private sealed class BundledFontResolver : IFontResolver
    {
        private const string Face = "Montserrat-Regular";

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) => new(Face);

        public byte[]? GetFont(string faceName)
        {
            using var stream = typeof(StateFormFiller).Assembly.GetManifestResourceStream("ReportFonts." + Face + ".ttf");
            if (stream is null) return null;
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }
    }

    public const string NoFields = "This PDF has no fillable fields. Ask the state for the fillable version of the form.";

    public const int MaxBytes = 25 * 1024 * 1024;

    private static IReadOnlyList<FormFieldInfo> FieldsCore(byte[] pdf)
    {
        using var document = Open(pdf, PdfDocumentOpenMode.Import);
        var form = FormOf(document);
        if (form is null || form.Fields.Names.Length == 0) throw new InvalidDataException(NoFields);
        return form.Fields.Names.Select(name => Describe(name, form.Fields[name])).ToList();
    }

    private static string KindOf(PdfAcroField? field) => field switch
    {
        PdfTextField => "Text",
        PdfCheckBoxField => "Check box",
        PdfComboBoxField or PdfListBoxField => "Choice",
        _ => "Other"
    };

    private static FormFieldInfo Describe(string name, PdfAcroField? field) => new(name, KindOf(field), field switch
    {
        PdfComboBoxField or PdfListBoxField => OptionsOf(field),
        _ => []
    });

    public static IReadOnlyList<FormFieldInfo> Fields(byte[] pdf) => Guard(() => FieldsCore(pdf));

    /// <summary>Fills the fields named in <paramref name="values"/> (field name to text). A check box is ticked by "yes", "true", "1", "x" or "signed"; a choice takes a value it offers. An XFA part and JavaScript are not copied (<see cref="FormFillResult.Removed"/>).</summary>
    public static FormFillResult Fill(byte[] pdf, IReadOnlyDictionary<string, string> values) => Guard(() => FillCore(pdf, values));

    /// <summary>Reading and filling fail the same way on a damaged form: one message, never a stack trace.</summary>
    private static T Guard<T>(Func<T> work)
    {
        try { return work(); }
        catch (Exception ex) when (ex is not InvalidDataException and not OutOfMemoryException and not OperationCanceledException)   // PDFsharp throws a plain Exception for a damaged file
        {
            throw new InvalidDataException("Olympus can't read this PDF form (it may be damaged): " + ex.Message, ex);
        }
    }

    /// <summary>Fills the fields named in <paramref name="values"/> (field name to text). A check box is ticked by "yes", "true", "1", "x" or "signed"; a choice takes a value it offers.</summary>
    private static FormFillResult FillCore(byte[] pdf, IReadOnlyDictionary<string, string> values)
    {
        using var document = Open(pdf, PdfDocumentOpenMode.Modify);
        var form = FormOf(document);
        if (form is null || form.Fields.Names.Length == 0) throw new InvalidDataException(NoFields);
        var left = new List<string>();
        foreach (var (name, text) in values)
        {
            var field = form.Fields[name];
            switch (field)
            {
                case PdfTextField t:
                    t.Text = text;
                    break;
                case PdfCheckBoxField c:
                    c.Checked = text.Trim().ToLowerInvariant() is "yes" or "true" or "1" or "x" or "signed";
                    break;
                case PdfComboBoxField combo:
                    if (OptionsOf(combo).Contains(text)) combo.Value = new PdfString(text);
                    else left.Add($"{name}: \"{text}\" is not one of the choices");
                    break;
                case PdfListBoxField list:
                    if (OptionsOf(list).Contains(text)) list.Value = new PdfString(text);
                    else left.Add($"{name}: \"{text}\" is not one of the choices");
                    break;
                default:
                    left.Add($"{name}: this kind of field is not filled");
                    break;
            }
        }

        // An XFA form carries its own copy of the fields that a reader may show instead of these, and document JavaScript runs in a reader: neither goes into the copy.
        var removed = new List<string>();
        if (form.Elements.ContainsKey("/XFA")) { form.Elements.Remove("/XFA"); removed.Add("the XFA part (a reader shows the fields you see here)"); }
        var catalog = document.Internals.Catalog;
        if (catalog.Elements.GetDictionary("/Names") is { } names && names.Elements.ContainsKey("/JavaScript")) { names.Elements.Remove("/JavaScript"); removed.Add("document JavaScript"); }
        if (catalog.Elements.ContainsKey("/AA")) { catalog.Elements.Remove("/AA"); removed.Add("document actions"); }
        if (catalog.Elements.GetDictionary("/OpenAction") is { } open && open.Elements.GetName("/S") == "/JavaScript") { catalog.Elements.Remove("/OpenAction"); removed.Add("an action that runs when the form opens"); }
        if (!form.Elements.ContainsKey("/NeedAppearances")) form.Elements.SetBoolean("/NeedAppearances", true);   // the reader draws the values
        using var output = new MemoryStream();
        document.Save(output);
        return new FormFillResult(output.ToArray(), left, removed);
    }

    /// <summary>The values a choice field offers (its /Opt list: a text, or a pair of export value and shown text).</summary>
    private static List<string> OptionsOf(PdfAcroField? field)
    {
        var result = new List<string>();
        if (field?.Elements.GetObject("/Opt") is not PdfArray array) return result;
        foreach (var item in array.Elements)
        {
            var value = item is PdfReference reference ? reference.Value : item;
            if (value is PdfString text) result.Add(text.Value);
            else if (value is PdfArray pair && pair.Elements.Count > 0 && pair.Elements[0] is PdfString first) result.Add(first.Value);
        }

        return result;
    }

    private static PdfAcroForm? FormOf(PdfDocument document) => document.Internals.Catalog.Elements.ContainsKey("/AcroForm") ? document.AcroForm : null;

    private static PdfDocument Open(byte[] pdf, PdfDocumentOpenMode mode)
    {
        if (pdf.Length == 0 || pdf.Length > MaxBytes) throw new InvalidDataException("The PDF is empty or over 25 MB.");
        try { return PdfReader.Open(new MemoryStream(pdf), mode); }
        catch (PdfReaderException ex) { throw new InvalidDataException("Olympus can't read this PDF form (it may be damaged): " + ex.Message, ex); }
    }
}
