using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Shouldly;
using Sparrow.App.Views.Presenter;
using Sparrow.App.Views.Rendering;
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
    public void 穿透提示_带热键时写明按键()
    {
        var window = new PresenterWindow("Ctrl+Alt+D");

        window.FindControl<TextBlock>("ThroughHintText")!.Text
            .ShouldBe("穿透中：按 Ctrl+Alt+D 或点工具栏的「绘制」回来");

        window.Close();
    }

    [AvaloniaFact]
    public void 穿透提示_热键解绑时只引导工具栏()
    {
        // 热键解绑后提示不能还写着按键——用户按了没反应
        var window = new PresenterWindow();

        window.FindControl<TextBlock>("ThroughHintText")!.Text
            .ShouldBe("穿透中：点工具栏的「绘制」回来");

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

    /// <summary>
    /// 回归：关闭演示必须把工具栏一起收掉。工具栏是独立窗口，
    /// 主窗口 Hide() 不会联动——曾经关掉演示后工具栏一直留在屏幕上。
    /// </summary>
    [AvaloniaFact]
    public void 收起演示时工具栏一起隐藏()
    {
        var window = new PresenterWindow();
        window.Show();
        window.EnsureToolbar().Show();
        Dispatcher.UIThread.RunJobs();

        window.ToolbarVisible.ShouldBeTrue();

        window.HidePresenter();
        Dispatcher.UIThread.RunJobs();

        window.ToolbarVisible.ShouldBeFalse();
        window.IsVisible.ShouldBeFalse();

        window.Close();
    }

    /// <summary>
    /// 回归：工具栏必须以主窗口为所有者。两个窗口都是 Topmost 时，谁最后 Show 谁在上；
    /// 工具栏被压在全屏墨迹窗口下面时，整条按钮都点不到（关闭再打开必现）。
    /// </summary>
    [AvaloniaFact]
    public void 工具栏是主窗口的所有者窗口()
    {
        var window = new PresenterWindow();

        try
        {
            window.ShowOn();
            Dispatcher.UIThread.RunJobs();

            window.ToolbarVisible.ShouldBeTrue();
            window.ToolbarOwner.ShouldBeSameAs(window);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// 回归：隐藏复用时反复 ShowOn 只能有一个工具栏。
    /// 原来每次 ShowOn 都 new 一个，旧的既不 Close 也不 Hide，窗口越开越多。
    /// </summary>
    [AvaloniaFact]
    public void 反复打开复用同一个工具栏()
    {
        var window = new PresenterWindow();
        window.Show();

        var first = window.EnsureToolbar();
        first.Show();

        var second = window.EnsureToolbar();

        second.ShouldBeSameAs(first);
        window.ToolbarVisible.ShouldBeTrue();

        window.Close();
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

    [AvaloniaFact]
    public void 画两条线_撤销_重做()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        DrawStroke(window, new Point(100, 100), new Point(150, 150));
        DrawStroke(window, new Point(200, 200), new Point(250, 250));

        window.StrokeCount.ShouldBe(2);

        window.Undo();
        window.StrokeCount.ShouldBe(1);

        window.Undo();
        window.StrokeCount.ShouldBe(0);

        window.Redo();
        window.StrokeCount.ShouldBe(1);

        window.Close();
    }

    [AvaloniaFact]
    public void 矩形工具_橡皮删除_撤销恢复()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.KeyPress(Key.D2, RawInputModifiers.None, PhysicalKey.Digit2, null);
        window.Tool.ShouldBe(PresenterTool.Rectangle);

        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseMove(new Point(200, 200));
        window.MouseUp(new Point(200, 200), MouseButton.Left);
        window.StrokeCount.ShouldBe(1);

        // 橡皮点在矩形左边上
        window.KeyPress(Key.D4, RawInputModifiers.None, PhysicalKey.Digit4, null);
        window.MouseDown(new Point(100, 150), MouseButton.Left);
        window.MouseUp(new Point(100, 150), MouseButton.Left);
        window.StrokeCount.ShouldBe(0);

        window.Undo();
        window.StrokeCount.ShouldBe(1);

        window.Redo();
        window.StrokeCount.ShouldBe(0);

        window.Close();
    }

    private static void DrawStroke(PresenterWindow window, Point from, Point to)
    {
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to);
        window.MouseUp(to, MouseButton.Left);
    }

    // ==== Esc 阶梯回退（学 WinShun backStep）：永不直接退出、永不丢已画墨迹 ====

    [AvaloniaFact]
    public void Esc_有底色时先关板而不是退出()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        DrawStroke(window, new Point(100, 100), new Point(150, 150));
        window.KeyPress(Key.W, RawInputModifiers.None, PhysicalKey.W, null);
        window.BoardVisible.ShouldBeTrue();

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);

        // Esc 只关板：墨迹还在，窗口还活着（W 仍能生效）
        window.BoardVisible.ShouldBeFalse();
        window.StrokeCount.ShouldBe(1);
        window.KeyPress(Key.W, RawInputModifiers.None, PhysicalKey.W, null);
        window.BoardVisible.ShouldBeTrue();

        window.Close();
    }

    [AvaloniaFact]
    public void Esc_激光笔开着时先关激光()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, null);
        window.LaserEnabled.ShouldBeTrue();

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);

        window.LaserEnabled.ShouldBeFalse();

        // 再按一次 Esc：透明绘制态 → 进穿透
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.ClickThrough.ShouldBeTrue();

        window.Close();
    }

    [AvaloniaFact]
    public void Esc_透明绘制态进入穿透()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);

        // Esc 的终点是穿透（退出只走热键 / 工具栏 ✕）
        window.ClickThrough.ShouldBeTrue();

        window.Close();
    }

    [AvaloniaFact]
    public void Esc_正在画时丢弃当前笔画()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // 按下未松手 → Esc：当前笔画丢弃，不进墨迹
        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseMove(new Point(150, 150));

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.MouseUp(new Point(150, 150), MouseButton.Left);

        window.StrokeCount.ShouldBe(0);

        window.Close();
    }

    // ==== 墨迹颜色 / 粗细（学 WinShun 的样式面板，演示轻量版） ====

    [AvaloniaFact]
    public void 默认墨迹为琥珀色6px()
    {
        var window = new PresenterWindow();

        // 首笔 6px：远看可见
        window.InkColor.ShouldBe(Avalonia.Media.Color.Parse("#E5A44C"));
        window.InkWidth.ShouldBe(6);
    }

    [AvaloniaFact]
    public void 选择颜色粗细后新笔画使用所选样式()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.SetInkStyle(Avalonia.Media.Color.Parse("#F04A4A"), 14);
        DrawStroke(window, new Point(50, 50), new Point(120, 80));

        window.StrokeCount.ShouldBe(1);
        window.InkColor.ShouldBe(Avalonia.Media.Color.Parse("#F04A4A"));
        window.InkWidth.ShouldBe(14);

        window.Close();
    }

    [AvaloniaFact]
    public void ResetForReopen_清空墨迹并复位底色穿透激光()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        DrawStroke(window, new Point(100, 100), new Point(150, 150));
        window.KeyPress(Key.W, RawInputModifiers.None, PhysicalKey.W, null);
        window.KeyPress(Key.X, RawInputModifiers.None, PhysicalKey.X, null);
        window.BoardVisible.ShouldBeTrue();
        window.ClickThrough.ShouldBeTrue();

        window.ResetForReopen();

        // 隐藏复用前的复位：干净状态（墨迹清空、透明、非穿透、画笔）
        window.StrokeCount.ShouldBe(0);
        window.BoardVisible.ShouldBeFalse();
        window.ClickThrough.ShouldBeFalse();
        window.Tool.ShouldBe(PresenterTool.Pen);

        window.Close();
    }

    [AvaloniaFact]
    public void 工具按钮的图标资源已解析_不是空白()
    {
        var toolbar = new PresenterToolbarWindow();
        toolbar.Show();
        Dispatcher.UIThread.RunJobs();

        // StaticResource 解析不到时 Path.Data 为 null：按钮渲染成空白。
        // （图标在 App 级 Icons.axaml，DynamicResource 要等窗口接入树后才解析。）
        toolbar.FindControl<Button>("PenToolButton")!.Content.ShouldBeOfType<Avalonia.Controls.Shapes.Path>()
            .Data.ShouldNotBeNull();
        toolbar.FindControl<Button>("RectToolButton")!.Content.ShouldBeOfType<Avalonia.Controls.Shapes.Path>()
            .Data.ShouldNotBeNull();
        toolbar.FindControl<Button>("ArrowToolButton")!.Content.ShouldBeOfType<Avalonia.Controls.Shapes.Path>()
            .Data.ShouldNotBeNull();
        toolbar.FindControl<Button>("EraserToolButton")!.Content.ShouldBeOfType<Avalonia.Controls.Shapes.Path>()
            .Data.ShouldNotBeNull();
        toolbar.FindControl<Button>("MarkerToolButton")!.Content.ShouldBeOfType<Avalonia.Controls.Shapes.Path>()
            .Data.ShouldNotBeNull();
        toolbar.FindControl<Button>("ClearButton")!.Content.ShouldBeOfType<Avalonia.Controls.Shapes.Path>()
            .Data.ShouldNotBeNull();
        toolbar.FindControl<Button>("UndoButton")!.Content.ShouldBeOfType<Avalonia.Controls.Shapes.Path>()
            .Data.ShouldNotBeNull();
        toolbar.FindControl<Button>("CloseButton")!.Content.ShouldBeOfType<Avalonia.Controls.Shapes.Path>()
            .Data.ShouldNotBeNull();

        // 【回归】只有 Data 不够：Stroke 来自共享样式 ToolPalette，
        // 样式没挂上时 Path 有几何但画不出来（真机「图标看不见」）。
        var pen = toolbar.FindControl<Button>("PenToolButton")!;
        pen.Width.ShouldBe(32, "工具按钮尺寸来自共享样式");
        var penPath = pen.Content.ShouldBeOfType<Avalonia.Controls.Shapes.Path>();
        penPath.Stroke.ShouldNotBeNull("图标描边来自共享样式");
        penPath.Width.ShouldBe(20, "图标尺寸来自共享样式");

        toolbar.Close();
    }

    [AvaloniaFact]
    public void 演示工具栏_不做输入区域裁剪()
    {
        // SizeToContent 窗口的 Width/Height 是 NaN：一旦开启命中区域裁剪，
        // 换算出的区域为空，整个工具栏变成鼠标穿透（真机点不动按钮）。
        var toolbar = new PresenterToolbarWindow();

        toolbar.HitRegionEnabled.ShouldBeFalse();

        toolbar.Close();
    }

    [Fact]
    public void 命中区域换算_用客户区实际尺寸()
    {
        // 尺寸来源必须是客户区实际尺寸（SizeToContent 后 Width 属性是 NaN）。
        var region = Sparrow.App.Overlays.FloatingToolWindow.MapToPixels(
            new Rect(0, 0, 120, 36), new Size(120, 36), 1);

        region.Width.ShouldBe(120);
        region.Height.ShouldBe(36);
    }

    [AvaloniaFact]
    public void 工具栏色块与粗细点击_触发对应事件()
    {
        var toolbar = new PresenterToolbarWindow();

        Avalonia.Media.Color? color = null;
        double? width = null;
        toolbar.InkColorSelected += (_, c) => color = c;
        toolbar.InkWidthSelected += (_, w) => width = w;

        toolbar.FindControl<Button>("SwatchRed")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        toolbar.FindControl<Button>("WidthThick")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        color.ShouldBe(Avalonia.Media.Color.Parse("#F04A4A"));
        width.ShouldBe(14);

        toolbar.Close();
    }

    // ==== 荧光笔（学 WinShun 的 Marker） ====

    [AvaloniaFact]
    public void 荧光笔画出高亮笔画_几何与撤销同画笔()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.KeyPress(Key.D5, RawInputModifiers.None, PhysicalKey.Digit5, null);
        window.Tool.ShouldBe(PresenterTool.Marker);

        DrawStroke(window, new Point(100, 100), new Point(200, 130));

        window.StrokeCount.ShouldBe(1);

        // 模型统一后荧光笔 = PenAnnotation（宽 18 / 透明 0.4，与截图高亮同语义）
        var marker = window.FindControl<InkSurface>("InkLayer")!.Strokes[0]
            .ShouldBeOfType<PenAnnotation>();
        marker.Opacity.ShouldBe(0.4);
        marker.Width.ShouldBe(18);

        // 荧光笔的笔画同样可撤销/重做（继承画笔的历史行为）
        window.Undo();
        window.StrokeCount.ShouldBe(0);
        window.Redo();
        window.StrokeCount.ShouldBe(1);

        window.Close();
    }

    [AvaloniaFact]
    public void 椭圆和直线_模型统一后免费获得()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.KeyPress(Key.D6, RawInputModifiers.None, PhysicalKey.Digit6, null);
        window.Tool.ShouldBe(PresenterTool.Ellipse);

        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseMove(new Point(200, 180));
        window.MouseUp(new Point(200, 180), MouseButton.Left);

        window.KeyPress(Key.D7, RawInputModifiers.None, PhysicalKey.Digit7, null);
        window.Tool.ShouldBe(PresenterTool.Line);

        window.MouseDown(new Point(60, 60), MouseButton.Left);
        window.MouseMove(new Point(160, 90));
        window.MouseUp(new Point(160, 90), MouseButton.Left);

        window.StrokeCount.ShouldBe(2);

        var strokes = window.FindControl<InkSurface>("InkLayer")!.Strokes;
        strokes[0].ShouldBeOfType<ShapeAnnotation>().Ellipse.ShouldBeTrue();
        strokes[1].ShouldBeOfType<LineAnnotation>();

        // 橡皮同样能删模型统一的标注（命中规则与截图共享）
        window.KeyPress(Key.D4, RawInputModifiers.None, PhysicalKey.Digit4, null);
        window.MouseDown(new Point(110, 75), MouseButton.Left);
        window.MouseUp(new Point(110, 75), MouseButton.Left);

        window.StrokeCount.ShouldBe(1);

        window.Close();
    }

    [AvaloniaFact]
    public void 橡皮可以删除荧光笔高亮()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.KeyPress(Key.D5, RawInputModifiers.None, PhysicalKey.Digit5, null);
        DrawStroke(window, new Point(100, 100), new Point(220, 100));

        window.KeyPress(Key.D4, RawInputModifiers.None, PhysicalKey.Digit4, null);
        window.MouseDown(new Point(150, 100), MouseButton.Left);
        window.MouseUp(new Point(150, 100), MouseButton.Left);

        window.StrokeCount.ShouldBe(0);

        window.Close();
    }

    // ==== 激光笔渐隐尾迹（学 WinShun 的 LaserTrail） ====

    [AvaloniaFact]
    public void 激光笔移动时喂尾迹_关闭时清空()
    {
        var window = new PresenterWindow { Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, null);
        window.LaserEnabled.ShouldBeTrue();

        // 激光模式下的移动喂尾迹
        window.MouseMove(new Point(200, 200));
        window.MouseMove(new Point(260, 220));
        window.MouseMove(new Point(320, 240));

        var trail = window.FindControl<LaserTrail>("LaserTrail")!;
        trail.ActivePointCount.ShouldBe(3);

        // 关激光：尾迹清空、时钟停
        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, null);
        trail.ActivePointCount.ShouldBe(0);

        window.Close();
    }

    [AvaloniaFact]
    public void 尾迹点位有上限_防御超长拖尾()
    {
        var trail = new LaserTrail();

        for (var i = 0; i < LaserTrail.MaxPoints * 2; i++)
            trail.AddPoint(new Point(i, i));

        trail.ActivePointCount.ShouldBeLessThanOrEqualTo(LaserTrail.MaxPoints);
    }

    // ==== 跨屏撤销栈（学 WinShun 的全局时间线） ====

    [AvaloniaFact]
    public void 跨屏撤销_按全局时间线回溯而不是各屏独立()
    {
        var history = new PresenterHistory();
        var left = new PresenterWindow(null, history) { Width = 800, Height = 600 };
        var right = new PresenterWindow(null, history) { Width = 800, Height = 600 };
        left.Show();
        right.Show();
        Dispatcher.UIThread.RunJobs();

        // A 屏两笔，B 屏一笔：时间线 A1 → A2 → B1
        DrawStroke(left, new Point(50, 50), new Point(90, 50));
        DrawStroke(left, new Point(60, 60), new Point(95, 60));
        DrawStroke(right, new Point(100, 100), new Point(140, 100));

        // 在 B 屏按 Ctrl+Z：先撤 B1，再撤 A2（跨屏）
        right.Undo();
        right.StrokeCount.ShouldBe(0);
        left.StrokeCount.ShouldBe(2);

        right.Undo();
        left.StrokeCount.ShouldBe(1);

        // 重做：恢复 A2
        right.Redo();
        left.StrokeCount.ShouldBe(2);

        left.Close();
        right.Close();
    }

    [AvaloniaFact]
    public void 某屏清屏_不影响另一屏的撤销能力()
    {
        var history = new PresenterHistory();
        var left = new PresenterWindow(null, history) { Width = 800, Height = 600 };
        var right = new PresenterWindow(null, history) { Width = 800, Height = 600 };
        left.Show();
        right.Show();
        Dispatcher.UIThread.RunJobs();

        DrawStroke(left, new Point(50, 50), new Point(90, 50));
        DrawStroke(right, new Point(100, 100), new Point(140, 100));

        // A 屏清屏（自己的条目作废）
        left.ClearInk();
        left.StrokeCount.ShouldBe(0);

        // B 屏的撤销能力完好
        right.Undo();
        right.StrokeCount.ShouldBe(0);
        right.Redo();
        right.StrokeCount.ShouldBe(1);

        left.Close();
        right.Close();
    }
}
