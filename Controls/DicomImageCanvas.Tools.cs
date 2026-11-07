using Avalonia;
using Avalonia.Input;

using PixelPoint = Olympus_2.Models.Imaging.PixelPoint;

namespace Olympus_2.Controls;

// Measurement tools (left button) for the DICOM image canvas.
public partial class DicomImageCanvas
{
    private partial bool OnToolPressed(PointerPressedEventArgs e, Point at) => false;

    private partial void OnToolMoved(PointerEventArgs e, Point at)
    {
    }

    private partial void OnToolReleased(PointerReleasedEventArgs e, Point at)
    {
    }
}
