using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// One entry of Settings' section list (SET-01): its title, who it belongs to (SET-02: "Your account", which follows the person
/// to every computer, or "This computer") and the words the settings filter also finds it by.
/// </summary>
public sealed partial class SettingsSection : ObservableObject
{
    public const string YourAccount = "Your account";
    public const string ThisComputer = "This computer";

    public SettingsSection(string key, string title, string scope, string keywords, string? chip = null)
    {
        Chip = chip ?? scope;
        Key = key;
        Title = title;
        Scope = scope;
        Keywords = keywords;
    }

    public string Key { get; }
    public string Title { get; }

    /// <summary><see cref="YourAccount"/> or <see cref="ThisComputer"/>: the scope chip on the section's heading.</summary>
    public string Scope { get; }

    public string Keywords { get; }

    /// <summary>The scope chip's words: the scope, or where the setting is really kept ("Your account, this computer").</summary>
    public string Chip { get; }

    /// <summary>The section shown; its entry in the list is drawn as current.</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>True when every word of <paramref name="filter"/> is in the title or the keywords (an empty filter matches all).</summary>
    public bool Matches(string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return true;
        var text = Title + " " + Keywords;
        return filter.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Settings' section list (SET-01, SET-02, SET-06): the sections grouped "Your account" and "This computer", one shown at a time,
/// a filter that narrows the list, and each section read the first time it is shown (then kept while the page is open).
/// </summary>
public partial class SettingsViewModel
{
    public const string ProfileSection = "profile";
    public const string PasswordSection = "password";
    public const string StartSection = "start";
    public const string NotificationsSection = "notifications";
    public const string SyncSection = "sync";
    public const string AppearanceSection = "appearance";
    public const string DisplaySection = "display";
    public const string SimulationSection = "simulation";
    public const string DicomListenerSection = "dicom-listener";
    public const string AboutSection = "about";

    private readonly List<SettingsSection> _sections = new();
    private readonly HashSet<string> _loadedSections = new(StringComparer.Ordinal);

    /// <summary>The "Your account" group of the section list, as the filter leaves it.</summary>
    public BulkObservableCollection<SettingsSection> AccountSections { get; } = new();

    /// <summary>The "This computer" group of the section list, as the filter leaves it.</summary>
    public BulkObservableCollection<SettingsSection> ComputerSections { get; } = new();

    public bool HasAccountSections => AccountSections.Count > 0;
    public bool HasComputerSections => ComputerSections.Count > 0;

    /// <summary>The filter matched no section.</summary>
    public bool HasNoSectionMatch => !HasAccountSections && !HasComputerSections;

    /// <summary>The settings filter (Ctrl+F): narrows the section list to the sections whose title or keywords match.</summary>
    [ObservableProperty] private string? _sectionFilter;

    partial void OnSectionFilterChanged(string? value) => ApplySectionFilter();

    /// <summary>The section shown on the right.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProfileShown), nameof(IsPasswordShown), nameof(IsStartShown), nameof(IsNotificationsShown),
        nameof(IsSyncShown), nameof(IsAppearanceShown), nameof(IsDisplayShown), nameof(IsSimulationShown), nameof(IsDicomListenerShown),
        nameof(IsAboutShown), nameof(IsHistoryShown), nameof(CanResetSection), nameof(IsAccessibilityShown), nameof(IsRegionShown), nameof(IsSidebarShown), nameof(IsShortcutsShown), nameof(IsCalendarShown), nameof(IsWorkDefaultsShown), nameof(IsExportsShown), nameof(IsWritingShown),
        nameof(CurrentScope), nameof(CurrentTitle), nameof(CurrentChip))]
    private SettingsSection? _currentSection;

