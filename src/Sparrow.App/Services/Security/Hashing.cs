namespace Sparrow.App.Services.Security;

/// <summary>
/// 哈希相关的纯函数。
/// 类名用 Hashing 而不是 Sha256，避免和 System.Security.Cryptography.SHA256 混淆。
/// </summary>
internal static class Hashing
{
    /// <summary>判断字符串是否为 64 位十六进制 SHA-256 摘要。</summary>
    public static bool IsSha256Hex(string value)
    {
        if (value.Length != 64)
            return false;

        foreach (var ch in value)
        {
            if (!char.IsAsciiHexDigit(ch))
                return false;
        }

        return true;
    }
}
