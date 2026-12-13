using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One line of the Software versions tab, with its Delete (known versions) or Add to List (versions seen only on units).</summary>
public sealed class SoftwareMatrixLine(SoftwareMatrixRow row, IRelayCommand? delete, IRelayCommand? addToList)
{
    public SoftwareMatrixRow Row { get; } = row;
    public string Version => Row.Version;
    public string ReleaseText => Row.ReleaseDate?.ToString("d", CultureInfo.CurrentCulture) ?? "";
    public string Notes => Row.Notes ?? "";
    public string UnitsText => Row.UnitsSeen == 0 ? "Not seen" : Row.UnitsSeen.Plural("unit");
    public bool IsKnown => Row.IsKnown;
    public IRelayCommand? Delete { get; } = delete;
    public IRelayCommand? AddToList { get; } = addToList;
    public bool CanDelete => Delete is not null;
    public bool CanAddToList => AddToList is not null;
}

/// <summary>
/// The Software versions tab of a reference model (RES.13): the model's known software and firmware versions with release day and
/// notes, and which versions the model's units run (<c>Units.SoftwareVersion</c>), so a change in results can be read against an
/// update. Physicists and administrators add and delete versions; each change is saved at once and audited on the model.
/// </summary>
public sealed partial class ModelSoftwareViewModel : ViewModelBase
{
    private readonly int _modelId;

    public ModelSoftwareViewModel(int modelId, bool canChange)
    {
        _modelId = modelId;
        CanChange = canChange;
        Reload();
    }

    public bool CanChange { get; }

    public ObservableCollection<SoftwareMatrixLine> Lines { get; } = new();

    public bool HasLines => Lines.Count > 0;

    public string EmptyText => "No software versions are listed, and no unit of this model has a software version recorded.";

    [ObservableProperty] private string? _newVersion;
    [ObservableProperty] private DateTime? _newReleaseDate;
    [ObservableProperty] private string? _newNotes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);

    /// <summary>Reads the list and the units again.</summary>
    public void Reload()
    {
        Lines.Clear();
        var rows = ReferenceSoftwareVersions.Matrix(ReferenceSoftwareVersions.For(_modelId), ReferenceSoftwareVersions.SeenOnUnits(_modelId));
        foreach (var row in rows)
            Lines.Add(new SoftwareMatrixLine(row,
                CanChange && row.Id is { } id ? new RelayCommand(() => DeleteVersion(id)) : null,
                CanChange && row.Id is null ? new RelayCommand(() => AddVersion(row.Version, null, null)) : null));
        OnPropertyChanged(nameof(HasLines));
    }

    [RelayCommand]
    private void Add()
    {
        if (AddVersion(NewVersion, NewReleaseDate, NewNotes))
        {
            NewVersion = NewNotes = null;
            NewReleaseDate = null;
        }
    }

    private bool AddVersion(string? version, DateTime? date, string? notes)
    {
        if (!CanChange) return false;
        if (string.IsNullOrWhiteSpace(version))
        {
            Message = "Enter the version.";
            return false;
        }
        Message = Attempt(() => ReferenceSoftwareVersions.Add(_modelId, version, date?.Date, notes), "Could not add the version.");
        if (Message is not null) return false;
        Reload();
        return true;
    }

    private void DeleteVersion(int id)
    {
        if (!CanChange) return;
        Message = Attempt(() => ReferenceSoftwareVersions.Delete(id), "Could not delete the version.");
        if (Message is null) Reload();
    }
}
