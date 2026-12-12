using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.Records;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The ideas wave's additions to each content block (CBT.07, CBT.08, CBT.11, CBT.12, CBT.14, CBT.15): My Saved on the start page, the
/// Tags chip, the account's own note, questions and answers, related items (an option, on by default) and the tests an item is read
/// before. Everything comes from one read per load (<see cref="CbtExtras"/>); a change writes, then updates the item in place.
/// </summary>
public sealed partial class CbtViewModel
{
    public const string TagsChip = "Tags";

    private CbtExtras _extras = CbtExtras.Empty;

    /// <summary>The tag the Tags chip keeps, or null for every item.</summary>
    private string? TagFilter => Filters.ValueOf(TagsChip);

    /// <summary>The Tags chip lists the tags in use; it is there only while some item has a tag (its choice is kept when it still exists).</summary>
    private void RefreshTagChip()
    {
        var names = CbtTags.Names(_extras.Tags);
        var chip = Filters.Chip(TagsChip);
        if (chip is not null && chip.Options.SequenceEqual(names)) return;
        var kept = chip?.Value;
        if (chip is not null) Filters.Remove(chip);
        if (names.Count == 0) return;
        var added = Filters.AddChoice(TagsChip, "Tags", names);
        if (kept is not null && names.Contains(kept)) added.Choose(kept);
    }

    /// <summary>An item built on its own (the search preview, a chapter result), with its files and the extras.</summary>
    private CbtItemViewModel MakeItem(CbtNode node)
    {
        var files = _all.Where(n => n.IsAttachment && n.ParentId == node.Id);
        var item = new CbtItemViewModel(node, attachments: HoldsFiles(node) ? files : null,
            isAddendum: node.ParentId is { } p && _all.FirstOrDefault(n => n.Id == p) is { IsSection: false });
        ApplyExtrasTo(item, GlobalConfig.currentUser);
        item.CanMarkDone = false;
        return item;
    }

    /// <summary>Saved, tags, note, questions, tests and related items of the blocks on screen, and the start page's My Saved.</summary>
    private void ApplyExtras()
    {
        var me = GlobalConfig.currentUser;
        foreach (var item in Items.Concat(Items.SelectMany(i => i.Addenda))) ApplyExtrasTo(item, me);
        var byId = _all.ToDictionary(n => n.Id);
        SavedRows.ReplaceAll(_extras.Saved.Where(byId.ContainsKey).Select(id => byId[id]).Select(n =>
        {
            var (library, page) = PageOf(n, byId);
            return new CbtSavedRow(n.Id, n.Title, WhereOf(n, byId), library, page, CbtItemViewModel.IconOf(n));
        }));
        OnPropertyChanged(nameof(ShowSaved));
    }

    private void ApplyExtrasTo(CbtItemViewModel item, User? me)
    {
        item.IsSaved = _extras.Saved.Contains(item.Id);
        item.Tags = _extras.Tags.TryGetValue(item.Id, out var tags) ? tags : [];
        item.ShowNote(_extras.Notes.GetValueOrDefault(item.Id));
        var thread = _extras.Threads.Where(c => c.EntityId == item.Id).ToList();
        var asker = thread.FirstOrDefault()?.AuthorId;
        item.ShowComments(thread.Select(c => new CbtCommentRow(item.Id, c, c.AuthorId != asker,
            me is not null && (me.IsAdministrator || c.AuthorId == me.UserId))));
        item.UsedInTests = _extras.Tests.Where(t => t.NodeId == item.Id).Select(t => t.TestName).Distinct().ToList();
        item.Related = ShowRelated && item.IsContent && !item.IsAddendum ? RelatedOf(item.Node) : [];
    }

    private IReadOnlyList<CbtRelatedRow> RelatedOf(CbtNode node)
    {
        var byId = _all.ToDictionary(n => n.Id);
        var pinned = _extras.Related.Where(c => c.NodeId == node.Id && c.Kind == CbtRelatedChoice.Pin).Select(c => c.RelatedId).ToHashSet();
        return CbtRelated.Find(_all, node, _index, _extras.Related)
            .Select(n => new CbtRelatedRow(node.Id, n, WhereOf(n, byId), pinned.Contains(n.Id), CanEdit)).ToList();
    }

    /// <summary>The page that shows an item (a section's own page; an addendum's or attachment's block's page).</summary>
    private static (string Library, int? Page) PageOf(CbtNode n, IReadOnlyDictionary<int, CbtNode> byId)
    {
        if (n.IsSection) return (n.Library, n.Id);
        var holder = n.ParentId is { } p && byId.TryGetValue(p, out var h) && !h.IsSection ? h : n;
        return (n.Library, holder.ParentId);
    }

    private string WhereOf(CbtNode n, IReadOnlyDictionary<int, CbtNode> byId)
    {
        var (_, page) = PageOf(n, byId);
        var where = new List<string> { n.Library };
        if (page is { } id && byId.TryGetValue(id, out var section) && id != n.Id) where.AddRange(PathOf(section).Select(s => s.Title));
        return string.Join(" › ", where);
    }

