using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Settings › Password › Unlock PIN (SET.06): the PIN is kept as a salted PBKDF2-SHA512 hash per account on this computer, only the
/// idle lock takes it, three wrong PINs ask for the password, and the PIN never unlocks another account with the same ID.
/// </summary>
public sealed class UnlockPinTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-pin-" + Guid.NewGuid().ToString("N"));
    private readonly UnlockPinStore _store;

    public UnlockPinTests() => _store = new UnlockPinStore(() => Path.Combine(_folder, UnlockPinStore.FileName));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }

    [Theory]
    [InlineData("12", false)]
    [InlineData("12a4", false)]
    [InlineData("1111", false)]
    [InlineData("123456789", false)]
    [InlineData("2580", true)]
    [InlineData("13572468", true)]
    public void A_pin_is_four_to_eight_digits_and_not_one_digit_repeated(string pin, bool allowed) =>
        Assert.Equal(allowed, UnlockPinStore.Problem(pin) is null);

    [Fact]
    public void The_pin_is_stored_as_a_salted_hash_and_checked_per_account()
    {
        Assert.False(_store.HasPin(7, "dana"));
        Assert.True(_store.SetPin(7, "dana", "2580"));
        var text = File.ReadAllText(Path.Combine(_folder, UnlockPinStore.FileName));
        Assert.DoesNotContain("2580", text);

        Assert.True(_store.HasPin(7, "dana"));
        Assert.True(_store.Check(7, "dana", "2580"));
        Assert.False(_store.Check(7, "dana", "2581"));
        // another account that later has the same ID
        Assert.False(_store.HasPin(7, "pat"));
        Assert.False(_store.Check(7, "pat", "2580"));
        Assert.False(_store.Check(8, "dana", "2580"));

        // the same PIN for another account gets its own salt
        Assert.True(_store.SetPin(8, "pat", "2580"));
        Assert.NotEqual(_store.Load(7).Salt, _store.Load(8).Salt);
        Assert.NotEqual(_store.Load(7).Hash, _store.Load(8).Hash);

        Assert.True(_store.Clear(7));
        Assert.False(_store.HasPin(7, "dana"));
        Assert.True(_store.HasPin(8, "pat"));
    }

    [AvaloniaFact]
    public void The_idle_lock_takes_the_pin_and_asks_for_the_password_after_three_wrong_ones()
    {
        var user = new User { UserId = 3, Username = "dana", FirstName = "Dana" };
        Assert.True(_store.SetPin(3, "dana", "2580"));
        var time = new ManualTime();
        var idle = new IdleLock(time, () => true, () => false, 1);
        var vm = new IdleLockViewModel(idle, () => user, () => { }, checkPassword: (_, p) => p == "secret", pins: _store, mayContinue: _ => true);

        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(idle.Check());
        Assert.True(vm.UsesPin);
        Assert.Equal("PIN", vm.EntryLabel);

        vm.Password = "2580";
        vm.UnlockCommand.Execute(null);
        Assert.False(vm.IsLocked);

        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(idle.Check());
        for (var i = 0; i < IdleLockViewModel.MaxPinAttempts; i++)
        {
            vm.Password = "9999";
            vm.UnlockCommand.Execute(null);
        }
        Assert.True(vm.IsLocked);
        Assert.False(vm.UsesPin);
        Assert.Equal("Password", vm.EntryLabel);
        Assert.False(vm.CanSwitchEntry);

        // the right PIN no longer works in this lock: the box takes the password
        vm.Password = "2580";
        vm.UnlockCommand.Execute(null);
        Assert.True(vm.IsLocked);
        vm.Password = "secret";
        vm.UnlockCommand.Execute(null);
        Assert.False(vm.IsLocked);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(null)]
    public void The_right_pin_of_an_account_that_may_not_sign_in_never_lifts_the_lock(bool? mayContinue)
    {
        User? user = new User { UserId = 3, Username = "dana", FirstName = "Dana" };
        Assert.True(_store.SetPin(3, "dana", "2580"));
        var idle = new IdleLock(new ManualTime(), () => true, () => false, 1);
        var ended = 0;
        var vm = new IdleLockViewModel(idle, () => user, () => { }, checkPassword: (_, _) => false, pins: _store, mayContinue: _ => mayContinue)
        {
            EndAccount = () => ended++
        };
        Assert.True(idle.LockNow());
        vm.Password = "2580";
        vm.UnlockCommand.Execute(null);
        Assert.True(vm.IsLocked);
        Assert.True(vm.HasMessage);
        Assert.Equal(mayContinue is null ? 0 : 1, ended);   // an account that can't be read keeps the lock, and nobody is signed out
        vm.EndAccount = () => user = null;
        vm.Password = "2580";
        vm.UnlockCommand.Execute(null);
        Assert.Equal(mayContinue is null, vm.IsLocked);   // signed out: nothing left to lock
    }

    [AvaloniaFact]
    public void Use_password_instead_switches_the_box_and_an_account_without_a_pin_sees_the_password()
    {
        var user = new User { UserId = 4, Username = "pat" };
        var time = new ManualTime();
        var idle = new IdleLock(time, () => true, () => false, 1);
        var vm = new IdleLockViewModel(idle, () => user, () => { }, checkPassword: (_, p) => p == "secret", pins: _store);
        time.Advance(TimeSpan.FromMinutes(1));
        idle.Check();
        Assert.False(vm.UsesPin);
        Assert.False(vm.CanSwitchEntry);
        vm.SignOutInsteadCommand.Execute(null);

        Assert.True(_store.SetPin(4, "pat", "2580"));
        var idle2 = new IdleLock(time, () => true, () => false, 1);
        var vm2 = new IdleLockViewModel(idle2, () => user, () => { }, checkPassword: (_, p) => p == "secret", pins: _store);
        time.Advance(TimeSpan.FromMinutes(1));
        idle2.Check();
        Assert.True(vm2.UsesPin);
        vm2.SwitchEntryCommand.Execute(null);
        Assert.False(vm2.UsesPin);
        Assert.Equal("Use PIN", vm2.SwitchEntryText);
        vm2.Password = "secret";
        vm2.UnlockCommand.Execute(null);
        Assert.False(vm2.IsLocked);
    }
}
