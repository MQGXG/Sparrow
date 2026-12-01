using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Shouldly;
using Sparrow.App.Views.Presenter;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// 演示白板的窗口骨架：画笔、清空、穿透、白板底色、激光笔。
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

    [AvaloniaFact]
    public void 按W切白板_按K切黑板_再按回透明()
    {
        var window = new PresenterWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var board = window.FindControl<Rectangle>("BoardLayer")!;
        board.IsVisible.ShouldBeFalse();

        window.KeyPress(Key.W, RawInputModifiers.None, PhysicalKey.W, null);
        window.BoardVisible.ShouldBeTrue();
        board.IsVisible.ShouldBeTrue();
        ((ISolidColorBrush)board.Fill!).Color.ShouldBe(Colors.White);

        window.KeyPress(Key.K, RawInputModifiers.None, PhysicalKey.K, null);
        ((ISolidColorBrush)board.Fill!).Color.ShouldBe(Colors.Black);

        window.KeyPress(Key.K, RawInputModifiers.None, PhysicalKey.K, null);
        window.BoardVisible.ShouldBeFalse();
        board.IsVisible.ShouldBeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void 按L切换激光笔()
    {
        var window = new PresenterWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.LaserEnabled.ShouldBeFalse();

        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, null);
        window.LaserEnabled.ShouldBeTrue();

        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, null);
        window.LaserEnabled.ShouldBeFalse();

        window.Close();
    }
}
