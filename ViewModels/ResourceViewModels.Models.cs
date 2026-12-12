using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The reference model ideas of a modality tab: source pills on the specifications (RES.05, Show sources), the Software versions tab
/// (RES.13), Set Field on the selected models with Undo (RES.07, shared block #4) and Find Duplicates (RES.08).
/// </summary>
public partial class ModalityResourcesViewModel
{
    // ------------------------------------------------------------- RES.05 Show sources

    private static bool s_showFieldSources = true;

    /// <summary>The specifications show each value's source pill (on by default; one choice for every tab this session).</summary>
    public bool ShowFieldSources
    {
        get => s_showFieldSources;
        set
        {
            if (s_showFieldSources == value) return;
            s_showFieldSources = value;
            OnPropertyChanged();
            RefreshArticle();
        }
    }

    // ------------------------------------------------------------- RES.13 Software versions tab

    /// <summary>The selected model's software matrix, read when its tab is opened.</summary>
    [ObservableProperty] private ModelSoftwareViewModel? _selectedModelSoftware;

    private void EnsureSoftware()
    {
        if (SelectedModel is { Id: { } id } && SelectedModelSoftware is null)
            SelectedModelSoftware = ReadSoftware(id);
    }

    private ModelSoftwareViewModel? ReadSoftware(int modelId)
    {
        try
        {
            return new ModelSoftwareViewModel(modelId, CanChange);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not read the software versions", e);
            return null;
        }
    }

    // ------------------------------------------------------------- RES.07 Set Field on the selected models

    /// <summary>The selected reference models (the table selects several with Ctrl and Shift).</summary>
    public IReadOnlyList<ReferenceModel> SelectedModels =>
        ModelSource.RowSelection?.SelectedItems.OfType<ReferenceModel>().ToList() ?? new List<ReferenceModel>();

    public int SelectedModelCount => SelectedModels.Count;

    public bool CanBulkEdit => CanChange && IsModelsView && SelectedModelCount > 0;

    public string SetFieldTip => SelectedModelCount > 1
        ? $"Set or clear one field on the {SelectedModelCount} selected reference models"
        : "Set or clear one field on the selected reference models (select several with Ctrl or Shift)";

    private void OnModelSelectionCountChanged()
    {
        OnPropertyChanged(nameof(SelectedModelCount));
        OnPropertyChanged(nameof(CanBulkEdit));
        OnPropertyChanged(nameof(SetFieldTip));
    }

    [RelayCommand]
    private void SetField()
    {
        var models = SelectedModels;
        if (!CanChange || models.Count == 0) return;
        var dialog = new BulkModelEditViewModel(_page.Dialog, Name, models);
        _page.Dialog.CreateDialog(dialog).Dismissible().WithSuccessCallback(_ =>
        {
            if (dialog.Result is { } result) ApplyField(models, result.Key, result.Label, result.Value);
        }).Show();
    }

    /// <summary>Sets (or clears) one field on the models and offers Undo; the change is one step in the undo journal.</summary>
    public BulkEdit<int>? ApplyField(IReadOnlyList<ReferenceModel> models, string key, string label, string? value)
    {
        var ids = models.Select(m => m.Id).OfType<int>().ToList();
        if (!CanChange || ids.Count == 0) return null;
        var edit = new BulkEdit<int>(value is null ? $"Clear {label}" : $"Set {label}", before => ReferenceDataManager.RestoreModelsField(key, before));
        var changed = 0;
        if (!Try("Resources", () => changed = ReferenceDataManager.SetModelsField(ids, key, value, edit.Before), failure: "Could not change the reference models."))
            return null;
        _page.Reload();
        var done = value is null
            ? $"Cleared {label} on {changed.Plural("reference model")}"
            : $"Set {label} to {value} on {changed.Plural("reference model")}";
        if (changed > 0) UndoOffers.Offer(edit.ToUndo(done, _ => _page.Reload()));
        else NotifyUser("Resources", "Every selected model already had that value.");
        return edit;
    }

    // ------------------------------------------------------------- RES.08 Find Duplicates

    [RelayCommand]
    private void FindDuplicates()
    {
        if (!CanChange) return;
        var dialog = new MergeModelsViewModel(_page.Dialog, Name, Models.ToList(), m => _page.Usage.CountOf(m), (kept, merged) =>
        {
            var result = ReferenceDataManager.MergeModels(kept, merged);
            _page.Reload();   // the tables, counts and averages after each merge
            return result;
        });
        _page.Dialog.CreateDialog(dialog).Dismissible().Show();
    }
}
