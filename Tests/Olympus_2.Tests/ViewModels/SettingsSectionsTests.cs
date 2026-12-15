using System.Globalization;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Settings page (UI/UX unification, SET-01 to SET-10): the section list and its filter, sections read when first shown, the
/// footer bar and leave guard of the form sections, the password rules, the start page, the notification kinds and Ctrl+,.
/// </summary>
public class SettingsSectionsTests
{
    [AvaloniaFact]
    public void Sections_are_grouped_by_who_they_belong_to_and_the_filter_narrows_them()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = new SettingsViewModel();
            Assert.Equal([SettingsViewModel.ProfileSection, SettingsViewModel.PasswordSection, SettingsViewModel.StartSection,
                    SettingsViewModel.NotificationsSection, SettingsViewModel.SidebarSection, SettingsViewModel.ShortcutsSection,
                    SettingsViewModel.WorkDefaultsSection, SettingsViewModel.CalendarSection, SettingsViewModel.HistorySection],
                vm.AccountSections.Select(s => s.Key));
            Assert.Equal([SettingsViewModel.AppearanceSection, SettingsViewModel.DisplaySection, SettingsViewModel.AccessibilitySection,
                    SettingsViewModel.RegionSection, SettingsViewModel.SimulationSection,
                    SettingsViewModel.DicomListenerSection, SettingsViewModel.ExportsSection, SettingsViewModel.WritingSection, SettingsViewModel.AboutSection],
                vm.ComputerSections.Select(s => s.Key));
            Assert.True(vm.IsAppearanceShown);
            Assert.Equal(SettingsSection.ThisComputer, vm.CurrentChip);

            vm.SectionFilter = "scale";
            Assert.Empty(vm.AccountSections);
            Assert.Equal(SettingsViewModel.DisplaySection, Assert.Single(vm.ComputerSections).Key);
            Assert.True(vm.IsDisplayShown);   // the shown section no longer matched: the first match is shown

            vm.SectionFilter = "no such setting";
            Assert.True(vm.HasNoSectionMatch);

