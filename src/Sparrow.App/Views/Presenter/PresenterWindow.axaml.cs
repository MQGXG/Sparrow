using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Sparrow.App.Views.Rendering;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Sparrow.App.Views.Presenter;

/// <summary>
/// 演示白板：覆盖一块屏幕的透明置顶窗口，直接在真实桌面上画墨迹。
///
/// 工具栏是独立窗口（<see cref="PresenterToolbarWindow"/>）：本窗口一旦进入
/// 穿透模式就收不到鼠标，工具栏必须留在外面，否则用户回不到绘制状态。
/// </summary>
/// <param name="resumeHotkeyText">
/// 「切回绘制」的全局热键文本（如 "Ctrl+Alt+D"）；空 = 用户解绑了热键，
/// 穿透提示只引导点工具栏。
/// </param>
public partial class PresenterWindow : Window
{
    private static readonly Color DefaultInkColor = Color.Parse("#E5A44C");

    /// <summary>首笔 6px：远看可见（学 WinShun 的 kFirstPenWidth 注释原话 "Seen from across a room"）。</summary>
    private const double DefaultInkWidth = 6;
    private const double EraseTolerance = 8;

    /// <summary>荧光笔参数：与截图的高亮工具同语义（宽 18 / 透明 0.4）——模型统一后行为也统一。</summary>
    private const double MarkerWidth = 18;
    private const double MarkerOpacity = 0.4;

    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int WsExLayered = 0x80000;

    private enum BoardKind
    {
        None,
        White,
        Black
    }

    private PresenterTool _tool = PresenterTool.Pen;
    private IAnnotation? _pending;
    private Point _start;
    private bool _drawing;
    private bool _clickThrough;
    private bool _laser;
    private BoardKind _board;
    private PresenterToolbarWindow? _toolbar;

    /// <summary>当前捕获指针的指针（Esc 取消笔画时要主动释放捕获）。</summary>
    private IPointer? _activePointer;

    /// <summary>撤销栈：跨屏共享（App 注入），单窗时私有。</summary>
    private readonly PresenterHistory _history;

    /// <summary>当前墨迹颜色/粗细（工具栏样式区选择，默认琥珀 6px）。</summary>
    private Color _inkColor = DefaultInkColor;
    private double _inkWidth = DefaultInkWidth;

    /// <summary>XAML 运行时加载器只认无参构造（AVLN3001）；实际逻辑走带参构造。</summary>
    public PresenterWindow()
        : this(null, null)
    {
    }

    internal PresenterWindow(string? resumeHotkeyText, PresenterHistory? history = null)
    {
        InitializeComponent();

        // 穿透后本窗口收不到鼠标，提示里写清楚「按什么键回来」；热键解绑时只引导工具栏
        if (!string.IsNullOrWhiteSpace(resumeHotkeyText))
            ThroughHintText.Text = $"穿透中：按 {resumeHotkeyText} 或点工具栏的「绘制」回来";

        // 跨屏共享撤销栈：App 注入同一实例；单窗/测试不注入时自建私有
        _history = history ?? new PresenterHistory();

        RequestedThemeVariant = ThemeVariant.Dark;

        KeyDown += OnKeyDown;
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += OnPointerCaptureLost;
        PointerExited += (_, _) => LaserDot.IsVisible = false;
    }

    /// <summary>铺满指定屏幕（含任务栏）；不传就用主屏。坐标按该屏的物理像素换算。</summary>
    public void ShowOn(Screen? screen = null)
    {
        if (screen is not null)
        {
            var scaling = screen.Scaling > 0 ? screen.Scaling : 1;

            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(screen.Bounds.X, screen.Bounds.Y);
            Width = screen.Bounds.Width / scaling;
            Height = screen.Bounds.Height / scaling;
        }

        Show();
        Activate();

        // 修改：工具栏只建一次。原来每次 ShowOn 都 new 一个，隐藏复用路径会原地
        // 叠一条新的、旧的永远不 Close（窗口泄漏），而且工具栏是独立窗口，
        // 主窗口 Hide 不会带着它一起消失。
        var toolbar = EnsureToolbar();

        // 以 owned 窗口显示：所有者（铺满屏幕的墨迹窗口）永远在它下面，
        // 之后任何激活/重绘都不会把工具栏压下去——被压住时整条都点不到。
        toolbar.Show(this);
        toolbar.SetTool(_tool);
        toolbar.SetInkColor(_inkColor);
        toolbar.SetInkWidth(_inkWidth);
        PositionToolbar();

        // SizeToContent 首次量测完成后再校一次居中
        _toolbar?.LayoutUpdated -= OnToolbarLayoutMeasured;
        if (_toolbar is not null)
            _toolbar.LayoutUpdated += OnToolbarLayoutMeasured;
        PositionToolbar();
    }

