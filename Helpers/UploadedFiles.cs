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
        var type = Path.GetExtension(full).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".svg" => "image/svg+xml",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream",
        };
        return (full, type);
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
