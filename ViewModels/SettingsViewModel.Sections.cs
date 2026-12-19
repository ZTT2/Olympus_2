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
        nameof(IsSyncShown), nameof(IsSyncPanelShown), nameof(IsAppearanceShown), nameof(IsDisplayShown), nameof(IsSimulationShown), nameof(IsDicomListenerShown), nameof(IsDicomListenerPanelShown),
        nameof(IsAboutShown), nameof(IsHistoryShown), nameof(CanResetSection), nameof(IsAccessibilityShown), nameof(IsRegionShown), nameof(IsSidebarShown), nameof(IsShortcutsShown), nameof(IsCalendarShown), nameof(IsWorkDefaultsShown), nameof(IsWorkDefaultsPanelShown), nameof(IsExportsShown), nameof(IsWritingShown),
        nameof(CurrentScope), nameof(CurrentTitle), nameof(CurrentChip))]
    private SettingsSection? _currentSection;

    public bool IsProfileShown => CurrentSection?.Key == ProfileSection;
    public bool IsPasswordShown => IsProfileShown;
    public bool IsStartShown => CurrentSection?.Key == StartSection;
    public bool IsNotificationsShown => CurrentSection?.Key == NotificationsSection;
    public bool IsSyncShown => CurrentSection?.Key == SyncSection;
    public bool IsSyncPanelShown => IsSyncShown && CanUseMultiUserSync;
    public bool IsAppearanceShown => CurrentSection?.Key == AppearanceSection;
    public bool IsDisplayShown => IsAppearanceShown;
    public bool IsSimulationShown => IsDicomListenerShown && CanUseSimulation;
    public bool IsDicomListenerShown => CurrentSection?.Key == DicomListenerSection;
    public bool IsDicomListenerPanelShown => IsDicomListenerShown && CanUseDicomListener;
    public bool IsAboutShown => CurrentSection?.Key == AboutSection;
    public bool IsHistoryShown => IsAboutShown && GlobalConfig.currentUser?.UserId is not null;
    public bool IsAccessibilityShown => IsAppearanceShown;
    public bool IsRegionShown => CurrentSection?.Key == RegionSection;
    public bool IsSidebarShown => IsStartShown && CanChooseSidebarPages;
    public bool IsShortcutsShown => CurrentSection?.Key == ShortcutsSection;
    public bool IsWorkDefaultsShown => CurrentSection?.Key == WorkDefaultsSection;
    public bool IsWorkDefaultsPanelShown => IsWorkDefaultsShown && CanUseWorkDefaults;

    public string CurrentTitle => CurrentSection?.Title ?? string.Empty;

    /// <summary>The shown section's scope chip: "Your account" or "This computer".</summary>
    public string CurrentScope => CurrentSection?.Scope ?? string.Empty;

    /// <summary>The shown section's chip: its scope, or "Your account, this computer" for what is kept per account here.</summary>
    public string CurrentChip => CurrentSection?.Chip ?? string.Empty;

    /// <summary>The chip of account settings kept on this computer only (notifications, start page, the sync connection).</summary>
    public const string OnThisComputer = "Your account, this computer";

    /// <summary>The keys of the sections this account sees, in list order.</summary>
    public IReadOnlyList<string> SectionKeys => _sections.Select(s => s.Key).ToList();

    /// <summary>Maps merged child section keys onto their consolidated parent group key so deep links keep working.</summary>
    public static string? CanonicalSection(string? key) => key switch
    {
        PasswordSection => ProfileSection,
        SidebarSection => StartSection,
        CalendarSection => SyncSection,
        DisplaySection or AccessibilitySection => AppearanceSection,
        ExportsSection or WritingSection => WorkDefaultsSection,
        SimulationSection => DicomListenerSection,
        HistorySection => AboutSection,
        _ => key
    };

    private void BuildSections()
    {
        void Add(string key, string title, string scope, string keywords, bool shown = true, string? chip = null)
        {
            if (shown) _sections.Add(new SettingsSection(key, title, scope, keywords, chip));
        }

        const string account = SettingsSection.YourAccount, computer = SettingsSection.ThisComputer;
        // 10 logical groups (5 Your account, 5 This computer) merging closely related sibling sections.
        Add(ProfileSection, "Profile and password", account,
            "name email phone office title role username signature certificate pfx pdf sign in change password");
        Add(StartSection, "Navigation and start", account,
            "start on dashboard boards site workspace sign in groups first pinned sidebar pages hide order reorder collapsed folded navigation menu",
            CanChooseStartPage || CanChooseSidebarPages, OnThisComputer);
        Add(NotificationsSection, "Notifications", account, "bell daily summary notices", CanUseNotifications, OnThisComputer);
        Add(ShortcutsSection, "Keyboard shortcuts", account, "keyboard shortcuts keys rebind hotkey key binding conflicts",
            GlobalConfig.currentUser?.UserId is not null, OnThisComputer);
        Add(SyncSection, "Sync and calendar", account,
            "sync server devices connect calendar outlook google microsoft 365 feed ics subscribe events visits two-way",
            CanUseMultiUserSync || CanUseCalendar, OnThisComputer);

        Add(AppearanceSection, "Display", computer,
            "mode dark light colours colors theme style density glass transparency text size scale zoom full screen window display accessibility reduce motion animation focus ring keyboard icons status pills large click targets touch");
        Add(WorkDefaultsSection, "Workflow and exports", computer,
            "work defaults start time day mileage rate miles kit favourite equipment visit travel timer exports files folder pdf csv zip file name pattern save as spell check dictionary words text shortcuts expand snippets terms definitions hover glossary");
        Add(RegionSection, "Region", computer, "region date format time clock 12 24 hour week start monday sunday decimal separator comma");
        Add(DicomListenerSection, "Instruments and simulation", computer,
            "dicom listener receive images scanner pacs c-store store scp ae title port inbox import folder sim rad workspace compute gpu cpu cache quota reference data radionuclide",
            CanUseDicomListener || CanUseSimulation);
        Add(AboutSection, "About and history", computer,
            "version data folder database tour radionuclide history recent changes undo log");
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
        if (CurrentSection is not { } shown || shown.Matches(SectionFilter)) return;
        if (AccountSections.Concat(ComputerSections).FirstOrDefault() is { } first) ShowSection(first.Key);
    }

    /// <summary>Shows a section (by key or merged alias), reading its data and its merged sibling data the first time.</summary>
    [RelayCommand]
    public void ShowSection(string? key)
    {
        var canonical = CanonicalSection(key);
        if (_sections.FirstOrDefault(s => s.Key == canonical) is not { } section) return;
        foreach (var s in _sections) s.IsSelected = ReferenceEquals(s, section);
        CurrentSection = section;
        foreach (var sub in SubKeysOf(section.Key)) LoadSection(sub);
    }

    private static IReadOnlyList<string> SubKeysOf(string groupKey) => groupKey switch
    {
        ProfileSection => [ProfileSection, PasswordSection],
        StartSection => [StartSection, SidebarSection],
        SyncSection => [SyncSection, CalendarSection],
        AppearanceSection => [AppearanceSection, DisplaySection, AccessibilitySection],
        WorkDefaultsSection => [WorkDefaultsSection, ExportsSection, WritingSection],
        DicomListenerSection => [DicomListenerSection, SimulationSection],
        AboutSection => [AboutSection, HistorySection],
        _ => [groupKey]
    };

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