    /// <summary>Goes to the page that shows an item and selects it there.</summary>
    private void Reveal(int nodeId)
    {
        var byId = _all.ToDictionary(n => n.Id);
        if (!byId.TryGetValue(nodeId, out var node)) return;
        var (library, page) = PageOf(node, byId);
        Filters.ClearAll();
        _selectAfterShow = node.IsSection ? null : nodeId;
        Navigate(library, page);
    }

    // ------------------------------------------------------------------ My Saved (CBT.08)

    public BulkObservableCollection<CbtSavedRow> SavedRows { get; } = new();

    /// <summary>My Saved: a row of chips on the start page, before Recently viewed.</summary>
    public bool ShowSaved => ShowHome && SavedRows.Count > 0;

    [RelayCommand]
    private void ToggleSaved(CbtItemViewModel? item)
    {
        if (item is null || GlobalConfig.currentUser?.UserId is not { } userId) return;
        var save = !item.IsSaved;
        if (!Try("My Saved", () => CbtSaved.SetSaved(userId, item.Id, save), save ? "Saved to My Saved" : "Taken off My Saved",
                "Could not change My Saved.")) return;
        var saved = _extras.Saved.Where(id => id != item.Id).ToList();
        if (save) saved.Insert(0, item.Id);
        _extras = _extras with { Saved = saved };
        ApplyExtras();
    }

    [RelayCommand]
    private void OpenSaved(CbtSavedRow? row)
    {
        if (row is not null) Reveal(row.NodeId);
    }

    // ------------------------------------------------------------------ my note (CBT.07)

    [RelayCommand]
    private void SaveNote(CbtItemViewModel? item)
    {
        if (item is null || GlobalConfig.currentUser is not { } me) return;
        var text = item.NoteDraft;
        RecordComment? saved = null;
        if (!Try("My Note", () => saved = RecordComments.SetPrivateNote(CbtLibrary.Entity, item.Id, text, me),
                string.IsNullOrWhiteSpace(text) ? "Note removed" : "Note saved", "Your note could not be saved.")) return;
        var notes = _extras.Notes.ToDictionary(p => p.Key, p => p.Value);
        if (saved is null) notes.Remove(item.Id);
        else notes[item.Id] = saved.Body;
        _extras = _extras with { Notes = notes };
        item.ShowNote(saved?.Body);
        _index = BuildIndex(_all, _extras);
    }

    // ------------------------------------------------------------------ questions (CBT.11)

    [RelayCommand]
    private void ToggleDiscussion(CbtItemViewModel? item)
    {
        if (item is not null) item.IsDiscussionOpen = !item.IsDiscussionOpen;
    }

    /// <summary>Asks a question (or answers one) under an item; an answer shows in the asker's notifications.</summary>
    [RelayCommand]
    private void AskQuestion(CbtItemViewModel? item)
    {
        if (item is null || GlobalConfig.currentUser is not { } me || string.IsNullOrWhiteSpace(item.CommentDraft)) return;
        var text = item.CommentDraft;
        RecordComment? added = null;
        if (!Try("Questions", () => added = RecordComments.Add(CbtLibrary.Entity, item.Id, CommentKind.Comment, text, me),
                failure: "Your question could not be saved.")) return;
        _extras = _extras with { Threads = _extras.Threads.Append(added!).ToList() };
        item.CommentDraft = null;
        ApplyExtrasTo(item, me);
    }

    [RelayCommand]
    private void DeleteComment(CbtCommentRow? row)
    {
        if (row is not { CanDelete: true } || GlobalConfig.currentUser is not { } me) return;
        if (!Try("Questions", () => RecordComments.Delete(row.Comment.Id, me), "Deleted", "Could not delete it.")) return;
        _extras = _extras with { Threads = _extras.Threads.Where(c => c.Id != row.Comment.Id).ToList() };
        foreach (var item in Items.Concat(Items.SelectMany(i => i.Addenda)).Append(PreviewItem).Where(i => i?.Id == row.ItemId))
            ApplyExtrasTo(item!, me);
    }

    // ------------------------------------------------------------------ related items (CBT.14)

    /// <summary>Related items show under each content block; kept for the account.</summary>
    [ObservableProperty] private bool _showRelated = CbtViewStore.LoadRelated();

    partial void OnShowRelatedChanged(bool value)
    {
        CbtViewStore.SaveRelated(value);
        ApplyExtras();
    }

    [RelayCommand]
    private void OpenRelated(CbtRelatedRow? row)
    {
        if (row is not null) Reveal(row.Node.Id);
    }

    [RelayCommand]
    private void PinRelated(CbtRelatedRow? row) => ChooseRelated(row, row is { IsPinned: true } ? null : CbtRelatedChoice.Pin);

    [RelayCommand]
    private void HideRelated(CbtRelatedRow? row) => ChooseRelated(row, CbtRelatedChoice.Hide);

    private void ChooseRelated(CbtRelatedRow? row, string? kind)
    {
        if (!CanEdit || row is null) return;
        if (!Try("Related", () => CbtRelated.Choose(row.OwnerId, row.Node.Id, kind),
                kind switch { CbtRelatedChoice.Pin => "Pinned", CbtRelatedChoice.Hide => "Hidden from the suggestions", _ => "Unpinned" },
                "Could not change the related items.")) return;
        _extras = _extras with { Related = CbtRelated.AllChoices() };
        ApplyExtras();
    }
}
