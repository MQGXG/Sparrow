using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Sparrow.App.Services.Capture;

namespace Sparrow.App.Overlays;

/// <summary>
/// 浮动工具条窗口的通用骨架（snow-shot 的 ScreenshotFloatingToolPaletteWindow 对应物）。
///
/// 封装三件所有工具条窗口都要的事：
///   1. 窗口形态：无边框 / 置顶 / 不进任务栏 / 不激活（不抢焦点）/ 透明背景；
///   2. 捕获排除（可选）：屏幕上可见、但不进别的程序录到的视频（WDA_EXCLUDEFROMCAPTURE）；
///   3. 输入区域裁剪（可选）：窗口比内容大时，只有内容区域接受点击，
///      其余位置 <c>SetWindowRgn</c> 裁掉，鼠标直接落到下层程序
///      （对应 snow-shot 的 inputRects + setMask）。
///
/// 子类只负责内容和定位；拖拽、计时、事件接线各归各的宿主。
/// </summary>
public abstract class FloatingToolWindow : Window
{
    private List<PixelRect> _region = [];
    private IntPtr _regionHandle;

    /// <summary>
    /// 是否在打开时做捕获排除（录制工具条要排除；演示工具条不排除，
    /// 演讲者录屏时工具栏入镜反而是预期）。
    /// </summary>
    protected virtual bool ExcludeFromCaptureOnOpen => false;

    /// <summary>
    /// 是否启用输入区域裁剪。窗口比可见内容大的宿主（铺满屏幕、固定宽度）
    /// 必须开，否则空白区域挡住下层程序的点击；SizeToContent 的窗口
    /// 内容即窗口，不需要。
    /// </summary>
    protected virtual bool UseHitRegion => false;

    /// <summary>测试用：当前宿主是否启用了输入区域裁剪。</summary>
    internal bool HitRegionEnabled => UseHitRegion;

    /// <summary>参与命中区域计算的控件：子类在内容初始化后填充。</summary>
    protected IReadOnlyList<Control> HitRegionControls { get; set; } = [];

    private readonly DispatcherTimer _regionTimer;

    protected FloatingToolWindow()
    {
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        CanResize = false;
        Background = Avalonia.Media.Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];

        Opened += OnOpened;
        Closed += OnClosed;

        // 布局随拖动/展开变化时刷新命中区域
        LayoutUpdated += (_, _) => UpdateHitRegion();
        _regionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _regionTimer.Tick += (_, _) => UpdateHitRegion();
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        if (ExcludeFromCaptureOnOpen)
        {
            // 调试外观时设 SPARROW_TOOL_CAPTURE=1 可以取消排除，便于屏幕截图。
            if (Environment.GetEnvironmentVariable("SPARROW_TOOL_CAPTURE") != "1")
                WindowCaptureExclusion.Exclude(this);
        }

        if (UseHitRegion)
        {
            UpdateHitRegion();
            _regionTimer.Start();
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _regionTimer.Stop();
        _region = [];
        _regionHandle = IntPtr.Zero;
    }

    /// <summary>
    /// 用窗口区域裁剪做穿透：区域外的像素不属于本窗口，鼠标直接落到
    /// 桌面其他程序。保留可见控件本身接受点击。
    /// </summary>
    protected void UpdateHitRegion()
    {
        if (!UseHitRegion)
            return;

        var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (hwnd == IntPtr.Zero)
            return;

        var rects = new List<PixelRect>();

        foreach (var control in HitRegionControls)
        {
            if (!control.IsVisible)
                continue;

            if (control.Bounds.Width <= 0 || control.Bounds.Height <= 0)
                continue;

            if (control.TranslatePoint(new Point(0, 0), this) is not { } origin)
                continue;

            var rect = ToWindowPixels(new Rect(origin, control.Bounds.Size));

            if (rect.Width > 0 && rect.Height > 0)
                rects.Add(rect);
        }

        if (hwnd == _regionHandle
            && rects.Count == _region.Count
            && rects.SequenceEqual(_region))
            return;

        var region = CreateRectRgn(0, 0, 0, 0);

        foreach (var rect in rects)
        {
            var piece = CreateRectRgn(rect.X, rect.Y, rect.Right, rect.Bottom);
            CombineRgn(region, region, piece, RgnOr);
            DeleteObject(piece);
        }

        if (SetWindowRgn(hwnd, region, true) == 0)
        {
            DeleteObject(region);
            _region = [];
            _regionHandle = IntPtr.Zero;
            return;
        }

        _region = rects;
        _regionHandle = hwnd;
    }

    /// <summary>
    /// 区域换算的 DPI 缩放来源。铺满虚拟桌面的窗口（跨屏）要用创建时的
    /// 屏幕缩放而不是当前屏，子类可覆盖；默认取本窗口的渲染缩放。
    /// </summary>
    protected virtual double RegionScale => RenderScaling > 0 ? RenderScaling : 1.0;

    /// <summary>DIP → 窗口物理像素，越界钳制到窗口内。</summary>
    private PixelRect ToWindowPixels(Rect rect)
    {
        // SizeToContent 的窗口 Width/Height 属性是 NaN（实际尺寸在布局结果里），
        // 必须用客户区尺寸，否则命中区域会被算成空矩形 → SetWindowRgn 让整个
        // 窗口鼠标穿透（画面仍在，但点不到任何控件）。
        var size = ClientSize;

        if (size.Width <= 0 || size.Height <= 0)
            size = new Size(Bounds.Width, Bounds.Height);

        return MapToPixels(rect, size, RegionScale);
    }

    /// <summary>
    /// DIP → 物理像素的纯换算。尺寸由调用方给（客户区），
    /// 避免踩到 SizeToContent 窗口 Width/Height 为 NaN 的坑。
    /// </summary>
    internal static PixelRect MapToPixels(Rect rect, Size size, double scale)
    {
        if (size.Width <= 0 || size.Height <= 0)
            return default;

        var maxRight = (int)Math.Ceiling(size.Width * scale);
        var maxBottom = (int)Math.Ceiling(size.Height * scale);

        var left = Math.Clamp((int)Math.Floor(rect.X * scale), 0, maxRight);
        var top = Math.Clamp((int)Math.Floor(rect.Y * scale), 0, maxBottom);
        var right = Math.Clamp((int)Math.Ceiling(rect.Right * scale), left, maxRight);
        var bottom = Math.Clamp((int)Math.Ceiling(rect.Bottom * scale), top, maxBottom);

        return new PixelRect(left, top, right - left, bottom - top);
    }

    private const int RgnOr = 2;

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern int CombineRgn(IntPtr dest, IntPtr source1, IntPtr source2, int mode);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
}
