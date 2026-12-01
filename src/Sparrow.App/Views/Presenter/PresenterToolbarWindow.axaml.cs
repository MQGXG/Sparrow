using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;

namespace Sparrow.App.Views.Presenter;

/// <summary>
/// 演示白板的独立工具栏窗口。
///
/// 为什么单独开窗：墨迹窗口在「穿透」模式下带 <c>WS_EX_TRANSPARENT</c>，
/// 收不到鼠标；如果工具栏也画在里面，穿透后就再也点不到「退出」。
/// 独立窗口保持可点，是穿透模式唯一可靠的出口。
/// </summary>
public partial class PresenterToolbarWindow : Window
{
    private const double InactiveOpacity = 0.55;

    public PresenterToolbarWindow()
    {
        InitializeComponent();
        RequestedThemeVariant = ThemeVariant.Dark;
        SetTool(PresenterTool.Pen);
    }

    public event EventHandler? ClearRequested;

    public event EventHandler? UndoRequested;

    public event EventHandler? ThroughToggled;

    public event EventHandler? BoardRequested;

    public event EventHandler? LaserToggled;

    public event EventHandler<PresenterTool>? ToolSelected;

    public event EventHandler? CloseRequested;

    /// <summary>穿透状态变化时更新按钮文字，让「现在能不能画」一眼可见。</summary>
    public void SetThrough(bool through) =>
        ThroughLabel.Text = through ? "绘制" : "穿透";

    /// <summary>当前底色：透明 / 白板 / 黑板。</summary>
    public void SetBoard(string label) => BoardLabel.Text = label;

    /// <summary>激光笔开关。</summary>
    public void SetLaser(bool on) => LaserLabel.Text = on ? "激光开" : "激光";

    /// <summary>高亮当前工具，其余按钮变淡。</summary>
    public void SetTool(PresenterTool tool)
    {
        PenToolButton.Opacity = tool == PresenterTool.Pen ? 1 : InactiveOpacity;
        RectToolButton.Opacity = tool == PresenterTool.Rectangle ? 1 : InactiveOpacity;
        ArrowToolButton.Opacity = tool == PresenterTool.Arrow ? 1 : InactiveOpacity;
        EraserToolButton.Opacity = tool == PresenterTool.Eraser ? 1 : InactiveOpacity;
    }

    private void OnPenToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Pen);

    private void OnRectToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Rectangle);

    private void OnArrowToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Arrow);

    private void OnEraserToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Eraser);

    private void OnClearClick(object? sender, RoutedEventArgs e) =>
        ClearRequested?.Invoke(this, EventArgs.Empty);

    private void OnUndoClick(object? sender, RoutedEventArgs e) =>
        UndoRequested?.Invoke(this, EventArgs.Empty);

    private void OnBoardClick(object? sender, RoutedEventArgs e) =>
        BoardRequested?.Invoke(this, EventArgs.Empty);

    private void OnLaserClick(object? sender, RoutedEventArgs e) =>
        LaserToggled?.Invoke(this, EventArgs.Empty);

    private void OnThroughClick(object? sender, RoutedEventArgs e) =>
        ThroughToggled?.Invoke(this, EventArgs.Empty);

    private void OnCloseClick(object? sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);
}
