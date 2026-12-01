using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Sparrow.App.Services;

using Sparrow.App.Views.Rendering;

using Sparrow.App.Services.Capture;
using Sparrow.App.Services.Imaging;

namespace Sparrow.App.Views;

/// <summary>
/// 滚动截图的结果预览。
///
/// 复用普通截图的动作语义（<see cref="CaptureAction"/>），
/// 由 App 统一执行，这样「识别 / 复制 / 保存 / 固定」只有一套实现。
/// 右侧缩略图上的两个手柄可以裁掉长图头尾：纵向裁上下、横向裁左右，
/// 动作执行前按对应方向裁剪。
/// </summary>
public partial class ScrollResultWindow : Window, IAnnotationImageHost
{
    /// <summary>手柄拖动的最小间隔（缩略图上的像素）。</summary>
    private const double MinimumHandleGap = 8;

    private Bitmap? _bitmap;
    private byte[]? _png;
    private int _sourceWidth;
    private int _sourceHeight;

    /// <summary>结果是否为横向拼接：true 时裁剪轴是左右方向。</summary>
    private readonly bool _horizontal;

    private double _trimTopFraction;
    private double _trimBottomFraction = 1;

    private bool _dragging;
    private bool _draggingTop;

    /// <summary>设计器需要的无参构造。</summary>
    public ScrollResultWindow()
    {
        InitializeComponent();
        Opened += (_, _) => WindowCaptureExclusion.Exclude(this);
    }

    public ScrollResultWindow(byte[] png) : this(png, false)
    {
    }

    /// <summary>创建结果预览；horizontal 决定裁剪手柄是上下还是左右。</summary>
    public ScrollResultWindow(byte[] png, bool horizontal) : this()
    {
        _horizontal = horizontal;
        _png = png;
        var (width, height) = ImageSizeReader.Read(png);

        using var stream = new MemoryStream(png);
        var targetWidth = PreviewWidth(width, height);

        // 长图预览不按原尺寸解码：几万行的位图会直接吃掉几百 MB。
        // 导出的 PNG 仍是原尺寸，预览只是按总像素预算缩放。
        _bitmap = targetWidth > 0 && targetWidth < width
            ? Bitmap.DecodeToWidth(stream, targetWidth, BitmapInterpolationMode.HighQuality)
            : new Bitmap(stream);

        Preview.Source = _bitmap;
        TrimOverview.Source = _bitmap;

        _sourceWidth = width > 0 ? width : _bitmap.PixelSize.Width;
        _sourceHeight = height > 0 ? height : _bitmap.PixelSize.Height;

        TrimTrack.Cursor = horizontal
            ? new Cursor(StandardCursorType.SizeWestEast)
            : new Cursor(StandardCursorType.SizeNorthSouth);

        // 横向长图按高度适配、允许左右滚动；纵向长图保持按宽度适配、上下滚动
        if (horizontal)
        {
            PreviewViewport.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            PreviewViewport.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Preview.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        }

        ToolTip.SetTip(
            TrimTrack,
            horizontal ? "拖动琥珀色手柄裁掉长图左右" : "拖动琥珀色手柄裁掉长图头尾");

        TrimTrack.SizeChanged += (_, _) => UpdateTrimVisual();
        UpdateTrimVisual();
    }

    /// <summary>用户选择的动作；关闭时为 <see cref="CaptureAction.None"/>。</summary>
    public CaptureAction Action { get; private set; }

    /// <summary>按当前裁剪范围生成的结果 PNG；没有裁剪时就是原图。</summary>
    public byte[]? OutputPng { get; private set; }

    /// <summary>可裁剪的总长度：纵向为高度，横向为宽度。</summary>
    private int TrimExtent => _horizontal ? _sourceWidth : _sourceHeight;

    /// <summary>起始端裁掉的单位数：纵向为顶部行数，横向为左侧列数。</summary>
    private int TrimLeadingCount => Math.Clamp(
        (int)Math.Round(_trimTopFraction * TrimExtent),
        0,
        Math.Max(0, TrimExtent - 1));

    /// <summary>结束端裁掉的单位数：纵向为底部行数，横向为右侧列数。</summary>
    private int TrimTrailingCount => Math.Clamp(
        TrimExtent - (int)Math.Round(_trimBottomFraction * TrimExtent),
        0,
        Math.Max(0, TrimExtent - 1 - TrimLeadingCount));

