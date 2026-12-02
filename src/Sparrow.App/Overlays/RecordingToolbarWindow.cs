using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;

namespace Sparrow.App.Overlays;

/// <summary>
/// 录制期间承载截图工具条的独立窗口。
///
/// 工具条和标注画布必须分属两个窗口：标注要被录进视频，工具条不能。
/// WDA_EXCLUDEFROMCAPTURE 只能按整个顶层窗口排除，所以这里把 ActionBar
/// 和它的浮层从 CaptureWindow 搬到这个窗口，再对窗口做捕获排除。
/// 窗口形态 / 捕获排除 / 输入区域裁剪（窗口区域只保留工具条/浮层本身，
/// 其余位置不参与命中测试）都在基类 <see cref="FloatingToolWindow"/>。
/// </summary>
internal sealed class RecordingToolbarWindow : FloatingToolWindow
{
    private readonly Canvas _canvas = new();
    private readonly List<Control> _controls;
    private readonly double _scale;
    private bool _dragging;
    private Control? _dragSource;
    private Point _dragStart;
    private double _dragStartLeft;
    private double _dragStartTop;

    protected override bool ExcludeFromCaptureOnOpen => true;
    protected override bool UseHitRegion => true;
    protected override double RegionScale => _scale > 0 ? _scale : 1;

    public RecordingToolbarWindow(
        IReadOnlyList<Control> controls,
        PixelPoint position,
        double scaling,
        double width,
        double height)
    {
        _controls = controls.ToList();
        _scale = scaling;

        Position = position;
        Width = width;
        Height = height;
        Content = _canvas;

        // 工具条的样式原本在 CaptureWindow.Window.Styles 里；搬到独立窗口后
        // 需要把这个共享样式文件也挂到本窗口，否则按钮图标/背景全部丢失。
        Styles.Add(new StyleInclude(new Uri("avares://Sparrow.App/"))
        {
            Source = new Uri("avares://Sparrow.App/Styles/CaptureToolbar.axaml")
        });

        // CaptureWindow.Window.Resources 里的紧凑滑块参数不会跟着控件搬过来。
        Resources["SliderHorizontalHeight"] = 16d;
        Resources["SliderHorizontalThumbWidth"] = 12d;
        Resources["SliderHorizontalThumbHeight"] = 12d;
        Resources["SliderThumbCornerRadius"] = new CornerRadius(6);
        Resources["SliderTrackThemeHeight"] = 3d;
        Resources["SliderPreContentMargin"] = new GridLength(4);
        Resources["SliderPostContentMargin"] = new GridLength(4);

        foreach (var control in _controls)
            _canvas.Children.Add(control);

        HitRegionControls = _controls;
    }

    /// <summary>工具条的坐标基准；浮层定位要跟着它走。</summary>
    public Canvas Canvas => _canvas;

    /// <summary>
    /// 从工具条拖拽把手开始拖动。工具条窗口本身是铺满虚拟屏幕的，
    /// 所以这里移动的是 Canvas.Left/Top，不是窗口位置。
    /// </summary>
    public void BeginToolbarDrag(PointerPressedEventArgs e)
    {
        var toolbar = _controls.FirstOrDefault();

        if (toolbar is null)
            return;

        _dragging = true;
        _dragStart = e.GetPosition(this);
        _dragStartLeft = Canvas.GetLeft(toolbar);
        _dragStartTop = Canvas.GetTop(toolbar);

        if (double.IsNaN(_dragStartLeft))
            _dragStartLeft = 0;

        if (double.IsNaN(_dragStartTop))
            _dragStartTop = 0;

        _dragSource = e.Source as Control;

        if (_dragSource is not null)
        {
            _dragSource.PointerMoved += OnDragMoved;
            _dragSource.PointerReleased += OnDragReleased;
            e.Pointer.Capture(_dragSource);
        }
    }

    private void OnDragMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging)
            return;

        var toolbar = _controls.FirstOrDefault();

        if (toolbar is null)
            return;

        var point = e.GetPosition(this);
        var size = toolbar.Bounds.Width > 0 && toolbar.Bounds.Height > 0
            ? toolbar.Bounds.Size
            : toolbar.DesiredSize;

        var maxLeft = Math.Max(0, Width - size.Width);
        var maxTop = Math.Max(0, Height - size.Height);

        var left = Math.Clamp(_dragStartLeft + (point.X - _dragStart.X), 0, maxLeft);
        var top = Math.Clamp(_dragStartTop + (point.Y - _dragStart.Y), 0, maxTop);

        Canvas.SetLeft(toolbar, left);
        Canvas.SetTop(toolbar, top);
        UpdateHitRegion();
        e.Handled = true;
    }

    private void OnDragReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging)
            return;

        _dragging = false;

        if (_dragSource is not null)
        {
            _dragSource.PointerMoved -= OnDragMoved;
            _dragSource.PointerReleased -= OnDragReleased;
            _dragSource = null;
        }

        e.Pointer.Capture(null);
        UpdateHitRegion();
        e.Handled = true;
    }
}
