using Sparrow.App.Plugins;
using Sparrow.Plugin.Sdk;

namespace Sparrow.App.Services.Tools;

/// <summary>
/// 内存工具注册表。
///
/// M0 只做「搜索 + 排序」，不做加载、不做卸载、不做健康检查——
/// 那些属于 <see cref="Plugins.ToolCatalog"/>。接口形状按需要设计，
/// 这样换实现时上层代码不用动。
/// </summary>
public sealed class ToolRegistry
{
    private readonly IReadOnlyList<ToolEntry> _entries;

    public ToolRegistry(IEnumerable<ToolEntry> entries) => _entries = entries.ToArray();

    /// <summary>
    /// 便捷构造：给单元测试和「没有宿主能力」的场景用。
    /// 生产路径永远走 <see cref="ToolCatalog"/>，那里每个插件都有自己的 ToolHost。
    /// </summary>
    public static ToolRegistry FromTools(IEnumerable<ITool> tools) =>
        new(tools.Select(tool => new ToolEntry { Tool = tool, Host = NullToolHost.Instance }));

    public int Count => _entries.Count;

    /// <summary>
    /// 找出所有接受指定输入形态的工具。
    /// 截图入口用它决定「谁能接这张图」，宿主因此不需要写死具体工具 id
    /// （见 docs/plugin-model.md 的自检第 4 条：加工具不能改宿主）。
    /// 排序固定为 Order 降序 + 名称兜底，保证插件增减时按钮顺序可预期。
    /// </summary>
    public IReadOnlyList<ToolEntry> FindAccepting(InputShape shape)
    {
        if (shape == InputShape.None)
            return [];

        return _entries
            .Where(entry => entry.IsAvailable)
            .Where(entry => entry.Descriptor.Accepts == shape)
            .OrderByDescending(entry => entry.Descriptor.Order)
            .ThenBy(entry => entry.Descriptor.Name, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// 按能力标记查找工具；没有返回 null。
    ///
    /// 给「宿主功能入口需要特定能力的工具」用（截图公式识别、设置页模型下载），
    /// 声明同一能力的多个工具时取 Order 最高的。
    ///
    /// 有意**不过滤** <see cref="ToolEntry.IsAvailable"/>：查到但不可用时，
    /// 调用方应当展示 <see cref="ToolEntry.UnavailableReason"/>（环境缺什么），
    /// 而不是把「插件不在」和「环境不支持」混为一谈。
    /// </summary>
    public ToolEntry? FindByCapability(string capability) =>
        _entries
            .Where(entry => entry.Descriptor.Capabilities.Contains(capability, StringComparer.Ordinal))
            .OrderByDescending(entry => entry.Descriptor.Order)
            .ThenBy(entry => entry.Descriptor.Name, StringComparer.Ordinal)
            .FirstOrDefault();

    /// <summary>
    /// 按查询串搜索工具。空查询返回默认排序（按 Order 降序）。
    /// 评分刻意做得很直白：用户预期是「名字优先」，模糊匹配会把分类词顶上去。
    /// </summary>
    public IReadOnlyList<ToolEntry> Search(string? query, int limit = 8)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return _entries
                .OrderByDescending(e => e.IsAvailable)
                .ThenByDescending(e => e.Descriptor.Order)
                .ThenBy(e => e.Descriptor.Name, StringComparer.Ordinal)
                .Take(limit)
                .ToArray();
        }

        var trimmed = query.Trim();

        return _entries
            .Select(entry => (Entry: entry, Score: Score(entry.Descriptor, trimmed)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Entry.IsAvailable)
            .ThenByDescending(x => x.Entry.Descriptor.Order)
            .Take(limit)
            .Select(x => x.Entry)
            .ToArray();
    }

    private static int Score(ToolDescriptor descriptor, string query)
    {
        // 名称权重最高：用户通常直接念工具名
        if (descriptor.Name.Equals(query, StringComparison.OrdinalIgnoreCase))
            return 1000;

        if (descriptor.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            return 800;

        if (descriptor.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            return 600;

        // 关键词是口语词（「美化」「压缩」），次一级
        if (descriptor.Keywords.Any(k => k.Equals(query, StringComparison.OrdinalIgnoreCase)))
            return 500;

        if (descriptor.Keywords.Any(k => k.Contains(query, StringComparison.OrdinalIgnoreCase)))
            return 450;

        if (descriptor.Category.Contains(query, StringComparison.OrdinalIgnoreCase))
            return 300;

        if (descriptor.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
            return 100;

        return 0;
    }
}