    /// <summary>预览最多约 16 MP；长图按比例缩到预算内，避免整张原图进内存。</summary>
    private static int PreviewWidth(int width, int height)
    {
        const long budget = 16L * 1024 * 1024;

        if (width <= 0 || height <= 0)
            return 0;

        var pixels = (long)width * height;
        if (pixels <= budget)
            return width;

        return Math.Max(1, (int)Math.Round(width * Math.Sqrt((double)budget / pixels)));
    }

    protected override void OnClosed(EventArgs e)
    {
        // 关窗顺带丢掉图片缓存引用（Clear 不主动 Dispose，位图仍被
        // Image.Source 引用时不会崩）；让工具窗口关闭后内存能回落。
        ImageCache.Instance.Clear();

        _bitmap?.Dispose();
        _bitmap = null;
        base.OnClosed(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
            return;
        }

        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);

        switch (e.Key)
        {
            case Key.C when control:
                CloseWith(CaptureAction.CopyImage);
                e.Handled = true;
                return;
            case Key.S when !control:
                CloseWith(CaptureAction.Save);
                e.Handled = true;
                return;
            case Key.P when !control:
                CloseWith(CaptureAction.Pin);
                e.Handled = true;
                return;
            case Key.R when !control:
                CloseWith(CaptureAction.Recognize);
                e.Handled = true;
                return;
        }

