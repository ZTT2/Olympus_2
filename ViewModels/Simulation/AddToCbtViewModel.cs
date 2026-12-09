using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A CBT section Add to CBT can put the item in: its id, library and "Physics › CT › Image quality" path.</summary>
public sealed record CbtSectionChoice(int Id, string Library, string Path)
{
    public override string ToString() => Path;
}

/// <summary>
/// Add to CBT (SRD-10), in a side sheet on a Complete study: the CBT section, Picture (the slice on screen with its window, stamped
/// SIMULATED, copied into the CBT folder so it syncs) or Exercise (a CBT exercise that shows this study in Sim Rad, CBT-10), the title
/// and the caption. Save adds the item at the end of the section; <see cref="Added"/> then names it.
/// </summary>
public sealed partial class AddToCbtViewModel : ViewModelBase
{
    private readonly string _studyUid;
    private readonly byte[]? _png;

    public AddToCbtViewModel(string studyName, string studyUid, byte[]? stampedPng, IReadOnlyList<CbtSectionChoice> sections)
    {
        _studyUid = studyUid;
        _png = stampedPng;
        Sections = sections;
        _title = studyName;
        _asPicture = stampedPng is not null;
        if (stampedPng is not null)
        {
            using var stream = new MemoryStream(stampedPng);
            Preview = DecodeOrNull(stream);
        }
    }

    public IReadOnlyList<CbtSectionChoice> Sections { get; }
    public bool HasNoSections => Sections.Count == 0;

    [ObservableProperty] private CbtSectionChoice? _section;

    /// <summary>Add as Picture (else as Exercise). Picture needs the slice on screen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AsExercise), nameof(KindHint))]
    private bool _asPicture;

    public bool AsExercise
    {
        get => !AsPicture;
        set => AsPicture = !value;
    }

    /// <summary>A slice is on screen, so Picture can be chosen.</summary>
    public bool CanAddPicture => _png is not null;

    public Bitmap? Preview { get; }

    public string KindHint => AsPicture
        ? "The picture is the slice on screen with its window, stamped SIMULATED. It has no patient details and syncs with the CBT library."
        : CanAddPicture
            ? "An exercise opens this study in Sim Rad. Sim Rad studies stay on this computer, so it works here."
            : "An exercise opens this study in Sim Rad. Open the images to add the slice on screen as a picture instead.";

    [ObservableProperty] private string? _title;
    [ObservableProperty] private string? _caption;
    [ObservableProperty] private string? _message;

    /// <summary>Where the item went (the toast's Open in CBT); null until saved.</summary>
    public (string Library, int SectionId, int ItemId)? Added { get; private set; }

    /// <summary>Closes the sheet: true when the item was added. Set by the page.</summary>
    public Action<bool>? Closer { get; set; }

    [RelayCommand]
    private void Save()
    {
        Message = null;
        if (Section is not { } section)
        {
            Message = "Choose the CBT section.";
            return;
        }
        if (string.IsNullOrWhiteSpace(Title))
        {
            Message = "Enter a title.";
            return;
        }
        int id = 0;
        Message = Attempt(() => id = AsPicture && _png is { } png ? AddPicture(section, png) : AddExercise(section), "Could not add the item to CBT.");
        if (Message is not null) return;
        Added = (section.Library, section.Id, id);
        Closer?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => Closer?.Invoke(false);

    private int AddExercise(CbtSectionChoice section) =>
        CbtLibrary.Add(new CbtNode(0, section.Library, section.Id, CbtKinds.Exercise, Title!.Trim(), Caption.NullIfBlank(),
            Url: CbtExercise.SimRad(_studyUid)));

    private int AddPicture(CbtSectionChoice section, byte[] png)
    {
        var temp = Path.Combine(Path.GetTempPath(), $"{SafeName(Title!)}-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(temp, png);
        try
        {
            var stored = CbtLibrary.CopyIntoLibrary(temp, CbtKinds.Picture);
            return CbtLibrary.Add(new CbtNode(0, section.Library, section.Id, CbtKinds.Picture, Title!.Trim(), Caption.NullIfBlank(), stored));
        }
        finally
        {
            File.Delete(temp);
        }
    }

    internal static string SafeName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(title.Trim().Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
        return safe.Length == 0 ? "Simulated" : safe[..Math.Min(safe.Length, 60)];
    }

    private static Bitmap? DecodeOrNull(Stream stream)
    {
        try
        {
            return new Bitmap(stream);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
