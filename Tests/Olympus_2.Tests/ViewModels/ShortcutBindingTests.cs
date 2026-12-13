using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Settings › Keyboard shortcuts (SET.14): only the shell's own keys may change, a key another shortcut uses is refused with its
/// name, the new key works in the shell's match at once, and Reset to Default and Undo put the key back.
/// </summary>
public sealed class ShortcutBindingTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), "olympus-keys-" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose()
    {
        ShortcutBindings.Apply(null);
        if (File.Exists(_file)) File.Delete(_file);
    }

    [Fact]
    public void Only_the_shells_keys_may_change_and_a_used_key_is_refused_with_its_name()
    {
        Assert.Contains(KeyMap.Search, ShortcutBindings.Rebindable);
        Assert.DoesNotContain(KeyMap.Exit, ShortcutBindings.Rebindable);
        Assert.DoesNotContain(KeyMap.DialogSave, ShortcutBindings.Rebindable);

        Assert.Null(ShortcutBindings.Problem(KeyMap.Search, "Ctrl+Shift+J"));
        Assert.StartsWith("Already used: Sign out", ShortcutBindings.Problem(KeyMap.Search, "Ctrl+Shift+Q"));
        Assert.NotNull(ShortcutBindings.Problem(KeyMap.Search, "J"));
        Assert.NotNull(ShortcutBindings.Problem(KeyMap.Search, "nonsense key"));
        Assert.NotNull(ShortcutBindings.Problem(KeyMap.DialogSave, "Ctrl+Shift+J"));
    }

    [Fact]
    public void A_new_key_is_matched_at_once_and_the_old_one_no_longer_is()
    {
        ShortcutBindings.Apply(new Dictionary<string, string> { [KeyMap.Search.Id] = "Ctrl+Shift+J", ["Unknown|Shortcut"] = "Ctrl+Shift+U" });
        Assert.True(KeyMap.Search.Matches(Key.J, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.False(KeyMap.Search.Matches(Key.K, KeyModifiers.Control));
        Assert.Equal("Ctrl+Shift+J", KeyMap.Search.KeyText);
        Assert.Single(ShortcutBindings.Current);

        ShortcutBindings.Apply(null);
        Assert.True(KeyMap.Search.Matches(Key.K, KeyModifiers.Control));
    }

    [Fact]
    public void The_capture_box_writes_key_text_and_leaves_plain_typing_alone()
    {
        Assert.Equal("Ctrl+Shift+J", KeyCapture.Text(Key.J, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Equal("F6", KeyCapture.Text(Key.F6, KeyModifiers.None));
        Assert.Equal("Ctrl+/", KeyCapture.Text(Key.OemQuestion, KeyModifiers.Control));
        Assert.Null(KeyCapture.Text(Key.J, KeyModifiers.None));
        Assert.Null(KeyCapture.Text(Key.LeftCtrl, KeyModifiers.Control));
    }

    [AvaloniaFact]
    public void Settings_saves_the_key_per_account_and_reset_puts_it_back()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var store = new ShortcutBindingStore(() => _file);
            var vm = SettingsIdeasTests.Settings();
            vm.ShortcutStore = store;
            vm.ShowSection(SettingsViewModel.ShortcutsSection);
            var row = vm.ShortcutRows.Single(r => r.Shortcut.Id == KeyMap.Search.Id);

            row.Draft = "Ctrl+Shift+Q";
            Assert.True(row.HasProblem);
            Assert.False(row.CanUse);

            row.Draft = "Ctrl+Shift+J";
            Assert.True(row.CanUse);
            row.UseCommand.Execute(null);
            Assert.Equal("Ctrl+Shift+J", row.CurrentKey);
            Assert.True(row.IsChanged);
            Assert.Equal("Ctrl+Shift+J", store.Load(GlobalConfig.currentUser!.UserId!.Value).Keys[KeyMap.Search.Id]);

            row.ResetToDefaultCommand.Execute(null);
            Assert.Equal("Ctrl+K", row.CurrentKey);
            Assert.Empty(store.Load(GlobalConfig.currentUser!.UserId!.Value).Keys);
        }
    }
}