            vm.SectionFilter = null;
            vm.ShowSection(SettingsViewModel.NotificationsSection);
            Assert.Equal(SettingsViewModel.OnThisComputer, vm.CurrentChip);
            vm.ShowSection(SettingsViewModel.ProfileSection);
            Assert.Equal(SettingsSection.YourAccount, vm.CurrentChip);
        }
    }

    [AvaloniaFact]
    public void The_dicom_listener_section_shows_off_and_refuses_an_empty_ae_title()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = new SettingsViewModel();
            vm.ShowSection(SettingsViewModel.DicomListenerSection);
            Assert.True(vm.IsDicomListenerShown);
            Assert.False(vm.DicomListenerEnabled);
            Assert.Equal("Off", vm.DicomListenerStatus);
            Assert.Equal("OLYMPUS", vm.DicomListenerAeTitle);
            Assert.Equal(11112m, vm.DicomListenerPort);

            vm.DicomListenerAeTitle = "  ";
            Assert.True(vm.HasDicomListenerProblem);
            Assert.Equal(Olympus_2.Services.Dicom.DicomListenerState.Off, Olympus_2.Services.Dicom.DicomListener.Shared.State);
            vm.Dispose();
        }
    }

    [AvaloniaFact]
    public void A_section_is_read_the_first_time_it_is_shown()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = new SettingsViewModel();
            Assert.True(vm.IsSectionLoaded(SettingsViewModel.AppearanceSection));
            Assert.False(vm.IsSectionLoaded(SettingsViewModel.ProfileSection));
            Assert.Null(vm.Username);

            vm.ShowSection(SettingsViewModel.ProfileSection);
            Assert.True(vm.IsSectionLoaded(SettingsViewModel.ProfileSection));
            Assert.Equal(GlobalConfig.currentUser!.Username, vm.Username);
        }
    }

    [AvaloniaFact]
    public void The_profile_footer_shows_only_while_something_is_unsaved_and_leaving_asks()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = new SettingsViewModel();
            vm.ShowSection(SettingsViewModel.ProfileSection);
            Assert.False(vm.ShowsFooter);
            var left = false;
            Assert.True(vm.TryLeave(() => left = true));

            var email = vm.Email;
            vm.Email = "someone@example.com";
            vm.Phone = "555 0148";
            Assert.True(vm.ShowsFooter);
            Assert.Equal("Unsaved · 2 changes: Email, Phone", vm.FooterText);
            Assert.Equal("Save", vm.FooterSaveText);
            Assert.False(vm.TryLeave(() => left = true));   // asks first
            Assert.False(left);

            vm.DiscardSectionCommand.Execute(null);
            Assert.Equal(email, vm.Email);
            Assert.False(vm.ShowsFooter);

            vm.Office = "Room 2";
            vm.SaveSectionCommand.Execute(null);
            Assert.Null(vm.ProfileMessage);
            Assert.False(vm.IsProfileDirty);
            Assert.Equal("Room 2", UserManager.GetUser(GlobalConfig.currentUser!.UserId)!.OfficeNumber);
        }
    }

    [AvaloniaFact]
    public void Password_rules_tick_while_you_type()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = new SettingsViewModel();
            vm.ShowSection(SettingsViewModel.PasswordSection);
            Assert.False(vm.ShowsFooter);

            vm.NewPassword = "abc";
            Assert.True(vm.ShowsFooter);
            Assert.False(vm.NewPasswordLongEnough);
            Assert.Equal("Fill all three boxes to change your password.", vm.FooterText);

            vm.NewPassword = " abcdef";
            Assert.True(vm.NewPasswordLongEnough);
            Assert.False(vm.NewPasswordTrimmed);

            vm.CurrentPassword = "abcdef1";
            vm.NewPassword = "abcdef1";
            Assert.False(vm.NewDiffersFromCurrent);

            vm.NewPassword = "abcdef2";
            vm.ConfirmPassword = "abc";
            Assert.Equal("Does not match the new password yet.", vm.ConfirmMismatchText);
            Assert.False(vm.CanChangePassword);
            vm.ConfirmPassword = "abcdef2";
            Assert.Null(vm.ConfirmMismatchText);
            Assert.True(vm.PasswordsMatch);
            Assert.True(vm.CanChangePassword);
            Assert.Equal("Change Password", vm.FooterSaveText);

            vm.ShowPasswords = true;
            Assert.Equal('\0', vm.PasswordMask);

            vm.DiscardSectionCommand.Execute(null);
            Assert.False(vm.IsPasswordDirty);
        }
    }

    [AvaloniaFact]
    public void A_forced_password_change_opens_on_password_with_a_banner()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            GlobalConfig.currentUser!.PasswordResetRequired = true;
            try
            {
                var vm = new SettingsViewModel();
                Assert.True(vm.IsPasswordShown);
                Assert.NotNull(vm.PasswordRequiredNotice);
                vm.ShowSection(SettingsViewModel.AboutSection);
                vm.GoToPasswordCommand.Execute(null);
                Assert.True(vm.IsPasswordShown);
            }
            finally
            {
                GlobalConfig.currentUser!.PasswordResetRequired = false;
            }
        }
    }

    [AvaloniaFact]
    public void The_start_page_choice_is_kept_and_used_at_sign_in()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = new SettingsViewModel();
            vm.ShowSection(SettingsViewModel.StartSection);
            Assert.True(vm.IsStartDashboard);

            vm.SetStartPageCommand.Execute(StartPageState.Boards);
            Assert.True(vm.IsStartBoards);
            Assert.Equal(StartPageState.Boards, StartPageStore.Default.StartOn(GlobalConfig.currentUser!.UserId));

            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            Assert.Equal(ApplicationPageNames.Boards, home.CurrentPageName);

            vm.SetStartPageCommand.Execute(StartPageState.Dashboard);
            Assert.Equal(StartPageState.Dashboard, StartPageStore.Default.StartOn(GlobalConfig.currentUser!.UserId));
        }
    }

    [AvaloniaFact]
    public void Notification_kinds_can_be_left_out_of_the_bell()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = new SettingsViewModel();
            vm.ShowSection(SettingsViewModel.NotificationsSection);
            Assert.Equal(Enum.GetValues<NotificationKind>().Length, vm.NotificationKindChoices.Count);
            var qc = vm.NotificationKindChoices.Single(c => c.Kind == NotificationKind.QcOutOfLimit);
            Assert.True(qc.InBell);

            qc.InBell = false;
            Assert.Contains(nameof(NotificationKind.QcOutOfLimit), vm.HiddenFromBell);
            qc.InBell = true;
            Assert.Empty(vm.HiddenFromBell);
        }
    }

    [Fact]
    public void Keep_leaves_out_the_kinds_chosen()
    {
        NotificationItem Item(NotificationKind kind) => new(kind, kind.ToString(), "t", "d", "s", false, DateTime.Today, null);
        var items = new[] { Item(NotificationKind.QcOutOfLimit), Item(NotificationKind.Task) };
        Assert.Same(items, NotificationKinds.Keep(items, []));
        Assert.Equal([NotificationKind.Task], NotificationKinds.Keep(items, ["QcOutOfLimit"]).Select(i => i.Kind));

        var stored = new List<string>();
        NotificationKinds.Set(stored, NotificationKind.Task, shown: false);
        NotificationKinds.Set(stored, NotificationKind.Task, shown: false);
        Assert.Equal(["Task"], stored);
        NotificationKinds.Set(stored, NotificationKind.Task, shown: true);
        Assert.Empty(stored);
    }

    [Fact]
    public void Contrast_labels_name_the_wcag_level()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal("AAA 7.1:1", ColourSwatch.ContrastLabel(7.1));
            Assert.Equal("AA 4.6:1", ColourSwatch.ContrastLabel(4.6));
            Assert.Equal("Low 3.0:1", ColourSwatch.ContrastLabel(3));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void Ctrl_comma_opens_settings()
    {
        Assert.Equal(new KeyGesture(Key.OemComma, KeyModifiers.Control), KeyboardShortcuts.Parse("Ctrl+,"));
        Assert.True(KeyMap.OpenSettings.Matches(Key.OemComma, KeyModifiers.Control));
    }

    [Fact]
    public void The_cache_size_says_how_old_it_is() =>
        Assert.EndsWith("· measured just now", SettingsViewModel.WithAge("4.2 GB", DateTime.Now));
}
