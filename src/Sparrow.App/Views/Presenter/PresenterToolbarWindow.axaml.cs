using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Sparrow.App.Overlays;

namespace Sparrow.App.Views.Presenter;

/// <summary>
/// 演示白板的独立工具栏窗口。
///
/// 为什么单独开窗：墨迹窗口在「穿透」模式下带 <c>WS_EX_TRANSPARENT</c>，
/// 收不到鼠标；如果工具栏也画在里面，穿透后就再也点不到「退出」。
/// 独立窗口保持可点，是穿透模式唯一可靠的出口。
///
/// 窗口骨架（不抢焦点 / 输入区域裁剪）在基类 <see cref="FloatingToolWindow"/>：
/// 窗口按内容自适应大小（SizeToContent），命中区域跟随可见面板，
/// 空白不挡下层程序的点击（对应 snow-shot 的 inputRects + setMask）。
/// </summary>
public partial class PresenterToolbarWindow : FloatingToolWindow
{
    private const double InactiveOpacity = 0.55;

    /// <summary>窗口比内容大时空白必须裁掉命中，否则挡住下层程序的点击。</summary>
    protected override bool UseHitRegion => true;

    public PresenterToolbarWindow()
    {
        InitializeComponent();
        RequestedThemeVariant = ThemeVariant.Dark;
        SetTool(PresenterTool.Pen);

        // 只有可见面板参与命中：面板在窗口里水平居中，两侧空白不挡点击
        HitRegionControls = [Panel];
    }

    public event EventHandler? ClearRequested;

    public event EventHandler? UndoRequested;

    public event EventHandler? ThroughToggled;

    public event EventHandler? BoardRequested;

    public event EventHandler? LaserToggled;

    public event EventHandler<PresenterTool>? ToolSelected;

    public event EventHandler? CloseRequested;

    /// <summary>选了墨迹颜色（色板见 <see cref="InkColors"/>）。</summary>
    public event EventHandler<Avalonia.Media.Color>? InkColorSelected;

    /// <summary>选了墨迹粗细（档位见 <see cref="InkWidths"/>）。</summary>
    public event EventHandler<double>? InkWidthSelected;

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
        EllipseToolButton.Opacity = tool == PresenterTool.Ellipse ? 1 : InactiveOpacity;
        LineToolButton.Opacity = tool == PresenterTool.Line ? 1 : InactiveOpacity;
        ArrowToolButton.Opacity = tool == PresenterTool.Arrow ? 1 : InactiveOpacity;
        EraserToolButton.Opacity = tool == PresenterTool.Eraser ? 1 : InactiveOpacity;
        MarkerToolButton.Opacity = tool == PresenterTool.Marker ? 1 : InactiveOpacity;
    }

    /// <summary>演示墨迹颜色板（Tag → 颜色）。琥珀是默认，黑板配白、白板配黑。</summary>
    internal static readonly IReadOnlyDictionary<string, Avalonia.Media.Color> InkColors =
        new Dictionary<string, Avalonia.Media.Color>(StringComparer.Ordinal)
        {
            ["Amber"] = Avalonia.Media.Color.Parse("#E5A44C"),
            ["Red"] = Avalonia.Media.Color.Parse("#F04A4A"),
            ["Green"] = Avalonia.Media.Color.Parse("#7BD88F"),
            ["Blue"] = Avalonia.Media.Color.Parse("#61AFEF"),
            ["White"] = Avalonia.Media.Color.Parse("#FFFFFF"),
            ["Black"] = Avalonia.Media.Color.Parse("#1E2124")
        };

    /// <summary>粗细三档（px）。默认 6：远看可见（学 WinShun 的 kFirstPenWidth）。</summary>
    internal static readonly double[] InkWidths = [3, 6, 14];

    /// <summary>高亮当前颜色块，其余变淡。</summary>
    public void SetInkColor(Avalonia.Media.Color color)
    {
        foreach (var button in InkSwatchButtons)
        {
            var tag = (string)button.Tag!;
            button.Opacity = InkColors[tag] == color ? 1 : InactiveOpacity;
        }
    }

    /// <summary>高亮当前粗细档，其余变淡。</summary>
    public void SetInkWidth(double width)
    {
        WidthThin.Opacity = Math.Abs(width - 3) < 0.01 ? 1 : InactiveOpacity;
        WidthMedium.Opacity = Math.Abs(width - 6) < 0.01 ? 1 : InactiveOpacity;
        WidthThick.Opacity = Math.Abs(width - 14) < 0.01 ? 1 : InactiveOpacity;
    }

    private IEnumerable<Button> InkSwatchButtons
    {
        get
        {
            yield return SwatchAmber;
            yield return SwatchRed;
            yield return SwatchGreen;
            yield return SwatchBlue;
            yield return SwatchWhite;
            yield return SwatchBlack;
        }
    }

    private void OnInkSwatchClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && InkColors.TryGetValue(tag, out var color))
            InkColorSelected?.Invoke(this, color);
    }

    private void OnInkWidthClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && double.TryParse(tag, out var width))
            InkWidthSelected?.Invoke(this, width);
    }

    private void OnPenToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Pen);

    private void OnRectToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Rectangle);

    private void OnEllipseToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Ellipse);

    private void OnLineToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Line);

    private void OnArrowToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Arrow);

    private void OnEraserToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Eraser);

    private void OnMarkerToolClick(object? sender, RoutedEventArgs e) =>
        ToolSelected?.Invoke(this, PresenterTool.Marker);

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