    public bool IsProfileShown => CurrentSection?.Key == ProfileSection;
    public bool IsPasswordShown => CurrentSection?.Key == PasswordSection;
    public bool IsStartShown => CurrentSection?.Key == StartSection;
    public bool IsNotificationsShown => CurrentSection?.Key == NotificationsSection;
    public bool IsSyncShown => CurrentSection?.Key == SyncSection;
    public bool IsAppearanceShown => CurrentSection?.Key == AppearanceSection;
    public bool IsDisplayShown => CurrentSection?.Key == DisplaySection;
    public bool IsSimulationShown => CurrentSection?.Key == SimulationSection;
    public bool IsDicomListenerShown => CurrentSection?.Key == DicomListenerSection;
    public bool IsAboutShown => CurrentSection?.Key == AboutSection;
    public bool IsHistoryShown => CurrentSection?.Key == HistorySection;
    public bool IsAccessibilityShown => CurrentSection?.Key == AccessibilitySection;
    public bool IsRegionShown => CurrentSection?.Key == RegionSection;
    public bool IsSidebarShown => CurrentSection?.Key == SidebarSection;
    public bool IsShortcutsShown => CurrentSection?.Key == ShortcutsSection;
    public bool IsWorkDefaultsShown => CurrentSection?.Key == WorkDefaultsSection;

    public string CurrentTitle => CurrentSection?.Title ?? string.Empty;

    /// <summary>The shown section's scope chip: "Your account" or "This computer".</summary>
    public string CurrentScope => CurrentSection?.Scope ?? string.Empty;

    /// <summary>The shown section's chip: its scope, or "Your account, this computer" for what is kept per account here.</summary>
    public string CurrentChip => CurrentSection?.Chip ?? string.Empty;

    /// <summary>The chip of account settings kept on this computer only (notifications, start page, the sync connection).</summary>
    public const string OnThisComputer = "Your account, this computer";

    /// <summary>The keys of the sections this account sees, in list order.</summary>
    public IReadOnlyList<string> SectionKeys => _sections.Select(s => s.Key).ToList();

    private void BuildSections()
    {
        void Add(string key, string title, string scope, string keywords, bool shown = true, string? chip = null)
        {
            if (shown) _sections.Add(new SettingsSection(key, title, scope, keywords, chip));
        }

        const string account = SettingsSection.YourAccount, computer = SettingsSection.ThisComputer;
        Add(ProfileSection, "Profile and signature", account, "name email phone office title role username signature certificate pfx pdf");
        Add(PasswordSection, "Password", account, "sign in change password");
        Add(StartSection, "Start page", account, "start on dashboard boards site workspace sign in groups first pinned", CanChooseStartPage,
            OnThisComputer);
        Add(NotificationsSection, "Notifications", account, "bell daily summary notices", CanUseNotifications, OnThisComputer);
        Add(SidebarSection, "Sidebar pages", account, "sidebar pages hide order reorder collapsed folded navigation menu", CanChooseSidebarPages,
            OnThisComputer);
        Add(ShortcutsSection, "Keyboard shortcuts", account, "keyboard shortcuts keys rebind hotkey key binding conflicts",
            GlobalConfig.currentUser?.UserId is not null, OnThisComputer);
        Add(WorkDefaultsSection, "Work defaults", account, "work defaults start time day mileage rate miles kit favourite equipment visit travel", CanUseWorkDefaults);
        Add(SyncSection, "Multi-user Sync", account, "sync server devices connect", CanUseMultiUserSync, OnThisComputer);
        Add(CalendarSection, "Calendar", account, "calendar outlook google microsoft 365 feed ics subscribe events visits two-way connect", CanUseCalendar,
            OnThisComputer);
        Add(AppearanceSection, "Appearance", computer, "mode dark light colours colors theme style density glass transparency");
        Add(DisplaySection, "Text size and window", computer, "text size scale zoom full screen window display");
        Add(AccessibilitySection, "Accessibility", computer,
            "accessibility reduce motion animation focus ring keyboard icons status pills large click targets touch");
        Add(RegionSection, "Region", computer, "region date format time clock 12 24 hour week start monday sunday decimal separator comma");
        Add(SimulationSection, "Simulation on this computer", computer,
            "sim rad workspace compute gpu cpu cache quota reference data radionuclide", CanUseSimulation);
        Add(DicomListenerSection, "DICOM Listener", computer,
            "dicom listener receive images scanner pacs c-store store scp ae title port inbox import folder", CanUseDicomListener);
        Add(HistorySection, "Change history", account, "history recent changes undo log", GlobalConfig.currentUser?.UserId is not null,
            OnThisComputer);
        Add(ExportsSection, "Exports", computer, "exports files folder pdf csv zip file name pattern save as site unit test date");
        Add(WritingSection, "Writing aids", computer, "spell check dictionary words text shortcuts expand snippets terms definitions hover glossary");
        Add(AboutSection, "About Olympus", computer, "version data folder database tour radionuclide");
        ApplySectionFilter();
    }

