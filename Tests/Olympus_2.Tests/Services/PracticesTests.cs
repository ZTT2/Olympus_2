using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>Which practice a process opens, who may change the list, and one Olympus at a time (Q86).</summary>
public sealed class PracticesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-practices-" + Guid.NewGuid().ToString("N"));
    private readonly PracticeStore _store;
    private readonly IDisposable _scope;

    public PracticesTests()
    {
        Directory.CreateDirectory(_root);
        _store = new PracticeStore(_root, First);
        _scope = Practices.UseForTests(_store);
    }

    private string First => Path.Combine(_root, "Olympus2");

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _scope.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private const string Hash = "a password hash";

    private static void SignIn(int level) => GlobalConfig.currentUser = new User { UserId = 1, Username = "x", AccessLevel = level };

    [Fact]
    public void One_practice_changes_no_path_at_start()
    {
        Practices.OpenAtStart(_root, First, _ => Assert.Fail("The first practice keeps the shipped folder."));
        Assert.Equal(PracticeStore.FirstId, Practices.Open.Id);
        Assert.Null(Practices.Question);
    }

    [Fact]
    public void A_fixed_data_folder_has_no_practices()
    {
        Practices.OpenAtStart(null, First, _ => Assert.Fail("A fixed folder is never changed."));
        Assert.False(Practices.IsAvailable);
        SignIn(0);
        Assert.Throws<InvalidOperationException>(() => Practices.Add("North", Hash));
    }

    [Fact]
    public void The_chosen_practice_opens_in_its_own_folder()
    {
        var added = _store.Add("North");
        _store.SetOpen(added.Id);
        string? opened = null;
        Practices.OpenAtStart(_root, First, f => opened = f);
        Assert.Equal(_store.FolderOf(added.Id), opened);
        Assert.Equal(added, Practices.Open);
    }

    [Fact]
    public void A_practice_whose_folder_is_gone_never_opens_as_an_empty_one()
    {
        var added = _store.Add("North");
        _store.SetOpen(added.Id);
        Directory.CreateDirectory(First);
        Directory.Delete(_store.FolderOf(added.Id), recursive: true);
        Practices.OpenAtStart(_root, First, _ => Assert.Fail("It must not be made again."));
        Assert.Contains("North", Practices.Question!.Problem);
        Assert.False(Directory.Exists(_store.FolderOf(added.Id)));
        Assert.Equal(added.Id, _store.Read().OpenId);   // nobody chose yet

        Practices.Choose(PracticeStore.FirstId);
        Practices.OpenAtStart(_root, First, _ => Assert.Fail("The first practice keeps the shipped folder."));
        Assert.Null(Practices.Question);
    }

    [Fact]
    public void The_question_at_start_stores_the_answer_and_starts_again()
    {
        Directory.CreateDirectory(First);
        var added = _store.Add("North");
        File.WriteAllText(Path.Combine(_store.FolderOf(added.Id), Path.GetFileName(GlobalConfig.currentDBPath)), "x");
        File.WriteAllText(Path.Combine(_root, PracticeStore.FileName), "damaged");
        Practices.OpenAtStart(_root, First, _ => Assert.Fail("Nothing opens before the answer."));
        var steps = new List<string>();
        var vm = new PracticeQuestionViewModel(() => steps.Add("close")) { StartAgain = () => steps.Add("again") };
        Assert.Equal(["Practice 1", "North"], vm.Choices.Select(c => c.Name));
        Assert.Null(vm.Choices[0].LastUsed);
        Assert.NotNull(vm.Choices[1].LastUsed);
        vm.OpenCommand.Execute(vm.Choices[1]);
        Assert.Equal(["again", "close"], steps);
        Assert.Equal(added.Id, _store.ReadAtStart().List.OpenId);
    }

    [Fact]
    public void Only_an_administrator_changes_the_list()
    {
        SignIn(0);
        var added = Practices.Add("North", Hash);
        foreach (var level in new[] { 1, 2 })
        {
            SignIn(level);
            Assert.ThrowsAny<Exception>(() => Practices.Add("South", Hash));
            Assert.ThrowsAny<Exception>(() => Practices.Rename(added.Id, "South"));
            Assert.ThrowsAny<Exception>(() => Practices.Remove(added.Id));
            Assert.ThrowsAny<Exception>(() => Practices.PutBack(added.Id));
        }
        Assert.Equal(["Practice 1", "North"], Practices.All.Select(p => p.Name));
    }

    [Fact]
    public void An_administrator_changes_only_the_open_practice_and_only_the_first_adds()
    {
        SignIn(0);
        var north = Practices.Add("North", Hash);
        Assert.Throws<UnauthorizedAccessException>(() => Practices.Rename(north.Id, "Mine"));
        Assert.Throws<UnauthorizedAccessException>(() => Practices.Remove(north.Id));
        Practices.Rename(PracticeStore.FirstId, "South");

        using var inNorth = Practices.UseForTests(_store, _store.Read() with { OpenId = north.Id });
        _store.SetOpen(north.Id);
        Assert.Throws<UnauthorizedAccessException>(() => Practices.Add("West", Hash));
        Assert.Throws<UnauthorizedAccessException>(() => Practices.Rename(PracticeStore.FirstId, "Mine"));
        Assert.Throws<UnauthorizedAccessException>(() => Practices.PutBack(north.Id));
        Practices.Rename(north.Id, "North Physics");
        Practices.Remove(north.Id);
        Assert.Equal(PracticeStore.FirstId, _store.Read().OpenId);
        Assert.Equal(["South"], _store.Read().Practices.Select(p => p.Name));
    }

    [Fact]
    public void A_new_practice_waits_with_the_password_of_its_administrator_and_never_with_the_shipped_one()
    {
        SignIn(0);
        var secrets = new InMemorySecrets();
        using var scope = Practices.UseForTests(_store, secretsFor: _ => secrets);
        Assert.NotNull(Practices.AdministratorPasswordProblem("Admin"));
        Assert.NotNull(Practices.AdministratorPasswordProblem("abc"));
        var north = Practices.Add("North", Olympus.Sync.Contracts.PasswordHasher.Hash("north horse"));
        Assert.Null(Practices.NewAdministratorPasswordHash());   // not for the first practice

        using var inNorth = Practices.UseForTests(_store, _store.Read() with { OpenId = north.Id }, _ => secrets);
        GlobalConfig.currentUser = null;
        using var db = Olympus_2.Tests.Infrastructure.TestDatabase.Create();
        Db.Execute("DELETE FROM Users");
        DatabaseSchema.EnsureCreated(false, Practices.NewAdministratorPasswordHash());
        Assert.Equal(SignInResult.Failed, UserAuthentication.SignIn("Admin", "Admin", out _));
        Assert.Equal(SignInResult.Succeeded, UserAuthentication.SignIn("Admin", "north horse", out _));
        Practices.ForgetNewAdministratorPassword();
        Assert.Null(Practices.NewAdministratorPasswordHash());
    }

    [Fact]
    public void A_prepared_switch_changes_the_next_start_and_not_this_process()
    {
        SignIn(0);
        var added = Practices.Add("North", Hash);
        Practices.PrepareSwitch(added.Id);
        Practices.Rename(PracticeStore.FirstId, "South");   // reads the list again
        Assert.Equal(PracticeStore.FirstId, Practices.Open.Id);
        Assert.Equal(added.Id, _store.Read().OpenId);
    }

    [Fact]
    public void The_data_folder_can_not_change_once_a_database_is_open()
    {
        var before = GlobalConfig.appFolder;
        Assert.NotNull(GlobalConfig.databaseKey);
        Assert.Throws<InvalidOperationException>(() => GlobalConfig.OpenDataFolder(_root));
        Assert.Equal(before, GlobalConfig.appFolder);
    }

    // ------------------------------------------------------------- one Olympus at a time

    [Fact]
    public void A_second_start_passes_its_request_on_and_ends()
    {
        using var running = AppInstance.TryTake(_root, TimeSpan.Zero)!;
        running.Listen();
        using var taken = new ManualResetEventSlim();
        AppRequest? got = null;
        running.Handle(r => { got = r; taken.Set(); });

        var second = AppStart.TakeInstance(_root, new AppRequest(AppRequestKind.NewFollowUp), () => false, TimeSpan.FromSeconds(10), TimeSpan.Zero, out var goOn);

        Assert.Null(second);
        Assert.False(goOn);
        Assert.True(taken.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal(AppRequestKind.NewFollowUp, got!.Kind);
    }

    [Fact]
    public async Task A_start_waits_for_a_closing_Olympus_and_then_takes_its_place()
    {
        var running = AppInstance.TryTake(_root, TimeSpan.Zero)!;
        running.Listen();
        running.Handle(_ => Assert.Fail("A closing Olympus takes no request."));
        running.BeginClosing();
        var ends = Task.Run(async () => { await Task.Delay(600, TestContext.Current.CancellationToken); running.Dispose(); }, TestContext.Current.CancellationToken);

        using var next = AppStart.TakeInstance(_root, AppRequest.Show, () => true, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20), out var goOn);

        Assert.True(goOn);
        Assert.NotNull(next);
        await ends;
    }

    [Fact]
    public void An_Olympus_that_does_not_answer_holds_up_one_practice_only_for_a_moment()
    {
        using var hung = AppInstance.TryTake(_root, TimeSpan.Zero)!;   // no Listen: it never answers
        var second = AppStart.TakeInstance(_root, AppRequest.Show, () => false, TimeSpan.FromMilliseconds(300), TimeSpan.FromMinutes(1), out var goOn);
        Assert.Null(second);
        Assert.True(goOn);   // as Olympus always started
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_a_lock_several_practices_do_not_start_and_say_why(bool several)
    {
        // A file in the place of the folder: the lock can't be made.
        var blocked = Path.Combine(_root, "blocked");
        File.WriteAllText(blocked, "");
        var told = new List<string>();
        var tell = AppStart.Tell;
        AppStart.Tell = told.Add;
        try
        {
            Assert.Null(AppStart.TakeInstance(blocked, AppRequest.Show, () => several, TimeSpan.Zero, TimeSpan.Zero, out var goOn));
            Assert.Equal(!several, goOn);
            Assert.Equal(several ? 1 : 0, told.Count(t => t.Contains(blocked, StringComparison.Ordinal)));
        }
        finally
        {
            AppStart.Tell = tell;
        }
    }

    [Theory]
    [InlineData("--new-follow-up", AppRequestKind.NewFollowUp, null)]
    [InlineData("--open-unit 3f2a-01", AppRequestKind.OpenUnit, "3f2a-01")]
    [InlineData("--show", AppRequestKind.Show, null)]
    public void Known_requests_are_read_back(string line, AppRequestKind kind, string? value)
    {
        Assert.Equal(new AppRequest(kind, value), AppRequest.Parse(line));
        Assert.Equal(line, AppRequest.Parse(line)!.ToLine());
    }

    [Theory]
    [InlineData("--open-unit")]
    [InlineData("--open-unit ../x")]
    [InlineData("--open-unit a b")]
    [InlineData("--delete everything")]
    [InlineData("")]
    public void Anything_else_is_not_a_request(string line) => Assert.Null(AppRequest.Parse(line));
}
