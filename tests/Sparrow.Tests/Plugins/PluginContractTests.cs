using Shouldly;
using Sparrow.App.Plugins;
using Sparrow.Plugin.Sdk;
using Xunit;

namespace Sparrow.Tests;

/// <summary>
/// SDK 契约兜底：sdkVersion 只比 major，插件加载前必须自己核对
/// 引用的成员在宿主 SDK 里真的存在（P2）。
/// </summary>
public sealed class PluginContractTests
{
    [Fact]
    public void 当前SDK_六参OcrTextLine构造_通过()
    {
        var missing = SdkContractValidator.FindMissing(
            [("Sparrow.Plugin.Sdk.Payloads.OcrTextLine", ".ctor", 6)],
            typeof(ITool).Assembly);

        missing.ShouldBeEmpty();
    }

    [Fact]
    public void 旧插件引用的五参构造_被识别为缺失()
    {
        var missing = SdkContractValidator.FindMissing(
            [("Sparrow.Plugin.Sdk.Payloads.OcrTextLine", ".ctor", 5)],
            typeof(ITool).Assembly);

        missing.Count.ShouldBe(1);
        missing[0].ShouldContain("OcrTextLine");
        missing[0].ShouldContain("5 个参数");
    }

    [Fact]
    public void 不存在的SDK类型_被识别为缺失()
    {
        var missing = SdkContractValidator.FindMissing(
            [("Sparrow.Plugin.Sdk.Payloads.NotExists", ".ctor", 1)],
            typeof(ITool).Assembly);

        missing.ShouldHaveSingleItem().ShouldContain("类型不存在");
    }

    [Fact]
    public void 真实插件DLL_与当前SDK匹配()
    {
        // 测试项目引用了 OCR 插件，构建输出里有它的 dll
        var path = Path.Combine(AppContext.BaseDirectory, "Sparrow.Plugin.Ocr.dll");

        if (!File.Exists(path))
            return;

        SdkContractValidator.FindMissing(path, typeof(ITool).Assembly).ShouldBeEmpty();
    }
}
