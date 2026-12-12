using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Documents;

/// <summary>
/// A document page reference (shared block #23): a Resources document, named by its Uid, and optionally a page. Stored by a citing
/// record as one token, <c>doc:{uid}</c> or <c>doc:{uid}#p{page}</c>, so it survives a title change and syncs. Shown as
/// "Reference: ACR CT Manual · p. 14"; <see cref="DocumentOpener"/> opens the viewer at the page.
/// </summary>
public sealed record DocumentReference(string ResourceUid, int? Page = null)
{
    public const string Prefix = "doc:";
    private const string PageMark = "#p";

    /// <summary>The stored token.</summary>
    public string Token => Prefix + ResourceUid + (Page is { } p ? PageMark + p.ToString(CultureInfo.InvariantCulture) : "");

    public override string ToString() => Token;

    /// <summary>A reference to a saved document (null when it has no Uid yet); pages below 1 mean no page.</summary>
    public static DocumentReference? For(ResourceItem? document, int? page = null) =>
        string.IsNullOrWhiteSpace(document?.Uid) ? null : new DocumentReference(document.Uid, page is > 0 ? page : null);

    /// <summary>Reads a token; anything else (free text, a blank) is null.</summary>
    public static DocumentReference? Parse(string? token)
    {
        var text = token?.Trim();
        if (text is null || !text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;
        text = text[Prefix.Length..];
        int? page = null;
        var mark = text.IndexOf(PageMark, StringComparison.OrdinalIgnoreCase);
        if (mark >= 0)
        {
            if (!int.TryParse(text[(mark + PageMark.Length)..], NumberStyles.None, CultureInfo.InvariantCulture, out var p) || p < 1) return null;
            page = p;
            text = text[..mark];
        }
        return text.Length == 0 || text.Any(char.IsWhiteSpace) ? null : new DocumentReference(text, page);
    }

    /// <summary>The referenced document among <paramref name="documents"/> (all Resources documents when null).</summary>
    public ResourceItem? Find(IEnumerable<ResourceItem>? documents = null) =>
        (documents ?? ReferenceDataManager.GetResources()).FirstOrDefault(d => string.Equals(d.Uid, ResourceUid, StringComparison.OrdinalIgnoreCase));

    /// <summary>"ACR CT Manual · p. 14"; "Missing document" when the document was deleted.</summary>
    public string Describe(ResourceItem? document) =>
        (document?.Title ?? MissingDocument) + (Page is { } p ? $" · p. {p.ToString(CultureInfo.InvariantCulture)}" : "");

    /// <summary>The citation line a citing record shows: "Reference: ACR CT Manual · p. 14".</summary>
    public string Citation(ResourceItem? document) => "Reference: " + Describe(document);

    public const string MissingDocument = "Missing document";

    /// <summary>
    /// A reference field as people read it (SUI.03): a <c>doc:</c> token becomes "ACR CT Manual · p. 31"; free text ("AAPM TG-233") and a
    /// blank are returned as they are (trimmed). Never throws: when the documents cannot be read the token's page is still shown.
    /// </summary>
    public static string Readable(string? text, IEnumerable<ResourceItem>? documents = null)
    {
        if (Parse(text) is not { } reference) return text?.Trim() ?? string.Empty;
        ResourceItem? document = null;
        try { document = reference.Find(documents); }
        catch (Microsoft.Data.Sqlite.SqliteException) { /* shown as a missing document */ }
        return reference.Describe(document);
    }
}
