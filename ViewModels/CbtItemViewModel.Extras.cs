using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Lucide.Avalonia;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.Records;

namespace Olympus_2.ViewModels;

/// <summary>
/// What a content block carries beside its content (ideas wave CBT): saved to My Saved (CBT.08), its tags (CBT.15), the account's own
/// note (CBT.07), its questions and answers (CBT.11), related items (CBT.14), the tests it is read before (CBT.12), a video's chapters
/// (CBT.06) and caption file (CBT.05). The page fills these from one read per load; the item holds no reference to the page (D52).
/// </summary>
public sealed partial class CbtItemViewModel
{
    // ------------------------------------------------------------------ My Saved (CBT.08)

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SavedIcon), nameof(SavedTip))]
    private bool _isSaved;

    public LucideIconKind SavedIcon => IsSaved ? LucideIconKind.BookmarkCheck : LucideIconKind.Bookmark;

    public string SavedTip => IsSaved ? "Saved: click to take it off My Saved" : "Save to My Saved on the CBT start page";

    // ------------------------------------------------------------------ tags (CBT.15)

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTags))]
    private IReadOnlyList<string> _tags = [];

    public bool HasTags => Tags.Count > 0;

    // ------------------------------------------------------------------ my note (CBT.07)

    /// <summary>The signed-in account's private note on the item, as saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote), nameof(NoteChanged), nameof(NoteHeading))]
    private string? _note;

    /// <summary>The note box's text (saved with Save Note).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoteChanged))]
    private string? _noteDraft;

    public bool HasNote => !string.IsNullOrWhiteSpace(Note);

    public bool NoteChanged => (NoteDraft ?? string.Empty).Trim() != (Note ?? string.Empty).Trim();

    public string NoteHeading => HasNote ? "My Note (only you see it)" : "Add My Note (only you see it)";

    /// <summary>Sets the saved note and the box together (on load and after a save).</summary>
    public void ShowNote(string? note)
    {
        Note = note;
        NoteDraft = note;
    }

    // ------------------------------------------------------------------ questions (CBT.11)

    public BulkObservableCollection<CbtCommentRow> Comments { get; } = new();

    /// <summary>The question or answer being written.</summary>
    [ObservableProperty] private string? _commentDraft;

    public int CommentCount => Comments.Count;

    public string DiscussionHeading => Comments.Count == 0 ? "Questions" : $"Questions ({Comments.Count})";

    /// <summary>The questions are open under the block (opened by its Questions pill).</summary>
    [ObservableProperty] private bool _isDiscussionOpen;

    public void ShowComments(IEnumerable<CbtCommentRow> rows)
    {
        Comments.ReplaceAll(rows);
        OnPropertyChanged(nameof(CommentCount));
        OnPropertyChanged(nameof(DiscussionHeading));
        OnPropertyChanged(nameof(HasComments));
    }

    public bool HasComments => Comments.Count > 0;

    // ------------------------------------------------------------------ related items (CBT.14)

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRelated))]
    private IReadOnlyList<CbtRelatedRow> _related = [];

    public bool HasRelated => Related.Count > 0;

    // ------------------------------------------------------------------ Read first before tests (CBT.12)

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUsedInTests), nameof(UsedInTestsText))]
    private IReadOnlyList<string> _usedInTests = [];

    public bool HasUsedInTests => UsedInTests.Count > 0;

    public string UsedInTestsText => "Read first for: " + string.Join(", ", UsedInTests);

    // ------------------------------------------------------------------ chapters and captions (CBT.05, CBT.06)

    private IReadOnlyList<CbtChapter>? _chapters;

    /// <summary>A video's or sound's chapters, in time order.</summary>
    public IReadOnlyList<CbtChapter> Chapters => _chapters ??= CbtKinds.Plays(Kind) ? CbtChapters.Parse(Node.Chapters) : [];

    public bool HasChapters => Chapters.Count > 0;

    /// <summary>A video's or sound's caption file (an attached .srt or .vtt), or null.</summary>
    public CbtAttachmentViewModel? CaptionFile => CbtKinds.Plays(Kind) ? Attachments.FirstOrDefault(a => CbtCaptions.IsCaptionFile(a.FileName)) : null;

    public bool HasCaptions => CaptionFile is not null;
}

/// <summary>One question or answer under a CBT item (CBT.11).</summary>
public sealed class CbtCommentRow
{
    public CbtCommentRow(int itemId, RecordComment comment, bool isAnswer, bool canDelete)
    {
        ItemId = itemId;
        Comment = comment;
        IsAnswer = isAnswer;
        CanDelete = canDelete;
    }

    public int ItemId { get; }
    public RecordComment Comment { get; }
    public string Byline => Comment.Byline;
    public string Body => Comment.Body;

    /// <summary>Written by someone other than the first asker: an answer.</summary>
    public bool IsAnswer { get; }

    public LucideIconKind Icon => IsAnswer ? LucideIconKind.MessageSquareReply : LucideIconKind.MessageCircleQuestionMark;

    /// <summary>Its author or an administrator may delete it.</summary>
    public bool CanDelete { get; }
}

/// <summary>A related item under a CBT item (CBT.14): where it is, and whether staff pinned it.</summary>
public sealed record CbtRelatedRow(int OwnerId, CbtNode Node, string Where, bool IsPinned, bool CanChoose)
{
    public string Title => Node.Title;
    public LucideIconKind IconKind => CbtItemViewModel.IconOf(Node);
    public string Tip => $"{CbtItemViewModel.KindLabelOf(Node.Kind)} · {Where}{(IsPinned ? " · pinned" : "")}";
    public string PinText => IsPinned ? "Unpin it" : "Pin it: it always shows first here";
    public LucideIconKind PinIcon => IsPinned ? LucideIconKind.PinOff : LucideIconKind.Pin;
}

/// <summary>A saved item on the CBT start page's My Saved (CBT.08).</summary>
public sealed record CbtSavedRow(int NodeId, string Title, string Where, string Library, int? PageId, LucideIconKind IconKind);
