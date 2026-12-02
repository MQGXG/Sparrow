using System;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;

[assembly: AvaloniaTestApplication(typeof(Sparrow.Tests.TestAppBuilder))]

namespace Sparrow.Tests;
/// <summary>
/// 无头测试宿主。
/// 只加载 Fluent 主题 + 图标资源字典，不创建托盘 / 热键 / 插件目录——
/// 这些在无头环境里没有意义，也会让测试依赖真实 Windows 桌面。
///
/// Icons.axaml 必须合并：独立窗口（演示工具栏等）的图标走 DynamicResource
/// 从 Application.Resources 解析，不合并的话图标解析永远失败——
/// 曾经真实环境踩过 StaticResource 解析失败的坑，测试要能守住这类回归。
/// </summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApplication>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                // 关掉「无绘制」模式：需要真实渲染时（截图 / 字体度量）才有像素
                UseHeadlessDrawing = false
            });
}

public sealed class TestApplication : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());

        // 与生产 App.axaml 同序：主题 token → 工具条按钮外观。
        // ToolPalette 必须加载：演示工具栏是独立窗口，图标 Stroke / 按钮尺寸
        // 都来自这份共享样式，不加载的话「图标看不见」这类回归测不出来。
        Styles.Add(new StyleInclude(new Uri("avares://Sparrow.Tests/"))
        {
            Source = new Uri("avares://Sparrow.App/Styles/Theme.axaml")
        });
        Styles.Add(new StyleInclude(new Uri("avares://Sparrow.Tests/"))
        {
            Source = new Uri("avares://Sparrow.App/Styles/ToolPalette.axaml")
        });

        Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Sparrow.Tests/"))
        {
            Source = new Uri("avares://Sparrow.App/Styles/Tokens.axaml")
        });
        Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Sparrow.Tests/"))
        {
            Source = new Uri("avares://Sparrow.App/Styles/Icons.axaml")
        });
    }
}
