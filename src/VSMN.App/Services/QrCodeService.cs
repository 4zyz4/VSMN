using Avalonia.Media.Imaging;
using QRCoder;

namespace VSMN.App.Services;

public static class QrCodeService
{
    public static Bitmap? Create(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
            try
            {
                var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule: 8, drawQuietZones: true);
                using var stream = new MemoryStream(png);
                return new Bitmap(stream);
            }
            finally
            {
                (data as IDisposable)?.Dispose();
            }
        }
        catch
        {
            return null;
        }
    }
}
