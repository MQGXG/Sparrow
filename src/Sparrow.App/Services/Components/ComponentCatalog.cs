using System.Text.Json;

namespace Sparrow.App.Services.Components;

/// <summary>
/// 可下载组件的清单，来自随程序集嵌入的 <c>Resources/components.json</c>。
///
/// 解析失败时当作空清单：组件缺失只会让对应功能降级，
/// 不该因为一份配置写坏就拖垮启动。原因留在 <see cref="Error"/> 里供日志使用。
/// </summary>
internal static class ComponentCatalog
{
    private const string ResourceName = "Sparrow.App.Resources.components.json";

    private static readonly Lazy<Snapshot> Cached = new(Load, isThreadSafe: true);

    public static IReadOnlyList<ComponentPackage> All => Cached.Value.Packages;

    /// <summary>清单整体不可用时的原因；正常为 null。</summary>
    public static string? Error => Cached.Value.Error;

    public static ComponentPackage? Find(string id) =>
        All.FirstOrDefault(package => string.Equals(package.Id, id, StringComparison.OrdinalIgnoreCase));

    private static Snapshot Load()
    {
        try
        {
            using var stream = typeof(ComponentCatalog).Assembly.GetManifestResourceStream(ResourceName);

            if (stream is null)
                return new Snapshot([], $"缺少嵌入资源 {ResourceName}");

            var file = JsonSerializer.Deserialize<CatalogFile>(stream, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            if (file?.Components is not { Count: > 0 } entries)
                return new Snapshot([], "组件清单里没有任何条目");

            var packages = new List<ComponentPackage>(entries.Count);
            string? firstError = null;

            foreach (var entry in entries)
            {
                // 单条写错只跳过这一条：别的组件还能用。
                if (ComponentPackage.TryValidate(entry, out var error))
                    packages.Add(entry);
                else
                    firstError ??= error;
            }

            return new Snapshot(packages, firstError);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new Snapshot([], $"组件清单读取失败：{ex.Message}");
        }
    }

    private sealed record Snapshot(IReadOnlyList<ComponentPackage> Packages, string? Error);

    private sealed record CatalogFile
    {
        public List<ComponentPackage> Components { get; init; } = [];
    }
}
