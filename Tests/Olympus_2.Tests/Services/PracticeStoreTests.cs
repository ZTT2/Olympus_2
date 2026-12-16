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
    public void Neither_the_first_nor_the_open_practice_can_be_removed()
    {
        var added = _store.Add("North Physics");
        _store.SetOpen(added.Id);

        Assert.Throws<InvalidOperationException>(() => _store.Remove(PracticeStore.FirstId));
        Assert.Throws<InvalidOperationException>(() => _store.Remove(added.Id));
        Assert.Equal(2, _store.Read().Practices.Count);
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
    public void A_damaged_list_falls_back_to_its_copy_and_then_to_the_first_practice(string text)
    {
        var added = _store.Add("North Physics");
        _store.SetOpen(added.Id);

        File.WriteAllText(ListFile, "{ half a fi");
        Assert.Equal(added.Id, _store.Read().OpenId);   // the copy

        File.WriteAllText(ListFile, text);
        File.WriteAllText(ListFile + ".bak", text);
        Assert.Equal(PracticeStore.FirstId, _store.Read().OpenId);
        Assert.Equal(added, Assert.Single(_store.Found()));   // and the practice can be put back
    }
}
