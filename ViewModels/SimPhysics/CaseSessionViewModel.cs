using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.Training;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.SimPhysics;

/// <summary>A service engineer question on a case (SPH.17): asked or not, and its answer once asked.</summary>
public sealed partial class CaseQuestionRow(CaseQuestion question, Action<CaseQuestionRow> asked) : ObservableObject
{
    public CaseQuestion Question { get; } = question;
    public string Text => Question.Question;
    public string CostText => $"{Question.Cost} points";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanAsk))] private bool _isAsked;
    public bool CanAsk => !IsAsked;
    public string Answer => Question.Answer;

    [RelayCommand]
    private void Ask()
    {
        if (IsAsked) return;
        IsAsked = true;
        asked(this);
    }
}

/// <summary>An artifact or test name on a case that opens its CBT Physics library section (SPH.13).</summary>
public sealed partial class CaseTermLink(string term, Action<string> open)
{
    public string Term { get; } = term;

    [RelayCommand]
    private void Open() => open(Term);
}

/// <summary>
/// One case being worked (SPH.03): the case file first (service log, QC numbers, symptom), questions to the service engineer that cost
/// points (SPH.17), hints, the causes to choose from, then the images, the answer, the part picture (SPH.16) and the best question path.
/// With <see cref="CaseFileFirst"/> off the image shows from the start.
/// </summary>
public sealed partial class CaseSessionViewModel : ObservableObject
{
    private readonly Action<string> _openTerm;

    public CaseSessionViewModel(PhysicsCase physicsCase, bool caseFileFirst, Action<string>? openTerm = null)
    {
        Case = physicsCase;
        CaseFileFirst = caseFileFirst;
        _openTerm = openTerm ?? OpenInCbt;
        IsRevealed = !caseFileFirst;
        Image = TrainingImages.Make(physicsCase.Artifact, physicsCase.Strength, TrainingImages.SeedOf(physicsCase.Key));
        Questions = new ObservableCollection<CaseQuestionRow>(physicsCase.Questions.Select(q => new CaseQuestionRow(q, _ => QuestionAsked())));
        Terms = physicsCase.Terms.Select(t => new CaseTermLink(t, _openTerm)).ToList();
        CatalogueText = CatalogueLine(physicsCase.Part);
        (PartPictureImage, PartPictureLabel) = PictureOf(physicsCase.Part);
    }

    /// <summary>The part's picture from a Resources component model (SPH.16); null: the drawn imaging chain shows alone.</summary>
    public Avalonia.Media.Imaging.Bitmap? PartPictureImage { get; }

    /// <summary>"Picture: GE FlashPad (flashpad.jpg), from Resources".</summary>
    public string? PartPictureLabel { get; }

    public bool HasPartPicture => PartPictureImage is not null;

    private static (Avalonia.Media.Imaging.Bitmap?, string?) PictureOf(MachinePart part)
    {
        try
        {
            if (PartPictures.For(part) is not { } picture || ImageService.TryDecode(picture.Data) is not { } bitmap) return (null, null);
            return (bitmap, $"Picture: {picture.Label}, from Resources");
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return (null, null);
        }
    }

    public PhysicsCase Case { get; }
    public bool CaseFileFirst { get; }
    public TrainingImage Image { get; }
    public ObservableCollection<CaseQuestionRow> Questions { get; }
    public bool HasQuestions => Questions.Count > 0;
    public IReadOnlyList<CaseTermLink> Terms { get; }
    public bool HasTerms => Terms.Count > 0;
    public string Header => $"{Case.Modality} · {Case.UnitLabel}{(Case.PhantomLabel is { Length: > 0 } p ? " · " + p : string.Empty)}";
    public bool HasServiceLog => Case.ServiceLog.Length > 0;
    public bool HasQcNumbers => Case.QcNumbers.Count > 0;
    public bool HasSymptom => Case.Symptom.Length > 0;
    public string PartLabel => PhysicsCases.PartLabel(Case.Part);
    public string PartWhere => PhysicsCases.PartWhere(Case.Part);
    public string? CatalogueText { get; }
    public bool HasCatalogueText => CatalogueText is not null;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsRevealButton))] private bool _isRevealed;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanCheck))] private string? _selectedCause;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanCheck), nameof(ShowsRevealButton))] private bool _isChecked;
    [ObservableProperty] private bool _isRight;
    [ObservableProperty] private string? _resultText;
    [ObservableProperty] private string _pointsText = $"{PhysicsCases.StartPoints} points to spend";
    [ObservableProperty] private string? _bestPathText;

    public ObservableCollection<string> ShownHints { get; } = new();
    public bool HasMoreHints => ShownHints.Count < Case.Hints.Count;
    public bool CanCheck => !IsChecked && SelectedCause is not null;
    public bool ShowsRevealButton => !IsRevealed && !IsChecked;

    /// <summary>Raised once when the trainee checks an answer: whether it was right (the page records the drill result).</summary>
    public event Action<bool>? Answered;

    private void QuestionAsked()
    {
        var score = PhysicsCases.ScoreQuestions(Case, Questions.Where(q => q.IsAsked).Select(q => q.Question));
        PointsText = $"{score.PointsLeft} points left";
    }

    [RelayCommand]
    private void ShowHint()
    {
        if (HasMoreHints) ShownHints.Add(Case.Hints[ShownHints.Count]);
        OnPropertyChanged(nameof(HasMoreHints));
    }

    [RelayCommand]
    private void Reveal() => IsRevealed = true;

    [RelayCommand]
    private void CheckAnswer()
    {
        if (!CanCheck) return;
        IsChecked = true;
        IsRevealed = true;
        IsRight = Case.IsAnswer(SelectedCause);
        ResultText = IsRight ? $"Right: {Case.Answer}." : $"Not this time. The cause was: {Case.Answer}.";
        var score = PhysicsCases.ScoreQuestions(Case, Questions.Where(q => q.IsAsked).Select(q => q.Question));
        if (Case.Questions.Count > 0)
            BestPathText = $"Best path ({score.BestCost} points): " + string.Join(" → ", score.BestPath.Select(q => q.Question)) +
                           (score.Wasted > 0 ? $" You spent {score.Wasted} points on questions that did not help." : string.Empty);
        Answered?.Invoke(IsRight);
    }

    private static void OpenInCbt(string term)
    {
        List<CbtNode> nodes;
        try
        {
            nodes = CbtLibrary.GetAll(CbtLibraries.Physics);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            nodes = [];
        }

        CbtNavigator.Open(CbtLibraries.Physics, CbtLinks.SectionFor(term, nodes));
    }

    /// <summary>"Resources holds 3 X-ray detector models: …" for a part with a component catalogue (SPH.16); null otherwise.</summary>
    private static string? CatalogueLine(MachinePart part)
    {
        if (PhysicsCases.CatalogueOf(part) is not { } kind) return null;
        try
        {
            var models = ReferenceComponents.GetComponents(kind);
            if (models.Count == 0) return null;
            var names = string.Join(", ", models.Take(3).Select(m => m.DisplayName));
            return $"Resources holds {models.Count} {ReferenceComponents.Label(kind).ToLowerInvariant()} model{(models.Count == 1 ? "" : "s")}: {names}{(models.Count > 3 ? ", …" : string.Empty)}.";
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return null;
        }
    }
}
