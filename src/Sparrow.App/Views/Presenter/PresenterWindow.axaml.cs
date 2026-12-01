using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Sparrow.App.Views.Presenter;

/// <summary>
/// 演示白板：覆盖一块屏幕的透明置顶窗口，直接在真实桌面上画墨迹。
///
/// 工具栏是独立窗口（<see cref="PresenterToolbarWindow"/>）：本窗口一旦进入
/// 穿透模式就收不到鼠标，工具栏必须留在外面，否则用户回不到绘制状态。
/// </summary>
public partial class PresenterWindow : Window
{
    private static readonly Color InkColor = Color.Parse("#E5A44C");
    private const double InkWidth = 3;
    private const double EraseTolerance = 8;

    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int WsExLayered = 0x80000;

    private enum BoardKind
    {
        None,
        White,
        Black
    }

    private readonly Stack<(HistoryKind Kind, PresenterStroke Stroke)> _undo = new();
    private readonly Stack<(HistoryKind Kind, PresenterStroke Stroke)> _redo = new();

    private PresenterTool _tool = PresenterTool.Pen;
    private PresenterStroke? _pending;
    private Point _start;
    private bool _drawing;
    private bool _clickThrough;
    private bool _laser;
    private BoardKind _board;
    private PresenterToolbarWindow? _toolbar;

    public PresenterWindow()
    {
        InitializeComponent();

        RequestedThemeVariant = ThemeVariant.Dark;

        KeyDown += OnKeyDown;
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += OnPointerCaptureLost;
        PointerExited += (_, _) => LaserDot.IsVisible = false;
    }

    private enum HistoryKind
    {
        Add,
        Erase
    }

    /// <summary>铺满指定屏幕（含任务栏）；不传就用主屏。坐标按该屏的物理像素换算。</summary>
    public void ShowOn(Screen? screen = null)
    {
        screen ??= Screens.Primary;

        if (screen is null)
        {
            Show();
            Activate();
            return;
        }

        var scaling = screen.Scaling > 0 ? screen.Scaling : 1;

        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(screen.Bounds.X, screen.Bounds.Y);
        Width = screen.Bounds.Width / scaling;
        Height = screen.Bounds.Height / scaling;

        Show();
        Activate();

        _toolbar = new PresenterToolbarWindow();
        _toolbar.ClearRequested += (_, _) => ClearInk();
        _toolbar.UndoRequested += (_, _) => Undo();
        _toolbar.ThroughToggled += (_, _) => SetClickThrough(!_clickThrough);
        _toolbar.BoardRequested += (_, _) => CycleBoard();
        _toolbar.LaserToggled += (_, _) => ToggleLaser();
        _toolbar.ToolSelected += (_, tool) => SetTool(tool);
        _toolbar.CloseRequested += (_, _) => Close();
        _toolbar.Show();
        _toolbar.SetTool(_tool);
        PositionToolbar();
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
        var width = (int)(_toolbar.Width * scale);
        var left = Position.X + (int)((Bounds.Width * RenderScaling - width) / 2);
        var top = Position.Y + (int)(16 * scale);

        _toolbar.Position = new PixelPoint(left, top);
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

        _pending = _tool switch
        {
            PresenterTool.Rectangle => new RectStroke(new Rect(point, point), InkColor, InkWidth),
            PresenterTool.Arrow => new ArrowStroke(point, point, InkColor, InkWidth),
            _ => new PenStroke([point], InkColor, InkWidth)
        };

        InkLayer.SetPending(_pending);
        _drawing = true;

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
            RectStroke rect => rect with { Bounds = Normalize(_start, point) },
            ArrowStroke arrow => arrow with { End = point },
            PenStroke pen => pen with { Points = [.. pen.Points, point] },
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
            _undo.Push((HistoryKind.Add, stroke));
            _redo.Clear();
        }

        InkLayer.SetPending(null);
        _pending = null;
        _drawing = false;

        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        InkLayer.SetPending(null);
        _pending = null;
        _drawing = false;
    }

    /// <summary>单击产生的单点、零尺寸矩形没有意义，不记录。</summary>
    private static bool IsMeaningful(PresenterStroke stroke) => stroke switch
    {
        PenStroke pen => pen.Points.Count > 1,
        RectStroke rect => rect.Bounds.Width > 2 && rect.Bounds.Height > 2,
        ArrowStroke arrow => Distance(arrow.Start, arrow.End) > 2,
        _ => true
    };

    private static Rect Normalize(Point a, Point b) => new(
        Math.Min(a.X, b.X),
        Math.Min(a.Y, b.Y),
        Math.Abs(a.X - b.X),
        Math.Abs(a.Y - b.Y));

    private static double Distance(Point a, Point b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>橡皮：删除指针下最上面的一条，并记进撤销栈。</summary>
    private void EraseAt(Point point)
    {
        var strokes = InkLayer.Strokes;

        for (var index = strokes.Count - 1; index >= 0; index--)
        {
            var stroke = strokes[index];

            if (!stroke.HitTest(point, EraseTolerance))
                continue;

            InkLayer.Remove(stroke);
            _undo.Push((HistoryKind.Erase, stroke));
            _redo.Clear();
            return;
        }
    }

    internal void Undo()
    {
        if (_undo.Count == 0)
            return;

        var (kind, stroke) = _undo.Pop();

        if (kind == HistoryKind.Add)
            InkLayer.Remove(stroke);
        else
            InkLayer.Add(stroke);

        _redo.Push((kind, stroke));
    }

    internal void Redo()
    {
        if (_redo.Count == 0)
            return;

        var (kind, stroke) = _redo.Pop();

        if (kind == HistoryKind.Add)
            InkLayer.Add(stroke);
        else
            InkLayer.Remove(stroke);

        _undo.Push((kind, stroke));
    }

    internal void ClearInk()
    {
        InkLayer.Clear();
        _undo.Clear();
        _redo.Clear();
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
        _toolbar?.SetLaser(_laser);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                Close();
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
