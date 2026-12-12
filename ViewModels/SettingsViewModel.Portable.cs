using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Export My Settings… and Import My Settings… (SET.10, the page header's More actions): the settings that follow a person
/// (<see cref="PortableSettings"/>) saved to a file and loaded on another computer, with one Undo for the whole import.
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>The signed-in account's portable settings as they are now.</summary>
    internal PortableSettings CurrentPortableSettings()
    {
        var id = GlobalConfig.currentUser?.UserId;
        var notifications = id is { } n && CanUseNotifications ? NotificationStore.Load(n) : null;
        if (notifications is not null)
        {
            notifications.Read = new();
            notifications.LastSummaryDay = null;
        }
        return new PortableSettings
        {
            Exported = DateTime.Now,
            Appearance = new PortableAppearance
            {
                Mode = Mode, Colours = Colours, Style = Style, ReduceTransparency = ReduceTransparency, Density = Density,
                ColourCoding = ColourCoding
            },
            Accessibility = (UiScaleService.Settings.Accessibility ?? new AccessibilityOptions()).Copy(),
            Region = (UiScaleService.Settings.Region ?? new RegionOptions()).Copy(),
            StartOn = id is { } s && CanChooseStartPage ? StartStore.StartOn(s) : null,
            Notifications = notifications,
            Sidebar = id is not null && CanChooseSidebarPages ? CurrentLayout() : null
        };
    }

    /// <summary>Puts every part of <paramref name="file"/> in place; a missing part leaves that part as it is.</summary>
    internal void ApplyPortableSettings(PortableSettings file)
    {
        if (file.Appearance is { } a)
        {
            if (a.Mode is not null) Mode = ThemeService.NormalizeMode(a.Mode);
            if (a.Colours is not null) Colours = ThemeService.NormalizeColours(a.Colours);
            if (a.Style is not null) Style = UiStyleService.Normalize(a.Style);
            ReduceTransparency = a.ReduceTransparency;
            if (a.Density is not null) Density = UiDensityService.Normalize(a.Density);
            if (a.ColourCoding is not null) ColourCoding = ColourCodingService.Normalize(a.ColourCoding);
        }
        if (file.Accessibility is { } access) PutAccessibility(access);
        if (file.Region is { } region) PutRegion(region);
        var id = GlobalConfig.currentUser?.UserId;
        if (file.StartOn is { } start && id is { } s && CanChooseStartPage) SaveStartPage(s, StartPageState.Normalize(start));
        if (file.Notifications is { } notes && id is { } n && CanUseNotifications)
        {
            var kept = NotificationStore.Load(n);
            notes.Read = kept.Read;
            notes.LastSummaryDay = kept.LastSummaryDay;
            NotificationStore.Save(n, notes);
            if (_loadedSections.Contains(NotificationsSection)) LoadNotificationSettings();
        }
        if (file.Sidebar is { } sidebar && id is not null && CanChooseSidebarPages) PutSidebarLayout(sidebar);
    }

    [RelayCommand]
    private async Task ExportSettings(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export my settings",
            SuggestedFileName = PortableSettings.FileNameFor(GlobalConfig.currentUser?.Username, DateTime.Now),
            DefaultExtension = "json",
            FileTypeChoices = [new FilePickerFileType("Olympus settings") { Patterns = ["*.json"] }]
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        Try("Settings", () => File.WriteAllText(path, CurrentPortableSettings().ToJson()),
            $"Settings exported to {Path.GetFileName(path)}", "Your settings could not be exported.");
    }

    [RelayCommand]
    private async Task ImportSettings(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import my settings",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Olympus settings") { Patterns = ["*.json"] }]
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        ImportSettingsFrom(path);
    }

    private bool ImportFailed(string path, Exception e, string message)
    {
        LogService.Warn($"Could not import the settings file {path}", e);
        NotifyUser("Settings", message, success: false);
        return false;
    }

    /// <summary>Reads and applies a settings file, offering Undo; a file that is not one says so and changes nothing.</summary>
    internal bool ImportSettingsFrom(string path)
    {
        PortableSettings file;
        try
        {
            file = PortableSettings.Read(File.ReadAllText(path));
        }
        catch (InvalidDataException e) { return ImportFailed(path, e, e.Message); }
        catch (IOException e) { return ImportFailed(path, e, "The settings file could not be read."); }
        catch (UnauthorizedAccessException e) { return ImportFailed(path, e, "The settings file could not be read."); }
        var before = CurrentPortableSettings();
        if (!Try("Settings", () => ApplyPortableSettings(file), failure: "Your settings could not be imported.")) return false;
        RecordChange(AboutSection, "Imported settings", "Your choices", Path.GetFileName(path));
        OfferUndo($"Settings imported from {Path.GetFileName(path)}", () => ApplyPortableSettings(before));
        return true;
    }
}
