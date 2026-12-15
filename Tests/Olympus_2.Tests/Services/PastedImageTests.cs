using System;
using System.IO;
using Olympus_2.Services;
using Xunit;

namespace Olympus_2.Tests.Services;

public class PastedImageTests
{
    [Fact]
    public void A_pasted_image_gets_a_dated_png_name_and_a_temporary_file_with_its_bytes()
    {
        var name = PastedImage.NameFor(new DateTime(2026, 12, 15, 14, 5, 33));
        Assert.Equal("Pasted image 2026-12-15 14.05.33.png", name);
        var path = new PastedImage(name, new byte[] { 137, 80, 78, 71 }).WriteTemporaryFile();
        try
        {
            Assert.Equal(name, Path.GetFileName(path));
            Assert.Equal(new byte[] { 137, 80, 78, 71 }, File.ReadAllBytes(path));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void A_hostile_name_stays_in_the_temporary_folder()
    {
        var path = new PastedImage("..\\..\\x.png", new byte[] { 1 }).WriteTemporaryFile();
        try { Assert.Equal("x.png", Path.GetFileName(path)); }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }
}
