using Shouldly;
using Sparrow.App.Plugins;
using Sparrow.App.Services;
using Sparrow.Plugin.Sdk;
using Xunit;

using Sparrow.App.Services.Tools;

namespace Sparrow.Tests;

/// <summary>
/// 按输入形态找工具：截图入口靠它决定「谁能接这张图」。
/// 这条路径以前写死 sparrow.ocr.image，加第二个图像工具就得改宿主。
/// </summary>
public sealed class ToolRegistryTests
{
    private sealed class FakeTool(ToolDescriptor descriptor) : ITool
    {
        public ToolDescriptor Descriptor { get; } = descriptor;

        public Task<ToolResult> ExecuteAsync(ToolContext context, CancellationToken cancellationToken) =>
            Task.FromResult(new ToolResult { Success = true });
    }

    private static ToolDescriptor Descriptor(string id, string name, InputShape accepts, int order = 0,
        PlatformCapability requires = PlatformCapability.None,
        string[]? capabilities = null) =>
        new()
        {
            Id = id,
            Name = name,
            Category = "test",
            Accepts = accepts,
            Order = order,
            Requires = requires,
            Capabilities = capabilities ?? []
        };

    private sealed class FakeProbe(PlatformCapability supported) : IPlatformCapabilityProbe
    {
        public PlatformCapability Supported => supported;

        public string? DescribeMissing(PlatformCapability required) =>
            (required & ~supported) == PlatformCapability.None ? null : "当前环境不支持";
    }

    private static ToolEntry Entry(ITool tool, PlatformCapability supported) => new()
    {
        Tool = tool,
        Host = NullToolHost.Instance,
        CapabilityProbe = new FakeProbe(supported)
    };

    [Fact]
    public void 只返回接受该输入形态的工具()
    {
        var registry = ToolRegistry.FromTools(
        [
            new FakeTool(Descriptor("a.image", "图像 A", InputShape.Image)),
            new FakeTool(Descriptor("a.text", "文本 A", InputShape.Text)),
            new FakeTool(Descriptor("a.files", "文件 A", InputShape.Files))
        ]);

        var found = registry.FindAccepting(InputShape.Image);

        found.Count.ShouldBe(1);
        found[0].Descriptor.Id.ShouldBe("a.image");
    }

    [Fact]
    public void 按Order降序_同分按名称排序()
    {
        var registry = ToolRegistry.FromTools(
        [
            new FakeTool(Descriptor("b.low", "低权重", InputShape.Image, order: 10)),
            new FakeTool(Descriptor("c.name", "乙", InputShape.Image, order: 50)),
            new FakeTool(Descriptor("a.name", "甲", InputShape.Image, order: 50))
        ]);

        var found = registry.FindAccepting(InputShape.Image);

        // 同为 50 时按 Ordinal 名称排序：乙（U+4E59）在甲（U+7532）前。
        // 用 Ordinal 而不是区域文化，保证换机器按钮顺序不变。
        found.Select(entry => entry.Descriptor.Id)
            .ShouldBe(["c.name", "a.name", "b.low"]);
    }

    [Fact]
    public void 没有匹配时返回空列表()
    {
        var registry = ToolRegistry.FromTools(
        [
            new FakeTool(Descriptor("a.text", "文本 A", InputShape.Text))
        ]);

        registry.FindAccepting(InputShape.Image).ShouldBeEmpty();
    }

    [Fact]
    public void InputShape为None时不返回任何工具()
    {
        var registry = ToolRegistry.FromTools(
        [
            new FakeTool(Descriptor("a.none", "无输入", InputShape.None))
        ]);

        registry.FindAccepting(InputShape.None).ShouldBeEmpty();
    }