    /// <summary>创建并接线工具栏（只建一次）；测试也可直接调用。</summary>
    internal PresenterToolbarWindow EnsureToolbar()
    {
        if (_toolbar is not null)
            return _toolbar;

        var toolbar = new PresenterToolbarWindow();
        toolbar.ClearRequested += (_, _) => ClearInk();
        toolbar.UndoRequested += (_, _) => Undo();
        toolbar.ThroughToggled += (_, _) => SetClickThrough(!_clickThrough);
        toolbar.BoardRequested += (_, _) => CycleBoard();
        toolbar.LaserToggled += (_, _) => ToggleLaser();
        toolbar.ToolSelected += (_, tool) => SetTool(tool);
        toolbar.CloseRequested += (_, _) => Close();
        toolbar.InkColorSelected += (_, color) => SetInkStyle(color, _inkWidth);
        toolbar.InkWidthSelected += (_, width) => SetInkStyle(_inkColor, width);
        toolbar.Closed += (_, _) =>
        {
            if (ReferenceEquals(_toolbar, toolbar))
                _toolbar = null;
        };

        _toolbar = toolbar;
        return toolbar;
    }

    /// <summary>工具栏当前是否可见（测试用）。</summary>
    internal bool ToolbarVisible => _toolbar?.IsVisible == true;

    /// <summary>工具栏的所有者（测试用）：必须是主窗口，否则会被墨迹窗口压住。</summary>
    internal WindowBase? ToolbarOwner => _toolbar?.Owner;

    /// <summary>
    /// 收起整个演示：工具栏是独立窗口，必须显式 Hide，
    /// 否则主窗口隐藏后它会留在屏幕上，下一次打开又会再建一条。
    /// </summary>
    internal void HidePresenter()
    {
        _toolbar?.Hide();
        Hide();
    }

    /// <summary>当前墨迹条数，供测试判断撤销/清空是否生效。</summary>
    internal int StrokeCount => InkLayer.Strokes.Count;

    /// <summary>当前是否处于穿透模式。</summary>
    internal bool ClickThrough => _clickThrough;

    /// <summary>激光笔是否打开。</summary>
    internal bool LaserEnabled => _laser;

    /// <summary>当前是否有底色（白板或黑板）。</summary>
    internal bool BoardVisible => _board != BoardKind.None;

    /// <summary>当前工具。</summary>
    internal PresenterTool Tool => _tool;

    /// <summary>
    /// 切换 <c>WS_EX_TRANSPARENT</c>：开后鼠标事件落到下面的程序，
    /// 墨迹仍留在屏幕上；再关掉即可继续画。
    /// </summary>
    internal void SetClickThrough(bool through)
    {
        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

        if (handle != IntPtr.Zero)
        {
            var style = GetWindowLong(handle, GwlExStyle);
            var next = through
                ? style | WsExTransparent | WsExLayered
                : style & ~WsExTransparent;

            SetWindowLong(handle, GwlExStyle, next);
        }

        _clickThrough = through;
        ThroughHint.IsVisible = through;
        _toolbar?.SetThrough(through);

        // 穿透后墨迹窗口仍是最顶层，把工具栏提上来，避免被它压住
        if (through)
            _toolbar?.Activate();
    }

    /// <summary>工具栏贴在屏幕顶部居中；主窗口位置固定，只在显示时定位一次。</summary>
    private void PositionToolbar()
    {
        if (_toolbar is null)
            return;

        var scale = _toolbar.RenderScaling > 0 ? _toolbar.RenderScaling : 1;

        // SizeToContent 后 Width 属性是 NaN：用布局后的实际宽度
        var widthDip = _toolbar.Bounds.Width > 0
            ? _toolbar.Bounds.Width
            : _toolbar.DesiredSize.Width;
        var width = (int)(widthDip * scale);
        var left = Position.X + (int)((Bounds.Width * RenderScaling - width) / 2);
        var top = Position.Y + (int)(16 * scale);

        _toolbar.Position = new PixelPoint(left, top);
    }

    /// <summary>SizeToContent 的首次量测完成后再校一次居中（Show 时 Bounds 还没出来）。</summary>
    private void OnToolbarLayoutMeasured(object? sender, EventArgs e)
    {
        if (_toolbar is not { Bounds.Width: > 0 })
            return;

        _toolbar.LayoutUpdated -= OnToolbarLayoutMeasured;
        PositionToolbar();
    }

    protected override void OnClosed(EventArgs e)
    {
        _toolbar?.Close();
        _toolbar = null;
        base.OnClosed(e);
    }

