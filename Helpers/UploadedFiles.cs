using Microsoft.AspNetCore.Mvc;

namespace Wigo.Helpers;

/// <summary>
/// Resolves files uploaded to wwwroot/uploads at runtime. Program.cs serves only build-time assets
/// (MapStaticAssets), so these files must be served from permission-checked actions rather than
/// UseStaticFiles — otherwise unapproved receipts would be public to anyone with the link.
/// </summary>
public static class UploadedFiles
{
    public static (string Path, string ContentType)? Resolve(string webRootPath, string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase)) return null;
        var root = Path.GetFullPath(Path.Combine(webRootPath, "uploads")) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(webRootPath, url.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(full)) return null;
        return (full, ContentTypeOf(full));
    }

    public static string ContentTypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".svg" => "image/svg+xml",
        ".jpg" or ".jpeg" => "image/jpeg",
        _ => "application/octet-stream",
    };

    /// <summary>File dùng chung không bao giờ xóa: ảnh bộ demo (/uploads/demo/), được cài lại mỗi lần khởi động và nhiều dòng cùng trỏ tới.</summary>
    public static bool IsShared(string? url) => url != null && url.StartsWith("/uploads/demo/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Xóa các file đã tải lên theo URL (bỏ qua URL không hợp lệ, file demo dùng chung hoặc file đang bị khóa).</summary>
    public static void DeleteUrls(string webRootPath, IEnumerable<string> urls)
    {
        foreach (var url in urls)
        {
            if (IsShared(url)) continue;
            var resolved = Resolve(webRootPath, url);
            if (resolved == null) continue;
            try { if (File.Exists(resolved.Value.Path)) File.Delete(resolved.Value.Path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// SHA-256 của file chứng từ, lấy từ tiền tố tên file lưu (<c>{64 ký tự hex}_{tên gốc}</c>); null nếu tên không theo mẫu đó.
    /// </summary>
    public static string? HashOfUrl(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        var name = url[(url.LastIndexOf('/') + 1)..];
        if (name.Length < 65 || name[64] != '_') return null;
        for (var i = 0; i < 64; i++)
            if (!char.IsAsciiHexDigit(name[i])) return null;
        return name[..64].ToLowerInvariant();
    }

    public static IActionResult PrivateFile(this ControllerBase controller, (string Path, string ContentType)? file)
    {
        if (file == null) return controller.NotFound();
        controller.Response.Headers.CacheControl = "private, no-store";
        controller.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (file.Value.ContentType == "image/svg+xml")
            controller.Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
        return controller.PhysicalFile(file.Value.Path, file.Value.ContentType);
    }
}
