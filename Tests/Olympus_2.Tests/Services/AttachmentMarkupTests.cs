using System.Linq;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using SkiaSharp;
using Xunit;

namespace Olympus_2.Tests.Services;

public class AttachmentMarkupTests
{
    private static byte[] Picture()
    {
        using var bmp = new SKBitmap(40, 40);
        bmp.Erase(SKColors.White);
        using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public void The_marked_copy_gets_a_new_name_linked_to_the_original_and_never_collides()
    {
        Assert.Equal("Plate-marked.png", AttachmentMarkup.NameFor("Plate.jpg", []));
        Assert.Equal("Plate-marked (2).png", AttachmentMarkup.NameFor("Plate.jpg", ["plate-marked.png"]));
        Assert.Equal("Plate-marked (3).png", AttachmentMarkup.NameFor("Plate.jpg", ["Plate-marked.png", "Plate-marked (2).png"]));
        Assert.True(AttachmentMarkup.CanMark("a.JPG"));
        Assert.False(AttachmentMarkup.CanMark("a.pdf"));
    }

    [Fact]
    public void Rendering_marks_returns_a_new_picture_and_leaves_the_original_bytes_alone()
    {
        var original = Picture();
        var copy = original.ToArray();
        var marked = AttachmentMarkup.Render(original, new MarkupMarks([new MarkupEllipse(0.2, 0.2, 0.5, 0.5)], [], []));
        Assert.Equal(copy, original);
        Assert.NotEqual(original, marked);
        Assert.NotNull(SKBitmap.Decode(marked));
    }
}
