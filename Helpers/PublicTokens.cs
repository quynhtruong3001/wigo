using System.Security.Cryptography;

namespace Wigo.Helpers;

/// <summary>Mã ngẫu nhiên cho link công khai của cổng minh bạch (/p/{token}).</summary>
public static class PublicTokens
{
    /// <summary>Tạo mã mới: 32 ký tự hex thường.</summary>
    public static string New() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    /// <summary>Mã có đúng định dạng 32 ký tự hex thường không.</summary>
    public static bool LooksValid(string? t) => t is { Length: 32 } && t.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
