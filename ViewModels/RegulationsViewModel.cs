using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A choice of the Country box of the Regulations tab: a country or the European Union, by its code.</summary>
public sealed record CountryChoice(string Code, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A choice of the jurisdiction box: Federal, a state or a country, with how many of its regulations are due for review.</summary>
public sealed record JurisdictionChoice(string Name, int DueCount)
{
    public string Label => DueCount == 0 ? Name : $"{Name} ({DueCount} to review)";
    public override string ToString() => Label;
}

/// <summary>One regulation on the page.</summary>
public sealed class RegulationRow(Regulation regulation, bool canEdit, DateTime today)
{
    public Regulation Regulation { get; } = regulation;
    public string Citation => Regulation.Citation;
    public string Title => Regulation.Title;
    public string? Requirement => Regulation.Requirement;
    public string? Notes => Regulation.Notes;
    public bool HasRequirement => !string.IsNullOrWhiteSpace(Requirement);
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
    public bool HasUrl => !string.IsNullOrWhiteSpace(Regulation.Url);
    public bool IsReviewDue => Regulation.IsReviewDue(today);

    /// <summary>The practice added it; the others come with Olympus.</summary>
    public bool IsOwn => !Regulation.IsBuiltIn;

    public bool CanEdit => canEdit;
    public bool CanDelete => canEdit && IsOwn;
    public string EditTip => IsOwn ? "Edit this regulation" : "Add notes or a review date";

    /// <summary>"In force from … · Reviewed … by … · Review on …"; empty when nothing is recorded.</summary>
    public string Dates
    {
        get
        {
            var parts = new List<string>();
            if (Regulation.EffectiveDate is { } effective) parts.Add($"In force from {effective.ToShortDateString()}");
            if (Regulation.ReviewedDate is { } day) parts.Add($"Reviewed {day.ToShortDateString()}" + (Regulation.ReviewedBy is { Length: > 0 } by ? $" by {by}" : ""));
            if (Regulation.ReviewDate is { } review) parts.Add($"Review on {review.ToShortDateString()}");
            return string.Join(" · ", parts);
        }
    }

    public bool HasDates => Dates.Length > 0;
}

/// <summary>The regulations of one modality (or General) on a jurisdiction's page.</summary>
public sealed record RegulationGroup(string Name, IReadOnlyList<RegulationRow> Rows)
{
    public string CountText => Rows.Count.Plural("regulation");
}

/// <summary>
/// The Regulations tab of the Resources page (D381): a Country box for both views, then one page for each jurisdiction of the country (Federal and each state;
/// another country has one), chosen in a drop-down, with its agencies and its regulations grouped by modality. The built-in citations are read only; physicists and administrators add their own, write notes, set a review date and mark a
/// regulation as reviewed. The editor opens in the Resources page's side sheet.
/// </summary>
public sealed partial class RegulationsViewModel : ViewModelBase
{
    public const string AllModalities = "All modalities";

    private readonly ResourceViewModel _page;
    private List<Regulation> _all = [];
    private bool _filling;

    /// <summary>Test seam: opens a link (the default browser).</summary>
    internal Func<Control?, string, Task<bool>> Open { get; set; } = (anchor, url) => LauncherService.OpenUrlAsync(anchor, url);

    public RegulationsViewModel(ResourceViewModel page)
    {
        _page = page;
        Requirements = new RegulatoryRequirementsViewModel(page);
        Countries = RegulationLibrary.National.Select(j => new CountryChoice(j.Code, j.CountryTitle)).ToList();
        _selectedCountry = Countries[0];
        _selectedJurisdiction = new JurisdictionChoice(RegulationLibrary.Federal, 0);
    }

    /// <summary>The countries, and the European Union, whose regulations come with Olympus: the United States first.</summary>
    public IReadOnlyList<CountryChoice> Countries { get; }

    /// <summary>The country both views show. Choosing one shows its national page and narrows the table to it.</summary>
    [ObservableProperty] private CountryChoice _selectedCountry;

    /// <summary>The jurisdiction box shows only for a country with regions (the United States: Federal and the states).</summary>
    public bool HasRegions => Jurisdictions.Count > 1;

    partial void OnSelectedCountryChanged(CountryChoice value)
    {
        Requirements.Country = value.Code;
        if (_filling) return;
        FillJurisdictions();
        Show();
    }

    protected override ToastManager? Toasts => _page.Toast;

    /// <summary>The Requirements view: the table of what the regulations ask for (D382).</summary>
    public RegulatoryRequirementsViewModel Requirements { get; }

    /// <summary>The tab shows the table of requirements; otherwise the agencies, citations and links.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLinks), nameof(AddText), nameof(HeaderAddCommand))]
    private bool _showsRequirements = true;

    /// <summary>The other side of the view switch.</summary>
    public bool ShowsLinks
    {
        get => !ShowsRequirements;
        set => ShowsRequirements = !value;
    }

    /// <summary>The page header's Add for the view on screen.</summary>
    public string AddText => ShowsRequirements ? "Add Requirement" : "Add Regulation";

    /// <summary>Null (the button hides) when the account can't add to the view on screen: administrators add requirements, physicists regulations too.</summary>
    public IRelayCommand? HeaderAddCommand => ShowsRequirements ? (Requirements.CanChange ? Requirements.AddCommand : null) : CanEdit ? AddCommand : null;

    partial void OnShowsRequirementsChanged(bool value)
    {
        // The same jurisdiction in both views.
        if (value) Requirements.Select(Place);
        else Select(Requirements.Place ?? RegulationLibrary.FindCode(SelectedCountry.Code)?.Name ?? Place);
        _page.RaiseHeaderChanged();
    }

    public ObservableCollection<JurisdictionChoice> Jurisdictions { get; } = new();

    public IReadOnlyList<string> Modalities { get; } = RegulationLibrary.Modalities.Prepend(AllModalities).ToArray();

    [ObservableProperty] private JurisdictionChoice? _selectedJurisdiction;
    [ObservableProperty] private string _selectedModality = AllModalities;
    [ObservableProperty] private IReadOnlyList<RegulationGroup> _groups = [];

    /// <summary>The chosen jurisdiction's name; Federal while nothing is chosen.</summary>
    public string Place => SelectedJurisdiction?.Name ?? RegulationLibrary.Federal;

    private Jurisdiction Info => RegulationLibrary.Find(Place) ?? RegulationLibrary.All[0];

    public string PageTitle => $"{Info.Name} regulations";

    public IReadOnlyList<RegulationProgram> Programs => Info.Programs;

    public string? Note => Info.Note;
    public bool HasNote => !string.IsNullOrWhiteSpace(Note);

    /// <summary>Who licenses the radioactive materials that medicine uses in a state (Wyoming's agreement does not cover them); empty elsewhere.</summary>
    public string AgreementText => !IsState ? string.Empty
        : Info.NrcLicensesMedicalUse ? "The NRC licenses the radioactive materials that medicine uses here."
        : "Agreement State: the state licenses radioactive materials.";

    /// <summary>A state of the United States.</summary>
    public bool IsState => Info.Parent == RegulationLibrary.DefaultCountry;

    /// <summary>The jurisdiction whose regulations apply here as well (Federal for a state, the European Union for a member state), or null.</summary>
    private Jurisdiction? Above => RegulationLibrary.FindCode(Info.Parent);

    public bool HasParent => Above is not null;

    /// <summary>"Federal regulations apply as well."</summary>
    public string ParentText => Above is { } above ? $"{above.Name} regulations apply as well." : string.Empty;

    /// <summary>"Show Federal", "Show European Union".</summary>
    public string ShowParentText => Above is { } above ? $"Show {above.Name}" : string.Empty;

    public bool HasNoGroups => Groups.Count == 0;

    public string EmptyText => SelectedModality == AllModalities ? $"No regulations for {Place} yet." : $"No {SelectedModality} regulations for {Place}. General ones can still apply.";

    /// <summary>Physicists and administrators (nobody signed in is the test suite).</summary>
    public bool CanEdit => GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user);

    /// <summary>Where the built-in links come from and what they are not.</summary>
    public string SourceText => $"Olympus collected these links on {RegulationLibrary.Collected.ToShortDateString()}. Rules change: read the regulation itself before you rely on it.";

    partial void OnSelectedJurisdictionChanged(JurisdictionChoice? value)
    {
        if (!_filling) Show();
    }

    partial void OnSelectedModalityChanged(string value) => Show();

    /// <summary>Shows a list read from the database (the Resources page reads it with its other lists).</summary>
    internal void Use(List<Regulation> all)
    {
        _all = all;
        FillJurisdictions();
        Show();
    }

    private void Reload() => Use(Regulations.All());

    /// <summary>The drop-down with its review counts; the chosen jurisdiction stays.</summary>
    private void FillJurisdictions()
    {
        var place = Place;
        var due = _all.Where(r => r.IsReviewDue(DateTime.Today)).GroupBy(r => r.Jurisdiction, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        _filling = true;
        try
        {
            Jurisdictions.Clear();
            foreach (var j in RegulationLibrary.Within(SelectedCountry.Code)) Jurisdictions.Add(new JurisdictionChoice(j.Name, due.GetValueOrDefault(j.Name)));
            SelectedJurisdiction = Jurisdictions.FirstOrDefault(j => j.Name == place) ?? Jurisdictions[0];
        }
        finally
        {
            _filling = false;
        }
    }

    private void Show()
    {
        var today = DateTime.Today;
        var canEdit = CanEdit;
        Groups = _all.Where(r => string.Equals(r.Jurisdiction, Place, StringComparison.OrdinalIgnoreCase) && (SelectedModality == AllModalities || r.Modality == SelectedModality))
            .GroupBy(r => r.Modality)
            .Select(g => new RegulationGroup(g.Key, g.Select(r => new RegulationRow(r, canEdit, today)).ToList()))
            .ToList();
        foreach (var name in new[]
                 {
                     nameof(Place), nameof(PageTitle), nameof(Programs), nameof(Note), nameof(HasNote), nameof(AgreementText), nameof(IsState), nameof(HasNoGroups),
                     nameof(EmptyText), nameof(CanEdit), nameof(HasParent), nameof(ParentText), nameof(ShowParentText), nameof(HasRegions)
                 })
            OnPropertyChanged(name);
    }

    /// <summary>Shows a jurisdiction's page, in its country.</summary>
    public void Select(string jurisdiction)
    {
        if (RegulationLibrary.NationalOf(jurisdiction) is { } country && country.Code != SelectedCountry.Code && Countries.FirstOrDefault(c => c.Code == country.Code) is { } choice)
        {
            _filling = true;
            try
            {
                SelectedCountry = choice;
            }
            finally
            {
                _filling = false;
            }
            FillJurisdictions();
        }
        SelectedJurisdiction = Jurisdictions.FirstOrDefault(j => j.Name == jurisdiction) ?? SelectedJurisdiction;
        Show();
    }

    /// <summary>Show Federal (on a state's page), Show European Union (on a member state's).</summary>
    [RelayCommand]
    private void ShowParent()
    {
        if (Above is { } above) Select(above.Name);
    }

    /// <summary>Opens a program's or regulation's page in the browser.</summary>
    [RelayCommand]
    private async Task OpenLink(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!await Open(ImageSeriesPicker.MainTopLevel(), url)) NotifyUser("Regulations", "The web page could not be opened.", success: false);
    }

    /// <summary>Add Regulation: for the jurisdiction (and modality) on screen.</summary>
    [RelayCommand]
    private void Add()
    {
        if (!CanEdit) return;
        OpenEditor(new Regulation { Jurisdiction = Place, Modality = SelectedModality == AllModalities ? ModalityGroup.General : SelectedModality });
    }

    [RelayCommand]
    private void Edit(RegulationRow? row)
    {
        if (row is { CanEdit: true }) OpenEditor(row.Regulation);
    }

    private void OpenEditor(Regulation regulation)
    {
        var editor = new RegulationEditorViewModel(regulation);
        _page.OpenSheet(editor, saved =>
        {
            if (!saved || editor.Result is not { } result) return;
            Reload();
            Select(result.Jurisdiction);
            if (SelectedModality != AllModalities && SelectedModality != result.Modality) SelectedModality = AllModalities;   // the saved entry is on screen
        });
    }

    /// <summary>Mark as Reviewed: the signed-in person read the regulation today.</summary>
    [RelayCommand]
    private void MarkReviewed(RegulationRow? row)
    {
        if (row is not { CanEdit: true }) return;
        if (Attempt(() => Regulations.MarkReviewed(row.Regulation, DateTime.Today)) is { } problem) NotifyUser("Regulations", problem, success: false);
        Reload();
    }

    [RelayCommand]
    private void Delete(RegulationRow? row)
    {
        if (row is not { CanDelete: true }) return;
        _page.Dialog.CreateDialog("Delete this regulation?", $"{row.Citation} is deleted for your whole team. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    _page.Dialog.Close(true);
                    if (Attempt(() => Regulations.Delete(row.Regulation)) is { } problem) NotifyUser("Regulations", problem, success: false);
                    Reload();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _page.Dialog.Close(false))
            .Dismissible()
            .Show();
    }
}