        base.OnKeyDown(e);
    }

    private void OnTrimPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var bounds = TrimTrack.Bounds;
        var extent = _horizontal ? bounds.Width : bounds.Height;
        if (extent <= 0)
            return;

        var point = e.GetPosition(TrimTrack);
        var position = _horizontal ? point.X : point.Y;
        var leading = _trimTopFraction * extent;
        var trailing = _trimBottomFraction * extent;

        _draggingTop = Math.Abs(position - leading) <= Math.Abs(position - trailing);
        _dragging = true;
        e.Pointer.Capture(TrimTrack);
        ApplyTrimPointer(position, extent);
        e.Handled = true;
    }

    private void OnTrimPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging)
            return;

        var bounds = TrimTrack.Bounds;
        var point = e.GetPosition(TrimTrack);

        ApplyTrimPointer(
            _horizontal ? point.X : point.Y,
            _horizontal ? bounds.Width : bounds.Height);
    }

    private void OnTrimPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging)
            return;

        _dragging = false;
        e.Pointer.Capture(null);
    }

    private void OnTrimPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) =>
        _dragging = false;

    /// <summary>按拖动的绝对位置更新裁剪比例；extent 是轨道在裁剪方向上的长度。</summary>
    private void ApplyTrimPointer(double position, double extent)
    {
        if (extent <= 0)
            return;

        var fraction = Math.Clamp(position / extent, 0, 1);
        var minGap = Math.Min(0.5, MinimumHandleGap / extent);

        if (_draggingTop)
            _trimTopFraction = Math.Clamp(fraction, 0, _trimBottomFraction - minGap);
        else
            _trimBottomFraction = Math.Clamp(fraction, _trimTopFraction + minGap, 1);

        UpdateTrimVisual();
    }

    private void UpdateTrimVisual()
    {
        var width = TrimTrack.Bounds.Width;
        var height = TrimTrack.Bounds.Height;

        if (width > 0 && height > 0)
        {
            if (_horizontal)
            {
                // 横向：裁剪轴是左右，阴影和手柄都沿垂直方向铺满
                var left = _trimTopFraction * width;
                var right = _trimBottomFraction * width;

                LayoutShade(TrimTopShade, 0, 0, Math.Max(0, left), height);
                LayoutShade(TrimBottomShade, right, 0, Math.Max(0, width - right), height);
                LayoutHandle(TrimTopHandle, left, 0, 8, height, width);
                LayoutHandle(TrimBottomHandle, right, 0, 8, height, width);
            }
            else
            {
                // 纵向：裁剪轴是上下，阴影和手柄都沿水平方向铺满
                var top = _trimTopFraction * height;
                var bottom = _trimBottomFraction * height;

                LayoutShade(TrimTopShade, 0, 0, width, Math.Max(0, top));
                LayoutShade(TrimBottomShade, 0, bottom, width, Math.Max(0, height - bottom));
                LayoutHandle(TrimTopHandle, 0, top, width, 8, height);
                LayoutHandle(TrimBottomHandle, 0, bottom, width, 8, height);
            }
        }

        UpdateSizeText();
    }

    /// <summary>标题下的尺寸文字：按方向显示保留的宽高与两端裁剪量。</summary>
    private void UpdateSizeText()
    {
        if (_horizontal)
        {
            var trimmedWidth = Math.Max(
                1, _sourceWidth - TrimLeadingCount - TrimTrailingCount);

            var suffix = TrimLeadingCount > 0 || TrimTrailingCount > 0
                ? $"（原 {_sourceWidth}，左裁 {TrimLeadingCount} / 右裁 {TrimTrailingCount}）"
                : string.Empty;

            SizeText.Text = $"{trimmedWidth} × {_sourceHeight} px{suffix}";
            return;
        }

        var trimmedHeight = Math.Max(
            1, _sourceHeight - TrimLeadingCount - TrimTrailingCount);

        var horizontalSuffix = TrimLeadingCount > 0 || TrimTrailingCount > 0
            ? $"（原 {_sourceHeight}，上裁 {TrimLeadingCount} / 下裁 {TrimTrailingCount}）"
            : string.Empty;

        SizeText.Text = $"{_sourceWidth} × {trimmedHeight} px{horizontalSuffix}";
    }

    private static void LayoutShade(
        Border shade, double left, double top, double width, double height)
    {
        shade.Width = width;
        shade.Height = height;
        Canvas.SetLeft(shade, left);
        Canvas.SetTop(shade, top);
    }

    /// <summary>
    /// 定位手柄：纵向时手柄横跨整宽、按 top 定位；
    /// 横向时手柄纵跨整高、按 left 定位。
    /// </summary>
    private void LayoutHandle(
        Border handle,
        double left,
        double top,
        double width,
        double height,
        double trackExtent)
    {
        handle.Width = width;
        handle.Height = height;

        if (_horizontal)
        {
            // 横向：竖条手柄，沿 X 轴移动
            Canvas.SetLeft(
                handle, Math.Clamp(left - width / 2, 0, Math.Max(0, trackExtent - width)));
            Canvas.SetTop(handle, 0);
            return;
        }

        // 纵向：横条手柄，沿 Y 轴移动
        Canvas.SetLeft(handle, 0);
        Canvas.SetTop(
            handle, Math.Clamp(top - height / 2, 0, Math.Max(0, trackExtent - height)));
    }

    private void OnRecognizeClick(object? sender, RoutedEventArgs e) => CloseWith(CaptureAction.Recognize);

    /// <summary>标注时贴着预览区展开，不铺满整个屏幕。</summary>
    PixelRect IAnnotationImageHost.AnnotationImageRect
    {
        get
        {
            var scale = RenderScaling > 0 ? RenderScaling : 1;
            var origin = PreviewViewport.TranslatePoint(new Point(0, 0), this) ?? default;
            var size = PreviewViewport.Bounds.Size;

            if (size.Width <= 0 || size.Height <= 0)
                size = ClientSize;

            return new PixelRect(
                Position.X + (int)Math.Round(origin.X * scale),
                Position.Y + (int)Math.Round(origin.Y * scale),
                Math.Max(1, (int)Math.Round(size.Width * scale)),
                Math.Max(1, (int)Math.Round(size.Height * scale)));
        }
    }

    /// <summary>打开标注窗口，把结果合成回当前 PNG（尺寸不变，裁剪比例保持）。</summary>
    private async void OnAnnotateClick(object? sender, RoutedEventArgs e)
    {
        if (_png is not { Length: > 0 })
            return;

        var result = await ImageAnnotator.AnnotateAsync(this, _png);
        if (result is null)
            return;

        _png = result;

        using var stream = new MemoryStream(result);
        _bitmap?.Dispose();
        _bitmap = new Bitmap(stream);

        Preview.Source = _bitmap;
        TrimOverview.Source = _bitmap;

        var (width, height) = ImageSizeReader.Read(result);
        if (width > 0 && height > 0)
        {
            _sourceWidth = width;
            _sourceHeight = height;
        }

        UpdateTrimVisual();
    }

    private void OnCopyImageClick(object? sender, RoutedEventArgs e) => CloseWith(CaptureAction.CopyImage);

    private void OnSaveClick(object? sender, RoutedEventArgs e) => CloseWith(CaptureAction.Save);

    private void OnPinClick(object? sender, RoutedEventArgs e) => CloseWith(CaptureAction.Pin);

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    /// <summary>无边框窗口：标题行拖动整个面板。</summary>
    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void CloseWith(CaptureAction action)
    {
        Action = action;

        if (_png is { Length: > 0 })
        {
            OutputPng = ScrollImageTrimmer.TrimPng(
                _png, TrimLeadingCount, TrimTrailingCount, _horizontal);
        }

        Close();
    }
}
