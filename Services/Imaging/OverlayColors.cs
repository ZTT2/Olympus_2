namespace Olympus_2.Services.Imaging;

/// <summary>
/// ARGB values for the colors drawn over a DICOM image, shared by the screen canvas (<c>OverlayPalette</c>) and the PNG
/// export (<see cref="ImageRenderer"/>) so both show the same colors. No UI types, so Services can use it.
/// </summary>
public static class OverlayColors
{
    public const uint Measurement = 0xFFFFD400;
    public const uint Selection = 0xFF38BDF8;
}
