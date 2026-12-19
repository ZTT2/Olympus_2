using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>Collapsible session metadata strip and platform-native key caps for the testing dialog.</summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>Whether Test date, Test type and Physicist are expanded for editing (default false: readings get the room).</summary>
    [ObservableProperty] private bool _isMetadataExpanded;

    /// <summary>One-line summary shown while the metadata row is collapsed (e.g. "Annual · 2026-12-19 · Zack").</summary>
    public string MetadataSummary
    {
        get
        {
            var text = string.Join(" · ", new[] { TestType, TestDateText, Physicist }.Where(s => !string.IsNullOrWhiteSpace(s)));
            return text.Length > 0 ? text : "Session details";
        }
    }

    /// <summary>Platform-native key caps for the testing dialog footer and Tools menu.</summary>
    public string SaveKeyCap => KeyMap.FormatKey("Ctrl+S");
    public string CompleteKeyCap => KeyMap.FormatKey("Ctrl+Enter");
    public string FindKeyCap => KeyMap.FormatKey("Ctrl+F");
    public string ReadBackKeyCap => KeyMap.FormatKey("Ctrl+R");
    public string UndoKeyCap => KeyMap.FormatKey("Ctrl+Z");
    public string RedoKeyCap => KeyMap.FormatKey("Ctrl+Y");

    [RelayCommand]
    private void ToggleMetadata() => IsMetadataExpanded = !IsMetadataExpanded;

    private void InitMetadata() => PropertyChanged += OnMetadataPropertyChanged;

    private void CloseMetadata() => PropertyChanged -= OnMetadataPropertyChanged;

    private void OnMetadataPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TestType) or nameof(TestDateText) or nameof(Physicist))
            OnPropertyChanged(nameof(MetadataSummary));
    }
}
