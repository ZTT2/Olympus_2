using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Documents;
using Olympus_2.Models.Records;

namespace Olympus_2.ViewModels;

/// <summary>Where the viewer is in a document collection (RES.03): its name, this document's place, and how to open another.</summary>
public sealed record DocumentSequence(string Name, int Index, int Count, Action<int> Open)
{
    /// <summary>"Annual ACR packet · 2 of 5".</summary>
    public string Text => $"{Name} · {(Index + 1).ToString(CultureInfo.CurrentCulture)} of {Count.ToString(CultureInfo.CurrentCulture)}";
}

/// <summary>A note in the viewer's Notes panel: the note, Go to its page, and Delete for its author or an administrator.</summary>
public sealed record DocumentNoteRow(DocumentNote Note, bool IsOnPage, bool CanDelete, IRelayCommand GoTo, IRelayCommand Delete)
{
    public string PageText => Note.PageText;
    public string Byline => Note.Byline;
    public string? Quote => Note.Quote;
    public bool HasQuote => Note.HasQuote;
    public string Text => Note.Text;
    public bool HasText => Note.Text.Length > 0;
}

/// <summary>
/// Highlights and notes on a Resources document's pages (RES.11; glossary: document note): a Notes panel beside the page lists the
/// notes the account may see (its private ones and every shared one), those on the page shown first; a note is written on the shown
/// page, with an optional highlighted passage (typed, or a Find hit's), private by default or shared with the practice. Also the
/// collection's Previous and Next Document (RES.03).
/// </summary>
public partial class DocumentViewerViewModel
{
    /// <summary>The Resources document shown (null for a report or other file): what notes are kept on.</summary>
    public int? ResourceId { get; init; }

    /// <summary>The collection being read, when the viewer was opened from one.</summary>
    public DocumentSequence? Sequence { get; init; }

    public bool HasSequence => Sequence is not null;
    public string SequenceText => Sequence?.Text ?? string.Empty;
    public bool CanPreviousDocument => Sequence is { Index: > 0 };
    public bool CanNextDocument => Sequence is { } s && s.Index < s.Count - 1;

    [RelayCommand(CanExecute = nameof(CanPreviousDocument))]
    private void PreviousDocument() => OpenInSequence(-1);

    [RelayCommand(CanExecute = nameof(CanNextDocument))]
    private void NextDocument() => OpenInSequence(1);

    private void OpenInSequence(int step)
    {
        if (Sequence is not { } sequence) return;
        _dialog.Close(this);
        sequence.Open(sequence.Index + step);
    }

    private List<DocumentNote> _notes = new();

    [ObservableProperty] private bool _isNotesOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    private IReadOnlyList<DocumentNoteRow> _noteRows = Array.Empty<DocumentNoteRow>();

    [ObservableProperty] private string? _newNoteText;
    [ObservableProperty] private string? _newNoteQuote;

    /// <summary>The new note is shared with the practice (off: only its author sees it).</summary>
    [ObservableProperty] private bool _newNoteShared;

    [ObservableProperty] private string? _noteError;

    public bool HasNotes => NoteRows.Count > 0;

    /// <summary>Notes can be kept on this file (a Resources document).</summary>
    public bool SupportsNotes => ResourceId is not null;

    /// <summary>The signed-in account may write notes (staff).</summary>
    public bool CanAddNotes => SupportsNotes && RecordComments.CanComment(GlobalConfig.currentUser, DocumentLibraryTables.DocumentEntity, CommentKind.Private);

    /// <summary>"Notes (3)", with how many are on the shown page when any are.</summary>
    public string NotesButtonText
    {
        get
        {
            if (_notes.Count == 0) return "Notes";
            var here = _notes.Count(IsOnShownPage);
            return here > 0 ? $"Notes ({here} here, {_notes.Count} in all)" : $"Notes ({_notes.Count})";
        }
    }

    /// <summary>"New note on page 4" or "New note on this document".</summary>
    public string NewNoteHeading => NotePage is { } p ? $"New note on page {p.ToString(CultureInfo.CurrentCulture)}" : "New note on this document";

    /// <summary>The page a new note goes on: the shown page of a PDF, else none (the whole document).</summary>
    private int? NotePage => IsPdf && PageCount > 0 ? PageNumber : null;

    private bool IsOnShownPage(DocumentNote note) => note.Page is { } p && NotePage == p;

    /// <summary>Reads the document's notes again (on opening, after a change).</summary>
    public void RefreshNotes()
    {
        if (ResourceId is not { } id) return;
        try
        {
            _notes = DocumentNotes.Of(id, GlobalConfig.currentUser?.UserId);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogServiceWarn("Could not read the document's notes", e);
            _notes = new List<DocumentNote>();
        }
        RebuildNoteRows();
    }

    private void RebuildNoteRows()
    {
        var me = GlobalConfig.currentUser;
        NoteRows = _notes.OrderByDescending(IsOnShownPage).ThenBy(n => n.Page ?? 0).ThenBy(n => n.Comment.CreatedAt)
            .Select(n => new DocumentNoteRow(n, IsOnShownPage(n),
                me is not null && (n.Comment.AuthorId == me.UserId || me.IsAdministrator),
                new RelayCommand(() => { if (n.Page is { } p) _ = GoToPage(p); }),
                new RelayCommand(() => DeleteNote(n))))
            .ToList();
        OnPropertyChanged(nameof(NotesButtonText));
        OnPropertyChanged(nameof(NewNoteHeading));
    }

    [RelayCommand]
    private void AddNote()
    {
        NoteError = null;
        if (ResourceId is not { } id || GlobalConfig.currentUser is not { } me) return;
        try
        {
            DocumentNotes.Add(id, NotePage, NewNoteQuote, NewNoteText ?? string.Empty, NewNoteShared, me);
        }
        catch (InvalidOperationException e)
        {
            NoteError = e.Message;
            return;
        }
        catch (UnauthorizedAccessException e)
        {
            NoteError = e.Message;
            return;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogServiceWarn("Could not save a document note", e);
            NoteError = "Could not save the note.";
            return;
        }
        NewNoteText = NewNoteQuote = null;
        RefreshNotes();
    }

    private void DeleteNote(DocumentNote note)
    {
        NoteError = null;
        if (GlobalConfig.currentUser is not { } me) return;
        try
        {
            DocumentNotes.Delete(note.Id, me);
        }
        catch (UnauthorizedAccessException e)
        {
            NoteError = e.Message;
            return;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogServiceWarn("Could not delete a document note", e);
            NoteError = "Could not delete the note.";
            return;
        }
        RefreshNotes();
    }

    /// <summary>A Find hit's Note: go to its page and start a note that highlights its passage.</summary>
    [RelayCommand]
    private async System.Threading.Tasks.Task NoteOnHit(DocumentFindHit? hit)
    {
        if (hit is null || !CanAddNotes) return;
        await GoToHit(hit);
        NewNoteQuote = hit.Snippet.Trim('…', ' ');
        IsNotesOpen = true;
    }

    private static void LogServiceWarn(string message, Exception e) => Services.LogService.Warn(message, e);
}
