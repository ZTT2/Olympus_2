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

namespace Olympus_2.ViewModels.Compliance;

/// <summary>One physicist the qualification letter may name, with the check box that puts them on it.</summary>
public sealed partial class LetterPersonChoice(QualificationCandidate candidate) : ObservableObject
{
    public int UserId { get; } = candidate.UserId;

    public string Name { get; } = candidate.Name;

    /// <summary>"did tests here in 2026", the hint under the name.</summary>
    public string Hint { get; } = candidate.TestedHere ? "tested at this site that year" : "";

    [ObservableProperty] private bool _isChosen = candidate.TestedHere;
}

/// <summary>
/// The physicist qualification letter (B3.05), under the Credentials list: choose a site and a year, tick the physicists (those who tested at the site that year are ticked),
/// and save a PDF letter of their certifications, registrations, licences and education credits for an accreditation or MQSA file. Only an administrator can name a colleague.
/// </summary>
public sealed partial class QualificationLetterPanelViewModel : ObservableObject
{
    private readonly Func<DateTime> _today;
    private Dictionary<string, int> _sites = new(StringComparer.CurrentCultureIgnoreCase);

    public QualificationLetterPanelViewModel(Func<DateTime>? today = null)
    {
        _today = today ?? (() => DateTime.Today);
        var year = _today().Year;
        Years = Enumerable.Range(0, 6).Select(i => year - i).ToList();
        _year = year;
    }

    public IReadOnlyList<int> Years { get; }

    public IReadOnlyList<string> SiteChoices { get; private set; } = [];

    public ObservableCollection<LetterPersonChoice> People { get; } = [];

    public bool HasPeople => People.Count > 0;

    public bool IsAdministrator => GlobalConfig.currentUser is { IsAdministrator: true };

    [ObservableProperty] private string? _site;

    [ObservableProperty] private int _year;

    [ObservableProperty] private string? _message;

    public void SetSites(IReadOnlyDictionary<string, int> sites)
    {
        _sites = new Dictionary<string, int>(sites, StringComparer.CurrentCultureIgnoreCase);
        SiteChoices = _sites.Keys.ToList();
        OnPropertyChanged(nameof(SiteChoices));
        if (Site is null || !_sites.ContainsKey(Site)) Site = null;
    }

    partial void OnSiteChanged(string? value) => ReadPeople();

    partial void OnYearChanged(int value) => ReadPeople();

    private void ReadPeople()
    {
        People.Clear();
        Message = null;
        if (Site is null || !_sites.TryGetValue(Site, out var id)) { OnPropertyChanged(nameof(HasPeople)); return; }
        var candidates = QualificationLetters.Candidates(GlobalConfig.currentUser, id, Year);
        // Nobody tested there that year (or the names do not match): the signed-in account is ticked, so Save is never an empty letter by accident.
        var choices = candidates.Select(c => new LetterPersonChoice(c)).ToList();
        if (choices.Count > 0 && choices.All(c => !c.IsChosen))
            choices.FirstOrDefault(c => c.UserId == GlobalConfig.currentUser?.UserId)?.IsChosen = true;
        foreach (var choice in choices) People.Add(choice);
        OnPropertyChanged(nameof(HasPeople));
    }

    /// <summary>The letter for what is chosen, or null with the reason in <see cref="Message"/>.</summary>
    public QualificationLetter? Build()
    {
        var chosen = People.Where(p => p.IsChosen).Select(p => p.UserId).ToList();
        if (QualificationLetters.Problem(Site, Year, chosen.Count) is { } problem) { Message = problem; return null; }
        if (GlobalConfig.currentUser is not { } me) return null;
        return QualificationLetters.Build(me, Site!, Year, chosen, _today());
    }

    [RelayCommand]
    private async Task SaveLetter(Control? anchor)
    {
        Message = null;
        if (Build() is not { } letter) return;
        var saved = await ExportService.SaveAsync(anchor, "Save the qualification letter", QualificationLetters.FileName(letter.Site, letter.Year), ExportService.PdfFile,
            () => Task.Run(() => QualificationLetterSheet.GeneratePdf(letter, PracticeBrandManager.LoadLetterhead())));
        if (saved is not null) Message = $"Saved the letter for {letter.People.Count} physicist{(letter.People.Count == 1 ? "" : "s")}.";
    }
}
