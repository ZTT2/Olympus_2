using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Records;

namespace Olympus_2.ViewModels;

/// <summary>TST.15: the comments pinned to this test in the peer review mode, and the box to add one.</summary>
public partial class TestEntryViewModel
{
    /// <summary>The comments pinned to this test, oldest first.</summary>
    public ObservableCollection<RecordComment> Comments { get; } = new();

    public bool HasComments => Comments.Count > 0;

    /// <summary>The card's Comments button shows: comments can be added now, or the test has some.</summary>
    public bool ShowCommentsButton => HasComments || _owner.CanPinTestComments;

    public bool CanAddComment => _owner.CanPinTestComments;

    /// <summary>"2 comments", or "Comment on this test".</summary>
    public string CommentsTip => HasComments ? $"{Comments.Count.Plural("comment")} on this test" : "Comment on this test (the author sees it on this card)";

    /// <summary>The count on the Comments button; empty without comments.</summary>
    public string CommentCountText => HasComments ? Comments.Count.ToString(System.Globalization.CultureInfo.CurrentCulture) : string.Empty;

    [ObservableProperty] private string? _newComment;
    [ObservableProperty] private string? _commentError;

    partial void OnNewCommentChanged(string? value) => CommentError = null;

    /// <summary>Can delete <paramref name="comment"/>: its author or an administrator.</summary>
    public static bool CanDeleteComment(RecordComment comment) =>
        GlobalConfig.currentUser is { } me && (me.IsAdministrator || comment.AuthorId == me.UserId);

    /// <summary>For the view: shows a comment's Delete button to its author or an administrator.</summary>
    public static readonly Avalonia.Data.Converters.IValueConverter CanDeleteCommentConverter =
        new Avalonia.Data.Converters.FuncValueConverter<RecordComment?, bool>(c => c is not null && CanDeleteComment(c));

    [RelayCommand]
    private void AddComment()
    {
        if (string.IsNullOrWhiteSpace(NewComment))
        {
            CommentError = "Write a comment first.";
            return;
        }

        CommentError = _owner.AddTestComment(this, NewComment!);
        if (CommentError is null) NewComment = null;
    }

    [RelayCommand]
    private void DeleteComment(RecordComment? comment)
    {
        if (comment is null || !CanDeleteComment(comment)) return;
        CommentError = _owner.DeleteTestComment(this, comment);
    }

    internal void ShowComments(IEnumerable<RecordComment> comments)
    {
        Comments.Clear();
        foreach (var comment in comments) Comments.Add(comment);
        CommentsChanged();
    }

    internal void CommentAdded(RecordComment comment)
    {
        Comments.Add(comment);
        CommentsChanged();
    }

    internal void CommentDeleted(RecordComment comment)
    {
        if (Comments.FirstOrDefault(c => c.Id == comment.Id) is { } shown) Comments.Remove(shown);
        CommentsChanged();
    }

    internal void RefreshCommentAccess()
    {
        OnPropertyChanged(nameof(ShowCommentsButton));
        OnPropertyChanged(nameof(CanAddComment));
        OnPropertyChanged(nameof(CommentsTip));
    }

    private void CommentsChanged()
    {
        OnPropertyChanged(nameof(HasComments));
        OnPropertyChanged(nameof(CommentCountText));
        OnPropertyChanged(nameof(NeedsReviewerLook));
        RefreshCommentAccess();
        _owner.ReviewCommentsChanged();
    }
}