    private void SetTool(PresenterTool tool)
    {
        _tool = tool;
        _toolbar?.SetTool(tool);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_clickThrough || _laser || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        var point = e.GetPosition(this);
        _start = point;

        if (_tool == PresenterTool.Eraser)
        {
            EraseAt(point);
            _drawing = true;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        // 【修改点】模型统一：演示笔画 = 截图标注的 IAnnotation（一处定义、
        // AnnotationPainter 一处渲染）。椭圆/直线由此免费获得。
        _pending = _tool switch
        {
            PresenterTool.Rectangle => new ShapeAnnotation(
                new Rect(point, point), _inkColor.ToUInt32(), _inkWidth, Ellipse: false),
            PresenterTool.Ellipse => new ShapeAnnotation(
                new Rect(point, point), _inkColor.ToUInt32(), _inkWidth, Ellipse: true),
            PresenterTool.Arrow => new ArrowAnnotation(
                point, point, _inkColor.ToUInt32(), _inkWidth),
            PresenterTool.Line => new LineAnnotation(
                point, point, _inkColor.ToUInt32(), _inkWidth),
            PresenterTool.Marker => new PenAnnotation(
                [point], _inkColor.ToUInt32(), MarkerWidth, MarkerOpacity),
            _ => new PenAnnotation([point], _inkColor.ToUInt32(), _inkWidth)
        };

        InkLayer.SetPending(_pending);
        _drawing = true;
        _activePointer = e.Pointer;

        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_laser)
        {
            var position = e.GetPosition(this);
            Canvas.SetLeft(LaserDot, position.X - LaserDot.Width / 2);
            Canvas.SetTop(LaserDot, position.Y - LaserDot.Height / 2);
            LaserDot.IsVisible = true;
            // 【修改点】渐隐尾迹（学 WinShun）：移动时喂点，不动时只留圆点
            LaserTrail.AddPoint(position);
            e.Handled = true;
            return;
        }

        if (!_drawing)
            return;

        var point = e.GetPosition(this);

        if (_tool == PresenterTool.Eraser)
        {
            EraseAt(point);
            e.Handled = true;
            return;
        }

        _pending = _pending switch
        {
            ShapeAnnotation shape => shape with { Rect = Normalize(_start, point) },
            ArrowAnnotation arrow => arrow with { To = point },
            LineAnnotation line => line with { To = point },
            PenAnnotation pen => pen with { Points = [.. pen.Points, point] },
            _ => _pending
        };

        InkLayer.SetPending(_pending);
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_drawing)
            return;

        if (_tool != PresenterTool.Eraser && _pending is { } stroke && IsMeaningful(stroke))
        {
            InkLayer.Add(stroke);
            _history.PushAdd(this, stroke);
        }

