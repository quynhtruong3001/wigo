namespace Wigo.Helpers;

/// <summary>Lưu file minh chứng của nhà tài trợ (1w32): chỉ ảnh JPG/PNG/WEBP hoặc PDF, kiểm chữ ký file, tên ngẫu nhiên.</summary>
public static class SponsorFiles
{
    public const long MaxBytes = 10 * 1024 * 1024;
    public const int MaxFilesPerSubmit = 5;
    public const string BenefitFolder = "sponsor-benefits";
    public const string ContributionFolder = "sponsor-contributions";
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".pdf" };

    /// <summary>Kiểm tra hợp lệ trước khi lưu bất kỳ file nào; trả lỗi tiếng Việt hoặc null.</summary>
    public static async Task<string?> ValidateAsync(IReadOnlyList<IFormFile> files)
    {
        if (files.Count > MaxFilesPerSubmit) return $"Tối đa {MaxFilesPerSubmit} file mỗi lần gửi.";
        foreach (var f in files)
        {
            if (f.Length > MaxBytes) return $"File “{Path.GetFileName(f.FileName)}” lớn hơn 10 MB.";
            var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
            if (!AllowedExtensions.Contains(ext)) return "Chỉ nhận ảnh JPG, PNG, WEBP hoặc PDF.";
            if (!await MatchesSignatureAsync(f, ext)) return $"File “{Path.GetFileName(f.FileName)}” không đúng định dạng ảnh hoặc PDF.";
        }
        return null;
    }

    /// <summary>Lưu các file đã qua <see cref="ValidateAsync"/> vào uploads/{folder}; trả danh sách URL.</summary>
    public static async Task<List<string>> SaveAsync(string webRoot, string folder, IEnumerable<IFormFile> files)
    {
        var dir = Path.Combine(webRoot, "uploads", folder);
        Directory.CreateDirectory(dir);
        var urls = new List<string>();
        foreach (var f in files)
        {
            var stored = Guid.NewGuid().ToString("N") + Path.GetExtension(f.FileName).ToLowerInvariant();
            await using (var input = f.OpenReadStream())
            await using (var output = File.Create(Path.Combine(dir, stored)))
                await input.CopyToAsync(output);
            urls.Add($"/uploads/{folder}/{stored}");
        }
        return urls;
    }

    public static List<IFormFile> NonEmpty(IEnumerable<IFormFile>? files) => (files ?? Array.Empty<IFormFile>()).Where(f => f.Length > 0).ToList();

    private static async Task<bool> MatchesSignatureAsync(IFormFile file, string ext)
    {
        var header = new byte[12];
        await using var s = file.OpenReadStream();
        var read = await s.ReadAsync(header.AsMemory(0, header.Length));
        return ext switch
        {
            ".jpg" or ".jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => read >= 4 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
            ".webp" => read >= 12 && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
                && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P',
            ".pdf" => read >= 4 && header[0] == (byte)'%' && header[1] == (byte)'P' && header[2] == (byte)'D' && header[3] == (byte)'F',
            _ => false,
        };
    }
}
