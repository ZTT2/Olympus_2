using Olympus_2.Data;

namespace Olympus_2.Tests.Services;

/// <summary>The practice list (Q86): the first practice keeps its folder, later ones get their own, and nothing here deletes data.</summary>
public sealed class PracticeStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-practices-" + Guid.NewGuid().ToString("N"));
    private readonly string _first;
    private readonly PracticeStore _store;

    public PracticeStoreTests()
    {
        _first = Path.Combine(_root, "Olympus2");
        _store = new PracticeStore(_root, _first);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private string ListFile => Path.Combine(_root, PracticeStore.FileName);

    [Fact]
    public void An_installation_with_one_practice_has_no_list_file_and_keeps_its_folder()
    {
        var list = _store.Read();

        Assert.Equal(PracticeStore.FirstId, list.OpenId);
        Assert.Single(list.Practices);
        Assert.False(list.HasSeveral);
        Assert.Equal(_first, _store.FolderOf(PracticeStore.FirstId));
        Assert.True(_store.Exists(PracticeStore.FirstId));
        Assert.False(Directory.Exists(_root));   // reading writes nothing
    }

    [Fact]
    public void A_second_practice_gets_its_own_folder_and_the_first_is_not_touched()
    {
        Directory.CreateDirectory(_first);
        File.WriteAllText(Path.Combine(_first, "Olympus2_Test.db"), "live data");

        var added = _store.Add("  North   Physics ");

        Assert.Equal("North Physics", added.Name);
        Assert.Equal(Path.Combine(_root, "Practices", added.Id), _store.FolderOf(added.Id));
        Assert.True(_store.Exists(added.Id));
        var list = _store.Read();
        Assert.True(list.HasSeveral);
        Assert.Equal(PracticeStore.FirstId, list.OpenId);   // adding does not switch
        Assert.Equal(["Olympus2_Test.db"], Directory.GetFileSystemEntries(_first).Select(f => Path.GetFileName(f)));
        Assert.Equal("live data", File.ReadAllText(Path.Combine(_first, "Olympus2_Test.db")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("north physics")]
    public void A_blank_or_used_name_is_refused(string name)
    {
        _store.Add("North Physics");
        Assert.Throws<ArgumentException>(() => _store.Add(name));
        Assert.Equal(2, _store.Read().Practices.Count);
    }

    [Fact]
    public void Removing_keeps_the_data_and_put_back_finds_it()
    {
        var added = _store.Add("North Physics");
        var data = Path.Combine(_store.FolderOf(added.Id), "Olympus2_Test.db");
        File.WriteAllText(data, "records");

        _store.Remove(added.Id);

        Assert.False(_store.Read().HasSeveral);
        Assert.Equal("records", File.ReadAllText(data));
        Assert.Equal(added, Assert.Single(_store.Found()));

        _store.PutBack(added.Id);
        Assert.Equal(added, _store.Read().Practices[1]);
        Assert.Empty(_store.Found());
    }

    [Fact]
    public void The_first_practice_stays_and_after_the_open_one_is_removed_the_first_opens()
    {
        var added = _store.Add("North Physics");
        _store.SetOpen(added.Id);

        Assert.Throws<InvalidOperationException>(() => _store.Remove(PracticeStore.FirstId));
        Assert.Equal(added.Id, _store.Read().OpenId);
        _store.Remove(added.Id);
        Assert.Equal(PracticeStore.FirstId, _store.Read().OpenId);
        Assert.Equal(added, Assert.Single(_store.Found()));
    }

    [Fact]
    public void Only_a_listed_practice_with_its_folder_can_be_opened()
    {
        var added = _store.Add("North Physics");
        Directory.Delete(_store.FolderOf(added.Id), recursive: true);

        Assert.Throws<InvalidOperationException>(() => _store.SetOpen(added.Id));
        Assert.Throws<InvalidOperationException>(() => _store.SetOpen("0123456789abcdef"));
        Assert.Equal(PracticeStore.FirstId, _store.Read().OpenId);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("..\\\\Olympus2")]
    [InlineData("C:/Windows")]
    [InlineData("ABCDEF0123456789")]
    public void An_edited_file_can_not_point_at_another_folder(string id)
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(ListFile, $$"""{"Open":"{{id}}","Practices":[{"Id":"{{id}}","Name":"X"}]}""");

        var list = _store.Read();

        Assert.Equal(PracticeStore.FirstId, list.OpenId);
        Assert.Equal(PracticeStore.FirstId, Assert.Single(list.Practices).Id);
        Assert.Throws<ArgumentException>(() => _store.FolderOf(id));
    }

    [Theory]
    [InlineData("{ half a fi")]
    [InlineData("null")]
    [InlineData("""{"Open":null,"Practices":[null]}""")]
    [InlineData("")]
    [InlineData("""{"Open":"0123456789abcdef","Practices":[{"Id":"first","Name":"A"}]}""")]
    public void A_damaged_list_opens_nothing_and_names_the_practices_that_are_here(string text)
    {
        Directory.CreateDirectory(_first);
        var added = _store.Add("North Physics");
        _store.SetOpen(added.Id);
        File.WriteAllText(ListFile, text);
        File.WriteAllText(ListFile + ".bak", text);

        var start = _store.ReadAtStart();

        Assert.NotNull(start.Problem);
        Assert.Equal([PracticeStore.FirstId, added.Id], start.Choices.Select(p => p.Id));
        Assert.Throws<InvalidOperationException>(() => _store.Rename(PracticeStore.FirstId, "A"));   // a change would lose the others
        Assert.Throws<InvalidOperationException>(() => _store.SetOpen(PracticeStore.FirstId));
        Assert.Equal(text, File.ReadAllText(ListFile));

        _store.Choose(start, added.Id);
        Assert.Null(_store.ReadAtStart().Problem);
        Assert.Equal(added.Id, _store.ReadAtStart().List.OpenId);
        Assert.Equal(2, _store.Read().Practices.Count);
        Assert.Equal(text, File.ReadAllText(ListFile + ".damaged"));
    }

    [Fact]
    public void A_damaged_list_with_a_good_copy_still_asks_and_keeps_the_names()
    {
        Directory.CreateDirectory(_first);
        _store.Rename(PracticeStore.FirstId, "South Physics");
        var added = _store.Add("North Physics");
        File.WriteAllText(ListFile, "{ half a fi");
        var start = _store.ReadAtStart();
        Assert.NotNull(start.Problem);
        Assert.Equal(["South Physics", "North Physics"], start.Choices.Select(p => p.Name));
        Assert.Throws<InvalidOperationException>(() => _store.Choose(start, "0123456789abcdef"));
        Assert.NotNull(_store.Read());
        Assert.Contains(added.Id, start.Listed.Select(p => p.Id));
    }

    [Fact]
    public void A_lost_list_with_practice_folders_asks_and_without_them_is_one_practice()
    {
        Directory.CreateDirectory(_first);
        Assert.Null(_store.ReadAtStart().Problem);
        var added = _store.Add("North Physics");
        File.Delete(ListFile);
        Assert.Null(_store.ReadAtStart().Problem);   // the copy is complete
        Assert.True(_store.ReadAtStart().List.HasSeveral);
        File.Delete(ListFile + ".bak");
        var start = _store.ReadAtStart();
        Assert.NotNull(start.Problem);
        Assert.Contains(added, start.Choices);
    }

    [Fact]
    public void An_open_practice_without_its_folder_is_not_made_again_and_not_replaced()
    {
        Directory.CreateDirectory(_first);
        var added = _store.Add("North Physics");
        _store.SetOpen(added.Id);
        Directory.Delete(_store.FolderOf(added.Id), recursive: true);
        var start = _store.ReadAtStart();
        Assert.Contains("North Physics", start.Problem);
        Assert.Equal(PracticeStore.FirstId, Assert.Single(start.Choices).Id);
        _store.Choose(start, PracticeStore.FirstId);
        Assert.Equal(2, _store.Read().Practices.Count);   // it stays on the list: its drive can come back

        // The first practice too: this computer was used before, so its folder is not made again.
        Directory.Delete(_first, recursive: true);
        var back = _store.Add("West Physics");
        start = _store.ReadAtStart();
        Assert.NotNull(start.Problem);
        Assert.Equal(back, Assert.Single(start.Choices));
    }
}
