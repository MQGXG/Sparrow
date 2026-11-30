using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sparrow.App.Services.Components;

/// <summary>
/// 组件包里的一个文件：相对路径 + 字节数 + SHA-256。
///
/// 逐文件写死，而不是只写压缩包的哈希：镜像可以随便换，
/// 但解压出来的每一个字节都必须对得上，坏模型交不到推理引擎手里。
/// </summary>
internal sealed record ComponentFile
{
    /// <summary>包内相对路径，统一用 <c>/</c> 分隔。</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>字节数；0 表示不校验大小。</summary>
    public long Size { get; init; }

    /// <summary>SHA-256（64 位十六进制，大小写不敏感）。</summary>
    public string Sha256 { get; init; } = string.Empty;

    public bool IsValid =>
        IsSafeRelativePath(Path) &&
        Size >= 0 &&
        IsSha256(Sha256);

    internal static bool IsSafeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        // 拒绝绝对路径和任何 ".."：压缩包里的路径要拼到安装目录下，
        // 一个 "../" 就能把文件写到组件目录外面。
        // 这里要写全 System.IO.Path：本记录的 Path 属性会盖住同名类型。
        if (System.IO.Path.IsPathRooted(path) || path.Contains("..", StringComparison.Ordinal))
            return false;

        if (path.IndexOfAny(System.IO.Path.GetInvalidPathChars()) >= 0)
            return false;

        return path.Trim().Length > 0;
    }

    internal static bool IsSha256(string value)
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

/// <summary>
/// 一个按需下载的运行时组件。
///
/// 清单随程序集嵌入（<c>Resources/components.json</c>），发布后也能改：
/// 换模型只要改清单里的版本、大小和哈希，不用动代码。
/// 安装位置是 <c>%LOCALAPPDATA%\Sparrow\components\{id}</c>，
/// 插件通过环境变量 <c>SPARROW_COMPONENTS_DIR</c> 找到它。
///
/// 和 <see cref="Updates.UpdateManifest"/> 一样，清单只描述事实，
/// 下载完必须自己算哈希，不信任清单里的其他内容。
/// </summary>
internal sealed record ComponentPackage
{
    /// <summary>组件 ID，小写字母 / 数字 / 连字符；同时是目录名。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>给人看的名字，设置页和日志用。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>版本号；换模型必须换版本，否则已装副本不会重下。</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>许可证说明，可空。</summary>
    public string? License { get; init; }

    /// <summary>下载地址，按顺序尝试（镜像在前，官方在后）。</summary>
    public IReadOnlyList<string> Sources { get; init; } = [];

    /// <summary>包内文件清单。</summary>
    public IReadOnlyList<ComponentFile> Files { get; init; } = [];

    /// <summary>解压后的总字节数，用来提示用户要先腾多少空间。</summary>
    [JsonIgnore]
    public long InstallBytes => Files.Sum(file => file.Size);

    [JsonIgnore]
    public bool CanDownload => Sources.Count > 0;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>格式不对时返回 null，并用 <paramref name="error"/> 说明原因。</summary>
    public static ComponentPackage? TryParse(string json, out string? error)
    {
        error = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "组件清单为空";
            return null;
        }

        ComponentPackage? package;

        try
        {
            package = JsonSerializer.Deserialize<ComponentPackage>(json, Options);
        }
        catch (JsonException ex)
        {
            error = $"组件清单不是合法 JSON：{ex.Message}";
            return null;
        }

        return TryValidate(package, out error) ? package : null;
    }

    /// <summary>字段校验；<see cref="ComponentCatalog"/> 从嵌入清单一整批读出来时也走这里。</summary>
    internal static bool TryValidate(ComponentPackage? package, out string? error)
    {
        error = null;

        if (package is null)
        {
            error = "组件清单解析结果为空";
            return false;
        }

        if (!IsValidId(package.Id))
        {
            error = $"组件 ID 不合法：{package.Id}";
            return false;
        }

        if (string.IsNullOrWhiteSpace(package.Version) || package.Version.IndexOfAny(['/', '\\', ':']) >= 0)
        {
            error = $"组件 {package.Id} 的版本号不合法：{package.Version}";
            return false;
        }

        if (package.Files.Count == 0)
        {
            error = $"组件 {package.Id} 没有列出任何文件";
            return false;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in package.Files)
        {
            if (!file.IsValid)
            {
                error = $"组件 {package.Id} 的文件条目不合法：{file.Path}";
                return false;
            }

            var key = file.Path.Replace('\\', '/');

            if (!seen.Add(key))
            {
                error = $"组件 {package.Id} 的文件重复：{file.Path}";
                return false;
            }
        }

        return true;
    }

    /// <summary>写回磁盘（安装时存一份，用来判断已装的是哪个版本）。</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Options);

    private static bool IsValidId(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        foreach (var ch in id)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '-')
                return false;
        }

        return true;
    }
}
