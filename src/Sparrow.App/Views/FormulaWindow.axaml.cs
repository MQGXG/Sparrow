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

    /// <summary>当前复制格式；Word 用 MathML，失败时回退 LaTeX。</summary>
    private string CurrentFormat => FormatBox.SelectedIndex switch
    {
        1 => "markdown",
        2 => "word",
        _ => "latex"
    };

    /// <summary>把编辑框里的 LaTeX 按当前格式转换再交给宿主复制。</summary>
    private string ConvertForOutput(string latex) => CurrentFormat switch
    {
        "markdown" => $"$$\n{latex}\n$$",
        "word" => FormulaMathML.Convert(latex) ?? latex,
        _ => latex
    };

    private void OnFormatChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (CopyButton is not null)
            CopyButton.Content = CurrentFormat switch
            {
                "markdown" => "复制 Markdown",
                "word" => "复制 Word",
                _ => "复制 LaTeX"
            };
    }

    private void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        var source = LatexBox.Text ?? string.Empty;

        if (string.IsNullOrWhiteSpace(source))
            return;

        CopyText?.Invoke(ConvertForOutput(source));

        if (_notified)
            return;

        _notified = true;
        var original = CopyButton.Content;
        CopyButton.Content = "已复制";
        _ = DispatcherTimer.RunOnce(
            () => CopyButton.Content = original,
            TimeSpan.FromSeconds(1.2));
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
