using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using ZXing;
using ZXing.Common;
using ZXing.ImageSharp;

namespace Wigo.Services;

/// <summary>
/// Đọc mã QR trong ảnh phía server (1w1 đợt E) bằng ZXing.Net + ImageSharp (thuần C#, không dùng System.Drawing nên chạy trên Windows lẫn Linux).
/// Ảnh được ImageSharp giải mã nên cũng là bước kiểm tra "đây có đúng là ảnh PNG/JPEG/WebP/BMP/GIF không" trước khi lưu.
/// </summary>
public static class QrImageReader
{
    public const long MaxBytes = 8 * 1024 * 1024;
    private const long MaxPixels = 40_000_000;

    public enum Status { NotImage, NoQr, Ok }

    /// <summary>Phần mở rộng an toàn theo định dạng ảnh thật (không tin tên file người dùng gửi); null nếu không phải ảnh bitmap được hỗ trợ.</summary>
    public static async Task<(Status Status, string? Text, string? Extension)> ReadAsync(Stream stream, CancellationToken ct = default)
    {
        try
        {
            var info = await Image.IdentifyAsync(stream, ct);
            if (info == null || (long)info.Width * info.Height > MaxPixels) return (Status.NotImage, null, null);
            var ext = info.Metadata.DecodedImageFormat?.Name switch
            {
                "JPEG" => ".jpg", "PNG" => ".png", "WEBP" => ".webp", "BMP" => ".bmp", "GIF" => ".gif", _ => null,
            };
            if (ext == null) return (Status.NotImage, null, null);
            stream.Position = 0;
            using var image = await Image.LoadAsync<Rgba32>(stream, ct);
            var text = Decode(image);
            if (text == null && Math.Max(image.Width, image.Height) > 1400)
            {
                // Ảnh chụp màn hình lớn: thu nhỏ rồi thử lại (module QR bé hơn vẫn đọc được, ZXing thường ổn định hơn).
                image.Mutate(x => x.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(1400, 1400) }));
                text = Decode(image);
            }
            return text == null ? (Status.NoQr, null, ext) : (Status.Ok, text, ext);
        }
        catch (Exception ex) when (ex is UnknownImageFormatException or InvalidImageContentException or NotSupportedException or ImageProcessingException)
        {
            return (Status.NotImage, null, null);
        }
    }

    private static string? Decode(Image<Rgba32> image)
    {
        var reader = new ZXing.ImageSharp.BarcodeReader<Rgba32>
        {
            AutoRotate = true,
            Options = new DecodingOptions { TryHarder = true, TryInverted = true, PossibleFormats = new[] { BarcodeFormat.QR_CODE } },
        };
        return reader.Decode(image)?.Text;
    }
}
