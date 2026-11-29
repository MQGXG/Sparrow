using System.Text.Json;

namespace Sparrow.App.Services.Updates;

/// <summary>
/// 更新源上的 <c>update.json</c>。
///
/// 只描述一个完整安装包：版本、下载地址、SHA-256。
/// 不做增量包，也不信任清单里的其他内容——下载后必须自己算哈希再运行。
/// </summary>
internal sealed record UpdateManifest
{
    /// <summary>版本号，例如 <c>1.2.0</c>。</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>安装包直链，必须是 HTTPS（localhost 调试例外）。</summary>
    public string InstallerUrl { get; init; } = string.Empty;

    /// <summary>安装包的 SHA-256（十六进制，大小写不敏感）。</summary>
    public string Sha256 { get; init; } = string.Empty;

    /// <summary>安装包字节数；0 = 不校验大小。</summary>
    public long Size { get; init; }

    /// <summary>更新说明，可空。</summary>
    public string? Notes { get; init; }

    /// <summary>发布时间，可空。</summary>
    public DateTimeOffset? PublishedAt { get; init; }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>格式不对时返回 null，由调用方给出可读的错误。</summary>
    public static UpdateManifest? TryParse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            var manifest = JsonSerializer.Deserialize<UpdateManifest>(json, Options);
            return manifest is { Version.Length: > 0 } ? manifest : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
