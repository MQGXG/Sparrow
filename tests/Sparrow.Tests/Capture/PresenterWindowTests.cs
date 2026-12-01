using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Shouldly;
using Sparrow.App.Views.Presenter;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// 演示白板的窗口骨架：画笔、清空、穿透状态。
/// 真实的点击穿透依赖 Win32 句柄，无头环境只验证状态与 UI 联动。
/// </summary>
public sealed class PresenterWindowTests
{
    [AvaloniaFact]
    public void 清空后没有墨迹()
    {
        var window = new PresenterWindow();

        window.ClearInk();

        window.StrokeCount.ShouldBe(0);

        window.Close();
    }

    [AvaloniaFact]
    public void 穿透状态可切换且提示跟着变()
    {
        var window = new PresenterWindow();

        window.ClickThrough.ShouldBeFalse();

        window.SetClickThrough(true);
        window.ClickThrough.ShouldBeTrue();
        window.FindControl<Border>("ThroughHint")!.IsVisible.ShouldBeTrue();

        window.SetClickThrough(false);
        window.ClickThrough.ShouldBeFalse();
        window.FindControl<Border>("ThroughHint")!.IsVisible.ShouldBeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void 工具栏按钮文字反映穿透状态()
    {
        var toolbar = new PresenterToolbarWindow();

        toolbar.SetThrough(true);
        toolbar.FindControl<TextBlock>("ThroughLabel")!.Text.ShouldBe("绘制");

        toolbar.SetThrough(false);
        toolbar.FindControl<TextBlock>("ThroughLabel")!.Text.ShouldBe("穿透");

        toolbar.Close();
    }
}