    private void ApplySectionFilter()
    {
        AccountSections.ReplaceAll(_sections.Where(s => s.Scope == SettingsSection.YourAccount && s.Matches(SectionFilter)));
        ComputerSections.ReplaceAll(_sections.Where(s => s.Scope == SettingsSection.ThisComputer && s.Matches(SectionFilter)));
        OnPropertyChanged(nameof(HasAccountSections));
        OnPropertyChanged(nameof(HasComputerSections));
        OnPropertyChanged(nameof(HasNoSectionMatch));
        // The shown section stays while it still matches; otherwise the first match is shown.
        // Before the first section is shown (while the list is built) nothing is shown or read here: the constructor picks it.
        if (CurrentSection is not { } shown || shown.Matches(SectionFilter)) return;
        if (AccountSections.Concat(ComputerSections).FirstOrDefault() is { } first) ShowSection(first.Key);
    }

    /// <summary>Shows a section (by key), reading what it shows the first time. An unknown key, or one hidden from this account, does nothing.</summary>
    [RelayCommand]
    public void ShowSection(string? key)
    {
        if (_sections.FirstOrDefault(s => s.Key == key) is not { } section) return;
        foreach (var s in _sections) s.IsSelected = ReferenceEquals(s, section);
        CurrentSection = section;
        LoadSection(section.Key);
    }

    /// <summary>The first look at a section reads its data; later looks keep it (SET-06).</summary>
    private void LoadSection(string key)
    {
        if (!_loadedSections.Add(key)) return;
        switch (key)
        {
            case ProfileSection: LoadProfile(); break;
            case PasswordSection: _ = WindowsHello.Load(); break;
            case StartSection: LoadStartPage(); break;
            case NotificationsSection: LoadNotificationSettings(); break;
            case SyncSection: LoadMultiUserSync(); break;
            case CalendarSection: LoadCalendar(); break;
            case AppearanceSection:
                RebuildSwatches();
                RebuildStyleChoices();
                LoadFollowMyAccount();
                break;
            case SimulationSection: LoadSimulationSettings(); break;
            case DicomListenerSection: LoadDicomListener(); break;
            case HistorySection: LoadHistory(); break;
            case AccessibilitySection: LoadAccessibility(); break;
            case RegionSection: LoadRegion(); break;
            case SidebarSection: LoadSidebarPages(); break;
            case ShortcutsSection: LoadShortcuts(); break;
            case AboutSection:
                LoadAppUpdates();
                _ = CheckHealth();
                break;
            case DisplaySection:
                LoadFieldMode();
                LoadFollowMyAccount();
                break;
            case WorkDefaultsSection: LoadWorkDefaults(); break;
            case ExportsSection: LoadExports(); break;
            case WritingSection: LoadWriting(); break;
        }
    }

    /// <summary>True once a section's data has been read (tests).</summary>
    internal bool IsSectionLoaded(string key) => _loadedSections.Contains(key);
}
