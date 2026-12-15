using System;
using System.IO;
using Olympus_2.Services;
using Xunit;

namespace Olympus_2.Tests.Services;

public class DragOutFilesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-dragout-" + Guid.NewGuid().ToString("N"));
    private readonly string _before = DragOutFiles.Root;

    public DragOutFilesTests() => DragOutFiles.Root = _root;

    public void Dispose()
    {
        DragOutFiles.Root = _before;
        if (Directory.Exists(_root))
        {
            foreach (var f in Directory.GetFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public void A_copy_keeps_the_real_name_and_is_read_only()
    {
        var path = DragOutFiles.Write("Serial plate.png", new byte[] { 1, 2, 3 });
        Assert.Equal("Serial plate.png", Path.GetFileName(path));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        Assert.True(new FileInfo(path).IsReadOnly);
    }

    [Fact]
    public void A_hostile_name_cannot_leave_the_folder()
    {
        var path = DragOutFiles.Write("..\\..\\evil.exe", new byte[] { 1 });
        Assert.StartsWith(_root, path);
        Assert.Equal("evil.exe", Path.GetFileName(path));
        Assert.Equal("File", DragOutFiles.Name(""));
    }

    [Fact]
    public void Purge_removes_old_folders_only()
    {
        var old = DragOutFiles.Write("a.txt", new byte[] { 1 });
        Directory.SetCreationTimeUtc(Path.GetDirectoryName(old)!, DateTime.UtcNow.AddDays(-3));
        var fresh = DragOutFiles.Write("b.txt", new byte[] { 1 });
        DragOutFiles.Purge(TimeSpan.FromDays(1));
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
    }
}
