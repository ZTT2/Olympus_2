using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Opens a Resources document in the document viewer, at a page when given (shared block #23): what a citation's
/// "Reference: ACR CT Manual · p. 14" link and the Library's Read action call. Records the read for the Recent shelf (RES.01).
/// </summary>
public static class DocumentOpener
{
    public enum Outcome { Opened, MissingDocument, NoFile }

    /// <summary>Opens the referenced document at its page.</summary>
    public static Task<Outcome> OpenAsync(DialogManager dialog, DocumentReference reference) =>
        reference.Find() is { } document ? OpenAsync(dialog, document, reference.Page) : Task.FromResult(Outcome.MissingDocument);

    /// <summary>Opens the document at <paramref name="page"/> (the first page when null).</summary>
    public static Task<Outcome> OpenAsync(DialogManager dialog, ResourceItem document, int? page = null) =>
        OpenAsync(dialog, document, page, null);

    private static async Task<Outcome> OpenAsync(DialogManager dialog, ResourceItem document, int? page, DocumentSequence? sequence)
    {
        var file = document.IsNetworkLink ? await Task.Run(() => document.ResolvedFile) : document.ResolvedFile;
        if (file is null) return Outcome.NoFile;

        DocumentShelf.RecordRead(document);
        var viewer = new DocumentViewerViewModel(dialog, string.IsNullOrWhiteSpace(document.Title) ? document.FileName : document.Title, file)
        {
            StartPage = page,
            ResourceId = document.Id,   // page notes (RES.11)
            Sequence = sequence
        };
        viewer.RefreshNotes();
        dialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
        return Outcome.Opened;
    }

    /// <summary>
    /// Opens a document collection (RES.03): its documents one after another in the viewer, from <paramref name="index"/>; the viewer's
    /// Previous and Next Document move along. A document whose file is not here is passed over.
    /// </summary>
    public static async Task<Outcome> OpenCollectionAsync(DialogManager dialog, string name, IReadOnlyList<ResourceItem> documents, int index = 0)
    {
        var readable = await Task.Run(() => documents.Where(d => d.ResolvedFile is not null).ToList());
        if (readable.Count == 0) return Outcome.NoFile;
        void Open(int at) => _ = OpenAsync(dialog, readable[at], null, new DocumentSequence(name, at, readable.Count, Open));
        Open(Math.Clamp(index, 0, readable.Count - 1));
        return Outcome.Opened;
    }

    /// <summary>The message for an outcome that did not open the viewer.</summary>
    public static string? Problem(Outcome outcome) => outcome switch
    {
        Outcome.MissingDocument => "The document is no longer in Resources.",
        Outcome.NoFile => "The file could not be found.",
        _ => null
    };
}