        InkLayer.SetPending(null);
        _pending = null;
        _drawing = false;
        _activePointer = null;

        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        InkLayer.SetPending(null);
        _pending = null;
        _drawing = false;
        _activePointer = null;
    }

    /// <summary>单击产生的单点、零尺寸形状没有意义，不记录。</summary>
    private static bool IsMeaningful(IAnnotation annotation) => annotation switch
    {
        PenAnnotation pen => pen.Points.Count > 1,
        ShapeAnnotation shape => shape.Rect.Width > 2 && shape.Rect.Height > 2,
        ArrowAnnotation arrow => Distance(arrow.From, arrow.To) > 2,
        LineAnnotation line => Distance(line.From, line.To) > 2,
        _ => true
    };

    private static Rect Normalize(Point a, Point b) => new(
        Math.Min(a.X, b.X),
        Math.Min(a.Y, b.Y),
        Math.Abs(a.X - b.X),
        Math.Abs(a.Y - b.Y));

    private static double Distance(Point a, Point b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>橡皮：删除指针下最上面的一条，并记进撤销栈。命中规则与截图选中共享。</summary>
    private void EraseAt(Point point)
    {
        var strokes = InkLayer.Strokes;

        for (var index = strokes.Count - 1; index >= 0; index--)
        {
            var stroke = strokes[index];

            if (!AnnotationHitTest.Hit(stroke, point))
                continue;

            InkLayer.Remove(stroke);
            _history.PushErase(this, stroke);
            return;
        }
    }

    internal void Undo() => _history.Undo();

    internal void Redo() => _history.Redo();

    /// <summary>共享撤销栈的应用入口：从对应窗口的墨迹层删除一笔。</summary>
    internal void RemoveStroke(IAnnotation annotation) => InkLayer.Remove(annotation);

    /// <summary>共享撤销栈的应用入口：往对应窗口的墨迹层恢复一笔。</summary>
    internal void AddStroke(IAnnotation annotation) => InkLayer.Add(annotation);

    internal void ClearInk()
    {
        InkLayer.Clear();
        // 本屏条目不可恢复；其他屏的撤销能力不受影响（对齐原独立栈语义）
        _history.RemoveOwner(this);
        _pending = null;
        _drawing = false;
    }

    /// <summary>透明 → 白板 → 黑板 → 透明。</summary>
    private void CycleBoard() =>
        SetBoard(_board switch
        {
            BoardKind.None => BoardKind.White,
            BoardKind.White => BoardKind.Black,
            _ => BoardKind.None
        });

    private void SetBoard(BoardKind kind)
    {
        _board = kind;

        BoardLayer.IsVisible = kind != BoardKind.None;
        BoardLayer.Fill = kind switch
        {
            BoardKind.White => Brushes.White,
            BoardKind.Black => Brushes.Black,
            _ => null
        };

        _toolbar?.SetBoard(kind switch
        {
            BoardKind.White => "白板",
            BoardKind.Black => "黑板",
            _ => "透明"
        });
    }

    private void ToggleLaser()
    {
        _laser = !_laser;
        LaserDot.IsVisible = false;
        LaserTrail.SetActive(_laser);
        _toolbar?.SetLaser(_laser);
    }

    /// <summary>
    /// Esc 的阶梯回退（学 WinShun 的 backStep）：一次只退一层，永不直接退出、
    /// 永不丢已画墨迹——误按 Esc 的代价从「全部丢弃」变成「退一步」。
    /// 完整退出只能走热键 / 工具栏 ✕（WinShun 同款语义）。
    ///
    /// 阶梯：正在画 → 丢弃当前笔画；激光笔开 → 关激光；有底色 → 关板；
    /// 透明绘制态 → 进穿透（穿透态收不到键盘，Esc 到此为止）。
    /// </summary>
    private void BackStep()
    {
        if (_drawing)
        {
            // 正在画的笔画收掉（不进墨迹、不进撤销栈）。
            // 必须同时释放指针捕获：否则松手事件路由不到，后续点击会被吞一次。
            InkLayer.SetPending(null);
            _pending = null;
            _drawing = false;
            _activePointer?.Capture(null);
            _activePointer = null;
            return;
        }

        if (_laser)
        {
            ToggleLaser();
            return;
        }

        if (_board != BoardKind.None)
        {
            SetBoard(BoardKind.None);
            return;
        }

        if (!_clickThrough)
            SetClickThrough(true);
    }

    /// <summary>当前墨迹颜色（测试断言用）。</summary>
    internal Color InkColor => _inkColor;

    /// <summary>当前墨迹粗细（测试断言用）。</summary>
    internal double InkWidth => _inkWidth;

    /// <summary>工具栏样式区选中后的落点：更新后续笔画的颜色/粗细。</summary>
    internal void SetInkStyle(Color color, double width)
    {
        _inkColor = color;
        _inkWidth = width;
        _toolbar?.SetInkColor(color);
        _toolbar?.SetInkWidth(width);
    }

    /// <summary>
    /// 从隐藏复用前复位到「干净开始」：墨迹清空、板透明、非穿透、激光关、回画笔。
    /// 演示墨迹是一次性的（对齐 WinShun：重开后无墨迹、不导出）。
    /// </summary>
    internal void ResetForReopen()
    {
        ClearInk();
        SetBoard(BoardKind.None);
        SetClickThrough(false);
        _laser = false;
        _toolbar?.SetLaser(false);
        _tool = PresenterTool.Pen;
        _toolbar?.SetTool(PresenterTool.Pen);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                BackStep();
                break;

            case Key.Delete:
                e.Handled = true;
                ClearInk();
                break;

            case Key.X:
                e.Handled = true;
                SetClickThrough(!_clickThrough);
                break;

            case Key.W:
                e.Handled = true;
                SetBoard(_board == BoardKind.White ? BoardKind.None : BoardKind.White);
                break;

            case Key.K:
                e.Handled = true;
                SetBoard(_board == BoardKind.Black ? BoardKind.None : BoardKind.Black);
                break;

            case Key.L:
                e.Handled = true;
                ToggleLaser();
                break;

            case Key.D1:
                e.Handled = true;
                SetTool(PresenterTool.Pen);
                break;

            case Key.D2:
                e.Handled = true;
                SetTool(PresenterTool.Rectangle);
                break;

            case Key.D3:
                e.Handled = true;
                SetTool(PresenterTool.Arrow);
                break;

            case Key.D4:
                e.Handled = true;
                SetTool(PresenterTool.Eraser);
                break;

            case Key.D5:
                e.Handled = true;
                SetTool(PresenterTool.Marker);
                break;

            case Key.D6:
                e.Handled = true;
                SetTool(PresenterTool.Ellipse);
                break;

            case Key.D7:
                e.Handled = true;
                SetTool(PresenterTool.Line);
                break;

            case Key.Z when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                e.Handled = true;
                Undo();
                break;

            case Key.Y when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                e.Handled = true;
                Redo();
                break;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
