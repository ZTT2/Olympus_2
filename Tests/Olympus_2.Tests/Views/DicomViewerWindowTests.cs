using Avalonia;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>Initial size of the pop-out DICOM Viewer window.</summary>
public class DicomViewerWindowTests
{
    [Fact]
    public void InitialSize_is_80_percent_of_owner_with_a_floor()
    {
        Assert.Equal((1600d, 960d), DicomViewerWindow.InitialSize(new Size(2000, 1200), new PixelSize(3840, 2160), 1));
        Assert.Equal((1000d, 700d), DicomViewerWindow.InitialSize(new Size(800, 600), null, 1));
    }

    [Fact]
    public void InitialSize_never_exceeds_the_screen_working_area()
    {
        // 1366 × 768 screen at 125 % scaling = 1092 × 614 device-independent pixels.
        var (w, h) = DicomViewerWindow.InitialSize(new Size(1300, 700), new PixelSize(1366, 768), 1.25);
        Assert.Equal(1366 / 1.25, w, 3);
        Assert.Equal(768 / 1.25, h, 3);
    }
}
