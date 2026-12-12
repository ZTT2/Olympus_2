using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Documents;

namespace Olympus_2.ViewModels;

/// <summary>A row of the reading view's Used by list or bookmarks: what it is, the page, and Read at the page.</summary>
public sealed record DocumentPageRow(string Title, string Detail, IRelayCommand Read, IRelayCommand? Remove = null)
{
    public bool CanRemove => Remove is not null;
}

/// <summary>
/// The open document's Used by list (shared block #23, RES.18: stored citations and the test-suite tests whose Reference names it)
/// and its bookmarks (RES.10: named pages, also what Pick bookmark offers when a record cites a page).
/// </summary>
public sealed partial class ResourceLibraryViewModel
{
    public bool IsDocumentArticle => Article?.Item is ResourceItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUsedBy), nameof(UsedByHeading))]
    private IReadOnlyList<DocumentPageRow> _usedBy = Array.Empty<DocumentPageRow>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBookmarks))]
    private IReadOnlyList<DocumentPageRow> _bookmarks = Array.Empty<DocumentPageRow>();

    public bool HasUsedBy => UsedBy.Count > 0;
    public bool HasBookmarks => Bookmarks.Count > 0;
    public string UsedByHeading => UsedBy.Count == 0 ? "Used by" : $"Used by ({UsedBy.Count.ToString(CultureInfo.CurrentCulture)})";

    /// <summary>The new bookmark's name and page (the reading view's Add Bookmark row).</summary>
    [ObservableProperty] private string? _newBookmarkLabel;

    [ObservableProperty] private string? _newBookmarkPage;

    [ObservableProperty] private string? _bookmarkError;

    private void RebuildUsedBy()
    {
        if (Article?.Item is not ResourceItem document || document.Id is not { } id)
        {
            UsedBy = Bookmarks = Array.Empty<DocumentPageRow>();
            return;
        }
        try
        {
            UsedBy = DocumentCitations.UsedBy(document)
                .Select(u => new DocumentPageRow(u.OwnerLabel, string.Join(" · ", new[] { KindLabel(u.OwnerKind), u.PageText }.Where(s => s.Length > 0)),
                    new RelayCommand(() => ReadAt(document, u.Page))))
                .ToList();
            Bookmarks = DocumentBookmarks.Of(id)
                .Select(b => new DocumentPageRow(b.Label, b.Page is { } p ? $"p. {p}" : "",
                    new RelayCommand(() => ReadAt(document, b.Page)), new RelayCommand(() => RemoveBookmark(b.Id))))
                .ToList();
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn("Could not read the document's Used by list", e);
            UsedBy = Bookmarks = Array.Empty<DocumentPageRow>();
        }
    }

    /// <summary>What a citing record is, in words.</summary>
    public static string KindLabel(string ownerKind) => ownerKind switch
    {
        CitationOwnerKinds.SuiteTest => "Test",
        CitationOwnerKinds.TestLimit => "Test limit",
        CitationOwnerKinds.ReportBlock => "Report block",
        CitationOwnerKinds.QcProcedure => "QC procedure",
        CitationOwnerKinds.Cbt => "CBT",
        _ => ownerKind
    };

    private void ReadAt(ResourceItem document, int? page) => _ = DocumentOpener.OpenAsync(_page.Dialog, document, page);

    [RelayCommand]
    private void AddBookmark()
    {
        BookmarkError = null;
        if (Article?.Item is not ResourceItem { Id: { } id }) return;
        if (string.IsNullOrWhiteSpace(NewBookmarkLabel))
        {
            BookmarkError = "Enter a name for the bookmark.";
            return;
        }
        int? page = null;
        if (!string.IsNullOrWhiteSpace(NewBookmarkPage))
        {
            if (!int.TryParse(NewBookmarkPage.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out var p) || p < 1)
            {
                BookmarkError = "Enter the page as a whole number.";
                return;
            }
            page = p;
        }
        var label = NewBookmarkLabel;
        if ((BookmarkError = WriteOrError(() => DocumentBookmarks.Add(id, page, label), "Could not add the bookmark.")) is not null) return;
        NewBookmarkLabel = NewBookmarkPage = null;
        RebuildUsedBy();
    }

    private void RemoveBookmark(int bookmarkId)
    {
        if ((BookmarkError = WriteOrError(() => DocumentBookmarks.Delete(bookmarkId), "Could not remove the bookmark.")) is not null) return;
        RebuildUsedBy();
    }

    /// <summary>Runs a write; returns null when it worked, else the message to show (a refusal says why, a database error is logged).</summary>
    private static string? WriteOrError(Action write, string failure)
    {
        try
        {
            write();
            return null;
        }
        catch (UnauthorizedAccessException e) { return e.Message; }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn(failure, e);
            return failure;
        }
    }
}
