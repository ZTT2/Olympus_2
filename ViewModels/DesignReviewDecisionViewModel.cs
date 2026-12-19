using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Approve and Return with Comments dialog of a shielding design that is In Review (<see cref="ShieldingManager.ApproveDesign"/>,
/// <see cref="ShieldingManager.ReturnDesignWithComments"/>): the comment is optional to approve and required to return; the audit
/// trail keeps it. <see cref="Decided"/> runs after the stored status changed, with the toast text.
/// </summary>
public partial class DesignReviewDecisionViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _designId;
    private readonly Action<string> _decided;

    public DesignReviewDecisionViewModel(DialogManager dialog, int designId, string designLabel, bool approve, Action<string> decided)
    {
        _dialog = dialog;
        _designId = designId;
        _decided = decided;
        Summary = designLabel;
        IsApprove = approve;
        LoadChecks();
    }

    /// <summary>Approve (true) or Return with Comments (false).</summary>
    public bool IsApprove { get; }

    /// <summary>The design: "Rad Room · Revision 2".</summary>
    public string Summary { get; }

    public string Title => IsApprove ? "Approve Design" : "Return with Comments";

    public string Lead => IsApprove
        ? "The design becomes Approved and locked. A later change needs a new revision."
        : "The design goes back to Draft so the designer can change it. Your comments are kept in the audit trail.";

    public string CommentLabel => IsApprove ? "Comment" : "Comment *";

    public string PrimaryText => IsApprove ? "Approve" : "Return with Comments";

    public LucideIconKind PrimaryIcon => IsApprove ? LucideIconKind.Check : LucideIconKind.Undo2;

    [ObservableProperty] private string? _comment;

    /// <summary>The message under the comment box; set when Return with Comments finds it empty, cleared when it changes.</summary>
    [ObservableProperty] private string? _commentError;

    [ObservableProperty] private string? _validationMessage;

    partial void OnCommentChanged(string? value) => CommentError = null;

    [RelayCommand]
    private void Decide()
    {
        ValidationMessage = CommentError = null;
        if (!IsApprove && string.IsNullOrWhiteSpace(Comment))
        {
            ValidationMessage = CommentError = ShieldingManager.ReturnNeedsCommentMessage;
            return;
        }

        var comment = Comment;
        if (Attempt(() =>
            {
                if (IsApprove) ShieldingManager.ApproveDesign(_designId, comment);
                else ShieldingManager.ReturnDesignWithComments(_designId, comment!);
            }, IsApprove ? "Could not approve the design." : "Could not return the design.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
        _decided(IsApprove ? "Shielding design approved" : "Shielding design returned to Draft with your comments");
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>Opens the dialog over its dialog manager's host (registering the view the first time); <paramref name="cancelled"/> runs on Cancel.</summary>
    internal void Show(Action cancelled)
    {
        try { _dialog.Register<Olympus_2.Views.DesignReviewDecisionView, DesignReviewDecisionViewModel>(); }
        catch (ArgumentException) { /* Already registered. */ }
        _dialog.CreateDialog(this).WithCancelCallback(cancelled).Dismissible().Show();
    }
}