    [Fact]
    public void FindAccepting_跳过当前环境不可用的工具()
    {
        var registry = new ToolRegistry(
        [
            Entry(
                new FakeTool(Descriptor("a.ok", "可用图像", InputShape.Image,
                    requires: PlatformCapability.Screenshot)),
                PlatformCapability.Screenshot),
            Entry(
                new FakeTool(Descriptor("a.no", "不可用图像", InputShape.Image,
                    requires: PlatformCapability.Ai)),
                PlatformCapability.None)
        ]);

        var found = registry.FindAccepting(InputShape.Image);

        found.Count.ShouldBe(1);
        found[0].Descriptor.Id.ShouldBe("a.ok");
    }

    [Fact]
    public void Search_同分时可用工具排在不可用之前()
    {
        var registry = new ToolRegistry(
        [
            Entry(
                new FakeTool(Descriptor("a.no", "图像乙", InputShape.Image,
                    requires: PlatformCapability.Ai)),
                PlatformCapability.None),
            Entry(
                new FakeTool(Descriptor("a.ok", "图像甲", InputShape.Image,
                    requires: PlatformCapability.Screenshot)),
                PlatformCapability.Screenshot)
        ]);

        var found = registry.Search("图像");

        found.Count.ShouldBe(2);
        found[0].Descriptor.Id.ShouldBe("a.ok");
    }

    [Fact]
    public void 不可用工具_带可读原因()
    {
        var entry = Entry(
            new FakeTool(Descriptor("a.no", "不可用", InputShape.Text,
                requires: PlatformCapability.Ai)),
            PlatformCapability.None);

        entry.IsAvailable.ShouldBeFalse();
        entry.UnavailableReason.ShouldBe("当前环境不支持");
    }

    [Fact]
    public void FindByCapability_返回声明了该能力的工具()
    {
        var registry = ToolRegistry.FromTools(
        [
            new FakeTool(Descriptor("a.formula", "公式", InputShape.Images)),
            new FakeTool(Descriptor("a.ocr", "识别", InputShape.Images,
                capabilities: [ToolCapabilities.FormulaRecognition]))
        ]);

        var found = registry.FindByCapability(ToolCapabilities.FormulaRecognition);

        found.ShouldNotBeNull();
        found.Descriptor.Id.ShouldBe("a.ocr");
    }

    [Fact]
    public void FindByCapability_没有工具声明该能力时返回null()
    {
        var registry = ToolRegistry.FromTools(
        [
            new FakeTool(Descriptor("a.ocr", "识别", InputShape.Images))
        ]);

        registry.FindByCapability(ToolCapabilities.FormulaRecognition).ShouldBeNull();
    }

    [Fact]
    public void FindByCapability_多个工具同能力时取Order最高的()
    {
        // 截图公式入口依赖这条确定性：换了实现公式识别的插件（ID 变了）行为不变。
        var registry = ToolRegistry.FromTools(
        [
            new FakeTool(Descriptor("a.new", "新公式", InputShape.Images,
                order: 40, capabilities: [ToolCapabilities.FormulaRecognition])),
            new FakeTool(Descriptor("a.old", "旧公式", InputShape.Images,
                order: 29, capabilities: [ToolCapabilities.FormulaRecognition]))
        ]);

        var found = registry.FindByCapability(ToolCapabilities.FormulaRecognition);

        found.ShouldNotBeNull();
        found.Descriptor.Id.ShouldBe("a.new");
    }

    [Fact]
    public void FindByCapability_有意不过滤不可用工具()
    {
        // 「插件不在」和「环境不支持」必须分开：查到但不可用时调用方展示
        // UnavailableReason，而不是把 entry 当不存在。
        var registry = new ToolRegistry(
        [
            Entry(
                new FakeTool(Descriptor("a.model", "模型下载", InputShape.None,
                    requires: PlatformCapability.Network,
                    capabilities: [ToolCapabilities.FormulaModelDownload])),
                PlatformCapability.None)
        ]);

        var found = registry.FindByCapability(ToolCapabilities.FormulaModelDownload);

        found.ShouldNotBeNull();
        found.IsAvailable.ShouldBeFalse();
        found.UnavailableReason.ShouldNotBeNullOrEmpty();
    }
}
