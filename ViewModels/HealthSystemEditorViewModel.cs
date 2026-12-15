using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One site in the editor's list, ticked when it belongs to the health system.</summary>
public sealed partial class HealthSystemSiteChoice(int siteId, string name, string? detail, bool isMember, Action changed) : ObservableObject
{
    public int SiteId { get; } = siteId;
    public string Name { get; } = name;

    /// <summary>"Now in Mercy Health", "Archived", or null.</summary>
    public string? Detail { get; } = detail;

    [ObservableProperty] private bool _isMember = isMember;
    [ObservableProperty] private bool _isShown = true;

    partial void OnIsMemberChanged(bool value) => changed();
}

/// <summary>Add or edit a health system (Q31): its name, a note and the sites that belong to it. A site belongs to one health system.</summary>
public sealed partial class HealthSystemEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly HealthSystem? _system;

    public HealthSystemEditorViewModel(DialogManager dialog, HealthSystem? system)
    {
        _dialog = dialog;
        _system = system;
        _name = system?.Name ?? string.Empty;
        _notes = system?.Notes ?? string.Empty;
        var names = HealthSystems.All().ToDictionary(s => s.Id, s => s.Name);
        // Archived sites are in the list too: a site that is a member and not shown would silently lose its health system on Save.
        Sites = EquipmentManager.GetAllSites().Where(s => s.SiteID is not null).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => new HealthSystemSiteChoice(s.SiteID!.Value, s.Name ?? "Site",
                string.Join(" · ", new[] { s.IsArchived ? "Archived" : null, s.HealthSystemID is { } other && other != system?.Id && names.TryGetValue(other, out var n) ? $"Now in {n}" : null }.OfType<string>()) is { Length: > 0 } d ? d : null,
                system is not null && s.HealthSystemID == system.Id, () => OnPropertyChanged(nameof(CountText)))).ToList();
    }

    public string DialogTitle => _system is null ? "Add Health System" : "Edit Health System";

    public string Subtitle => "Group the sites of one organisation. Only staff see this; a client account still sees only its own sites.";

    public string PrimaryText => _system is null ? "Add Health System" : "Save";

    public IReadOnlyList<HealthSystemSiteChoice> Sites { get; }

    public string CountText => Sites.Count(s => s.IsMember).Plural("site") + " chosen";

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private string? _filter;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>The saved health system; null until then.</summary>
    public int? SavedId { get; private set; }

    partial void OnFilterChanged(string? value)
    {
        foreach (var site in Sites) site.IsShown = string.IsNullOrWhiteSpace(value) || site.Name.Contains(value.Trim(), StringComparison.CurrentCultureIgnoreCase);
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = Attempt(() => SavedId = HealthSystems.Save(_system?.Id, Name, Notes, Sites.Where(s => s.IsMember).Select(s => s.SiteId).ToHashSet()), "Could not save the health system.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    public static void Open(DialogManager dialog, HealthSystem? system, Action<int> saved)
    {
        UnitTabDialogs.Ensure<Views.HealthSystemEditorView, HealthSystemEditorViewModel>(dialog);
        var editor = new HealthSystemEditorViewModel(dialog, system);
        dialog.CreateDialog(editor).Dismissible().WithSuccessCallback(_ =>
        {
            if (editor.SavedId is { } id) saved(id);
        }).Show();
    }
}
