using QRCoder;

namespace Olympus_2.Services;

/// <summary>QR codes as PNG pictures (QRCoder), for an address a phone opens with its camera (the phone companion).</summary>
public static class QrCodes
{
    /// <summary>Black on white, medium error correction, 8 pixels a module with the standard quiet zone.</summary>
    public static byte[] Png(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(8);
    }
}
