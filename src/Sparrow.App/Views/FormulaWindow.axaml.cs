using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Sparrow.App.Services;
using Sparrow.App.Views.Capture;

namespace Sparrow.App.Views;

/// <summary>
/// 公式识别窗口：左边是截图里的原公式，右边是可编辑的 LaTeX 和实时渲染。
///
/// 置信度低于 <see cref="CaptureFormulaResult.LowConfidence"/> 时只提示核对，
/// 不阻止复制——模型 84% 的正确率意味着「看得到、改得动」比「自动判错」更有用。
/// </summary>
public partial class FormulaWindow : Window
{
    private bool _notified;

    public FormulaWindow()
    {
        InitializeComponent();
        KeyDown += OnWindowKeyDown;

        // 选项文案与转换规则同源：两处各自维护会漂移
        FormatBox.ItemsSource = FormulaCopyFormatter.Labels;
        FormatBox.SelectedIndex = 0;
    }

    /// <summary>宿主注入的复制入口；窗口不直接碰剪贴板。</summary>
    public Action<string>? CopyText { get; set; }

    /// <param name="png">截图选区，用来对照。</param>
    /// <param name="latex">插件已规范化的 LaTeX。</param>
    /// <param name="score">每个 token 概率的几何平均，0…1。</param>
    public FormulaWindow(byte[] png, string latex, float score) : this()
    {
        using (var stream = new MemoryStream(png))
            SourceImage.Source = new Bitmap(stream);

        LatexBox.Text = latex;
        Apply(latex);
        ShowConfidence(score);
    }

    private void OnLatexChanged(object? sender, TextChangedEventArgs e) =>
        Apply(LatexBox.Text ?? string.Empty);

    /// <summary>编辑框与渲染保持同步；渲染失败时在不抢位的位置说明原因。</summary>
    private void Apply(string latex)
    {
        FormulaView.LaTeX = latex;

        var error = FormulaView.ErrorMessage;
        var hasError = !string.IsNullOrEmpty(error);
        ErrorText.IsVisible = hasError;
        ErrorText.Text = hasError ? error : string.Empty;
    }

    private void ShowConfidence(float score)
    {
        if (score <= 0)
        {
            ConfidenceText.Text = string.Empty;
            return;
        }

        ConfidenceText.Text = score < CaptureFormulaResult.LowConfidence
            ? $"置信度 {score:P0}，建议对照左图核对"
            : $"置信度 {score:P0}";

        if (score < CaptureFormulaResult.LowConfidence)
            ConfidenceText.Foreground = new Avalonia.Media.SolidColorBrush(
                Avalonia.Media.Color.Parse("#E5A44C"));
    }

    /// <summary>当前复制格式；下拉框顺序见 <see cref="FormulaCopyFormatter.Labels"/>。</summary>
    private FormulaCopyFormat CurrentFormat => (FormulaCopyFormat)Math.Max(0, FormatBox.SelectedIndex);

    private void OnFormatChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (CopyButton is not null)
            CopyButton.Content = FormulaCopyFormatter.ButtonLabel(CurrentFormat);
    }

    private void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        var source = LatexBox.Text ?? string.Empty;

        if (string.IsNullOrWhiteSpace(source))
            return;

        var result = FormulaCopyFormatter.Format(source, CurrentFormat);
        CopyText?.Invoke(result.Text);

        // 回退到 LaTeX 时不阻止复制，但要说明「为什么粘到 Word 是文本」
        ShowCopyNotice(result.FellBack ? FormulaCopyFormatter.WordFallbackNotice : null);

        if (_notified)
            return;

        _notified = true;
        var original = CopyButton.Content;
        CopyButton.Content = "已复制";
        _ = DispatcherTimer.RunOnce(
            () => CopyButton.Content = original,
            TimeSpan.FromSeconds(1.2));
    }

    /// <summary>底栏提示：4 秒后自动消失；空值表示只清掉不重开计时。</summary>
    private void ShowCopyNotice(string? message)
    {
        CopyNoticeText.Text = message ?? string.Empty;
        CopyNoticeText.IsVisible = !string.IsNullOrEmpty(message);

        if (message is null)
            return;

        _ = DispatcherTimer.RunOnce(() =>
        {
            CopyNoticeText.IsVisible = false;
            CopyNoticeText.Text = string.Empty;
        }, TimeSpan.FromSeconds(4));
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
