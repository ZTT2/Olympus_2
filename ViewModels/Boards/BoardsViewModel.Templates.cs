using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// Task templates (BRD.03): New ▾ › From template starts a task from a template (kind, description, checklist, estimate, labels);
/// the side sheet's Save as Template keeps the open task as one. Administrators remove saved templates.
/// </summary>
public partial class BoardsViewModel
{
    private List<TaskTemplate> _templates = new();

    /// <summary>New ▾ › From template: every template, saved and starter.</summary>
    public IReadOnlyList<BulkChoice> TemplateChoices =>
        _templates.Select(t => new BulkChoice($"{t.Name} ({TaskKinds.Text(t.Kind)})", new RelayCommand(() => NewFromTemplate(t)))).ToList();

    /// <summary>New ▾ › Remove template (administrators): the saved templates.</summary>
    public IReadOnlyList<BulkChoice> RemoveTemplateChoices =>
        _templates.Where(t => !t.IsStarter).Select(t => new BulkChoice(t.Name, new RelayCommand(() => RemoveTemplate(t)))).ToList();

    public bool CanRemoveTemplates => IsAdmin && _templates.Any(t => !t.IsStarter);

    /// <summary>Reads the templates again (on load and after a change).</summary>
    private void LoadTemplates()
    {
        if (!Try("Boards", () => _templates = TaskTemplates.GetAll(), failure: "Could not read the task templates.")) return;
        OnPropertyChanged(nameof(TemplateChoices));
        OnPropertyChanged(nameof(RemoveTemplateChoices));
        OnPropertyChanged(nameof(CanRemoveTemplates));
    }

    private void NewFromTemplate(TaskTemplate template)
    {
        if (!ClientAccess.CanEdit(CurrentUser)) return;
        if (!ShowsTaskTools && Tabs.FirstOrDefault(t => t.Kind == BoardTabKind.Board) is { } board) SelectedTab = board;
        var draft = NewDraft(template.Kind);
        template.ApplyTo(draft);
        var columnId = SelectedBoard?.FirstOf(BoardColumnType.ToDo)?.Id ?? 0;
        OpenEditor(null, draft, columnId, startUndated: true, $"{template.Name} added");
    }

    /// <summary>The side sheet's Save as Template: the open task's name, kind and planning fields as a template.</summary>
    [RelayCommand]
    private void SaveAsTemplate()
    {
        if (Sheet.Editor is not { } editor || !ClientAccess.CanEdit(CurrentUser)) return;
        if (editor.TemplateDraft() is not { } task)
        {
            NotifyUser("Boards", "Give the task a name first.", success: false);
            return;
        }

        var template = TaskTemplate.From(task);
        var replaces = _templates.Any(t => !t.IsStarter && t.Name.Equals(template.Name, System.StringComparison.CurrentCultureIgnoreCase));
        if (!Try("Boards", () => TaskTemplates.Save(template, CurrentUser), failure: "Could not save the template.")) return;
        LoadTemplates();
        NotifyUser("Boards", replaces ? $"Template \"{template.Name}\" replaced" : $"Saved as template \"{template.Name}\"");
    }

    private void RemoveTemplate(TaskTemplate template)
    {
        if (!Try("Boards", () => TaskTemplates.Delete(template.Id, CurrentUser), failure: "Could not remove the template.")) return;
        LoadTemplates();
        OfferUndo($"Template \"{template.Name}\" removed", () => TaskTemplates.Save(template with { Id = 0 }, CurrentUser));
    }
}

/// <summary>Helpers for the board rules' toast, and the board flow dialog (BRD.16).</summary>
public partial class BoardsViewModel
{
    /// <summary>⋯ › Flow…: the selected board's cycle time, throughput, cards per column and longest-open cards.</summary>
    [RelayCommand]
    private void ShowFlow()
    {
        if (SelectedBoard is not { } board) return;
        var now = System.DateTime.Now;
        BoardFlow? flow = null;
        if (!Try("Boards", () =>
            {
                var since = now.Date.AddDays(-7 * BoardFlow.WeekCount);
                var tasks = CalendarTaskRepository.GetBoardTasksSince(board.Id, since);
                flow = BoardFlow.Build(tasks.Where(t => !t.IsCompleted), tasks.Where(t => t.IsCompleted), board.Columns.OrderBy(c => c.SortOrder), now);
            }, failure: "Could not read the board's tasks.") || flow is null) return;
        Dialog.CreateDialog(new BoardFlowViewModel(board.Name, flow, Dialog)).Dismissible().Show();
    }

    private static string Capitalised(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
