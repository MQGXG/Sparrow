using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Shouldly;
using Sparrow.App.Views.Presenter;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// 演示白板的窗口骨架：透明置顶、画笔、清空。
/// 穿透与多屏依赖真实桌面，不在无头测试里覆盖。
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
    public void 透明窗口能显示并渲染()
    {
        var window = new PresenterWindow
        {
            Width = 800,
            Height = 500
        };

        window.Show();
        Dispatcher.UIThread.RunJobs();

        // 透明窗口在无头环境里没有桌面背景，但工具栏必须是可见的
        window.FindControl<Border>("Toolbar")!.IsVisible.ShouldBeTrue();

        window.Close();
    }
}
