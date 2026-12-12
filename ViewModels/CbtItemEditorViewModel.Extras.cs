using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.Records;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The editor's ideas-wave fields: tags on any item (CBT.15), a video's or sound's chapters (CBT.06) and caption file (CBT.05), and the
/// tests a content block is read before (CBT.12). Saved with the item, inside Save's attempt.
/// </summary>
public partial class CbtItemEditorViewModel
{
    /// <summary>A video or a sound recording: it has chapters and captions.</summary>
    public bool Plays => CbtKinds.Plays(Kind);

    /// <summary>A content block (not a section, not an exercise) can be linked to tests.</summary>
    public bool TakesTests => CbtKinds.IsBlock(Kind) && !IsExercise;

    // ------------------------------------------------------------------ tags (CBT.15)

    /// <summary>The tags, separated by commas ("CT, dosimetry, safety").</summary>
    [ObservableProperty] private string? _tagsText;

    public string TagsHint => "Separate tags with commas. Tags find items across sections with the Tags chip of the filter bar.";

    // ------------------------------------------------------------------ chapters (CBT.06)

    /// <summary>The chapters, one per line: "0:00 Beam hardening".</summary>
    [ObservableProperty] private string? _chaptersText;

    public string ChaptersHint => "One chapter per line: the start time, then the title (0:00 Beam hardening, 6:20 Ring artifacts).";

    // ------------------------------------------------------------------ captions (CBT.05)

    /// <summary>The caption file saved with the item (an attached .srt or .vtt), or null.</summary>
    private CbtNode? _savedCaption;

    /// <summary>A newly chosen caption file (full path); replaces the saved one on Save.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CaptionDisplay), nameof(HasCaption))]
    private string? _newCaption;

    /// <summary>The saved caption file is taken off (deleted on Save).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CaptionDisplay), nameof(HasCaption))]
    private bool _captionRemoved;

    public bool HasCaption => NewCaption is not null || (_savedCaption is not null && !CaptionRemoved);

    public string CaptionDisplay => NewCaption is { } f ? Path.GetFileName(f)
        : _savedCaption is { } s && !CaptionRemoved ? Path.GetFileName(s.FilePath ?? s.Title) : "No caption file";

    /// <summary>Uses a caption file chosen outside the picker (tests, drag and drop).</summary>
    public void UseCaption(string path)
    {
        NewCaption = path;
        CaptionRemoved = false;
    }

    [RelayCommand]
    private async Task BrowseCaption(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a caption file",
            AllowMultiple = false,
            FileTypeFilter = AttachableFileTypes.PickerFilter("Caption files", CbtCaptions.FileTypes)
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) UseCaption(path);
    }

    [RelayCommand]
    private void ClearCaption()
    {
        NewCaption = null;
        CaptionRemoved = _savedCaption is not null;
    }

    // ------------------------------------------------------------------ Read first before tests (CBT.12)

    /// <summary>The tests of the test suites, read when the editor opens for a content block.</summary>
    public IReadOnlyList<CbtTestChoice> TestChoices { get; private set; } = [];

    public bool HasTestChoices => TestChoices.Count > 0;

    /// <summary>The tests this item is read before.</summary>
    public ObservableCollection<CbtTestChoice> LinkedTests { get; } = new();

    /// <summary>The test chosen in the list, added with Add Test.</summary>
    [ObservableProperty] private CbtTestChoice? _testToAdd;

    [RelayCommand]
    private void AddTest()
    {
        if (TestToAdd is { } test && LinkedTests.All(t => t.TestKey != test.TestKey)) LinkedTests.Add(test);
        TestToAdd = null;
    }

    [RelayCommand]
    private void RemoveTest(CbtTestChoice? test)
    {
        if (test is not null) LinkedTests.Remove(test);
    }

    // ------------------------------------------------------------------ load and save

    private void LoadExtras(CbtNode? existing)
    {
        if (TakesTests) TestChoices = CbtTestLinks.KnownTests();
        if (existing is null) return;
        TagsText = CbtTags.FormatInput(CbtTags.All().GetValueOrDefault(existing.Id) ?? []);
        ChaptersText = existing.Chapters;
        _savedCaption = Attachments.Select(a => a.Saved).FirstOrDefault(a => a is not null && Plays && CbtCaptions.IsCaptionFile(a.FilePath));
        if (TakesTests)
            foreach (var link in CbtTestLinks.Of(existing.Id))
                LinkedTests.Add(TestChoices.FirstOrDefault(t => t.TestKey == link.TestKey) ?? new CbtTestChoice(link.TestKey, link.TestName, string.Empty));
    }

    /// <summary>What is wrong with the extra fields (a chapter line that is not "time title", a caption file that is gone), or null.</summary>
    private string? ExtrasProblem()
    {
        if (Plays && CbtChapters.Read(ChaptersText).Problems is { Count: > 0 } problems)
            return $"Each chapter line starts with a time, as 6:20 Ring artifacts. Check \"{problems[0]}\".";
        if (NewCaption is { } caption && !File.Exists(caption)) return "The chosen caption file no longer exists.";
        if (NewCaption is { } c && !CbtCaptions.IsCaptionFile(c)) return "A caption file is an .srt or .vtt file.";
        return null;
    }

    /// <summary>Saves the tags, the test links and the caption file of item <paramref name="id"/> (inside Save's attempt).</summary>
    private void SaveExtras(int id, List<string> copied)
    {
        CbtTags.Set(id, CbtTags.ParseInput(TagsText));
        if (TakesTests) CbtTestLinks.Set(id, LinkedTests);
        if (!Plays) return;
        if ((CaptionRemoved || NewCaption is not null) && _savedCaption is { } old) CbtLibrary.Delete(old.Id);
        if (NewCaption is { } file)
        {
            var stored = CbtLibrary.CopyIntoLibrary(file, CbtKinds.Attachment);
            copied.Add(stored);
            CbtLibrary.Add(new CbtNode(0, _library, id, CbtKinds.Attachment, Path.GetFileName(file), FilePath: stored));
        }
    }
}
