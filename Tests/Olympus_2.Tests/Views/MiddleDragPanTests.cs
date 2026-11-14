using Avalonia;
using Olympus_2.Controls;

namespace Olympus_2.Tests.Views;

/// <summary>Panning a zoomed page with the middle mouse button (Controls/MiddleDragPan).</summary>
public class MiddleDragPanTests
{
    private static readonly Size Extent = new(2000, 3000);
    private static readonly Size Viewport = new(800, 600);

    [Fact]
    public void The_content_follows_the_pointer()
    {
        // Dragging right and down pulls the page right and down: the offset goes left and up.
        Assert.Equal(new Vector(450, 380), MiddleDragPan.Pan(new Vector(500, 400), new Vector(50, 20), Extent, Viewport));
        Assert.Equal(new Vector(530, 410), MiddleDragPan.Pan(new Vector(500, 400), new Vector(-30, -10), Extent, Viewport));
    }

    [Fact]
    public void The_offset_stays_inside_what_can_be_scrolled()
    {
        Assert.Equal(new Vector(0, 0), MiddleDragPan.Pan(new Vector(10, 10), new Vector(500, 500), Extent, Viewport));
        Assert.Equal(new Vector(1200, 2400), MiddleDragPan.Pan(new Vector(1190, 2390), new Vector(-500, -500), Extent, Viewport));
    }

    [Fact]
    public void A_page_that_fits_its_area_does_not_move()
    {
        Assert.Equal(new Vector(0, 0), MiddleDragPan.Pan(default, new Vector(-40, 60), new Size(700, 500), Viewport));
    }
}
