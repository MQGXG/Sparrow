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
/// 演示白板（最小版本）：覆盖一块屏幕的透明置顶窗口，直接在真实桌面上画墨迹。
///
/// 这一版只做「画笔 + 清空 + 退出」，用来验证透明置顶窗口与实时绘制；
/// 穿透、白板底色、激光笔、多屏和独立工具栏在后续迭代里接。
/// </summary>
public partial class PresenterWindow : Window
{
    private static readonly IBrush InkBrush = new SolidColorBrush(Color.Parse("#E5A44C"));
    private const double InkWidth = 3;

    private Polyline? _pending;
    private bool _drawing;

    public PresenterWindow()
    {
        InitializeComponent();

        RequestedThemeVariant = ThemeVariant.Dark;

        KeyDown += OnKeyDown;
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += OnPointerCaptureLost;
    }

    /// <summary>铺满指定屏幕（含任务栏），坐标按该屏的物理像素换算。</summary>
    public void ShowOn(Screen screen)
    {
        var scaling = screen.Scaling > 0 ? screen.Scaling : 1;

        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(screen.Bounds.X, screen.Bounds.Y);
        Width = screen.Bounds.Width / scaling;
        Height = screen.Bounds.Height / scaling;

        Show();
        Activate();
    }

    /// <summary>当前墨迹条数，供测试和控制器判断是否需要清空。</summary>
    internal int StrokeCount => InkLayer.Children.Count;

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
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
        _drawing = false;
        _pending = null;
    }

    private void OnClearClick(object? sender, RoutedEventArgs e) => ClearInk();

    internal void ClearInk()
    {
        InkLayer.Children.Clear();
        _pending = null;
        _drawing = false;
    }

    private void OnThroughClick(object? sender, RoutedEventArgs e) =>
        // 穿透在下一轮接：需要独立工具栏或全局热键，否则回不来。
        Toolbar.IsVisible = !Toolbar.IsVisible;

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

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
        }
    }
}
