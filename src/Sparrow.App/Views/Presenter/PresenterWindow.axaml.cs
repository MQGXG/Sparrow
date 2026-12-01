using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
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
///
/// 当前只做「画笔 + 清空 + 穿透 + 退出」；白板底色、激光笔、多屏在后续迭代。
/// </summary>
public partial class PresenterWindow : Window
{
    private static readonly IBrush InkBrush = new SolidColorBrush(Color.Parse("#E5A44C"));
    private const double InkWidth = 3;

    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int WsExLayered = 0x80000;

    private Polyline? _pending;
    private bool _drawing;
    private bool _clickThrough;
    private bool _laser;
    private BoardKind _board;
    private PresenterToolbarWindow? _toolbar;

    private readonly Stack<Polyline> _undo = new();
    private readonly Stack<Polyline> _redo = new();

    private enum BoardKind
    {
        None,
        White,
        Black
    }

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
        _toolbar.CloseRequested += (_, _) => Close();
        _toolbar.Show();
        PositionToolbar();
    }

    /// <summary>当前墨迹条数，供测试和控制器判断是否需要清空。</summary>
    internal int StrokeCount => InkLayer.Children.Count;

    /// <summary>当前是否处于穿透模式。</summary>
    internal bool ClickThrough => _clickThrough;

    /// <summary>激光笔是否打开。</summary>
    internal bool LaserEnabled => _laser;

    /// <summary>当前是否有底色（白板或黑板）。</summary>
    internal bool BoardVisible => _board != BoardKind.None;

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

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_clickThrough || _laser || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        _pending = new Polyline
        {
            Stroke = InkBrush,
            StrokeThickness = InkWidth,
            StrokeJoin = PenLineJoin.Round,
            StrokeLineCap = PenLineCap.Round
        };

        InkLayer.Children.Add(_pending);
        _pending.Points!.Add(e.GetPosition(InkLayer));
        _drawing = true;

        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_laser)
        {
            var point = e.GetPosition(this);
            Canvas.SetLeft(LaserDot, point.X - LaserDot.Width / 2);
            Canvas.SetTop(LaserDot, point.Y - LaserDot.Height / 2);
            LaserDot.IsVisible = true;
            e.Handled = true;
            return;
        }

        if (!_drawing || _pending?.Points is null)
            return;

        _pending.Points.Add(e.GetPosition(InkLayer));
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_drawing)
            return;

        EndStroke();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndStroke();

    private void EndStroke()
    {
        if (_pending is not null)
        {
            // 单击（只有一个点）画不出线，直接撤掉
            if (_pending.Points is { Count: > 1 })
            {
                _undo.Push(_pending);
                _redo.Clear();
            }
            else
            {
                InkLayer.Children.Remove(_pending);
            }
        }

        _drawing = false;
        _pending = null;
    }

    /// <summary>撤销最后一条墨迹；被撤销的线条进重做栈。</summary>
    internal void Undo()
    {
        if (_undo.Count == 0)
            return;

        var line = _undo.Pop();
        InkLayer.Children.Remove(line);
        _redo.Push(line);
    }

    /// <summary>重做最近撤销的一条。</summary>
    internal void Redo()
    {
        if (_redo.Count == 0)
            return;

        var line = _redo.Pop();
        InkLayer.Children.Add(line);
        _undo.Push(line);
    }

    internal void ClearInk()
    {
        InkLayer.Children.Clear();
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
