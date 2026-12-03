using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Shouldly;
using Sparrow.App.Views;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// 截图里的公式窗口：格式选项来自共享规则，回退时必须有可见提示。
/// 只验证接线与文案，不验证 Word 里的实际排版。
/// </summary>
public sealed class FormulaWindowTests
{
    /// <summary>1×1 透明 PNG，够 <c>new Bitmap</c> 解码即可。</summary>
    private static readonly byte[] Pixel =
        Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private const string UnsupportedLatex = @"\begin{pmatrix}a&b\\c&d\end{pmatrix}";

    [AvaloniaFact]
    public void 格式选项来自共享规则()
    {
        var window = new FormulaWindow(Pixel, @"\frac{a}{b}", 0.9f);

        try
        {
            var formatBox = window.FindControl<ComboBox>("FormatBox")!;
            formatBox.ItemCount.ShouldBe(3);
            formatBox.SelectedIndex.ShouldBe(0);

            window.FindControl<Button>("CopyButton")!.Content.ShouldBe("复制 LaTeX");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Word模式不支持时复制LaTeX并提示()
    {
        var window = new FormulaWindow(Pixel, UnsupportedLatex, 0.9f);

        try
        {
            var formatBox = window.FindControl<ComboBox>("FormatBox")!;
            formatBox.SelectedIndex = 2; // Word (MathML)

            var button = window.FindControl<Button>("CopyButton")!;
            button.Content.ShouldBe("复制 Word");

            string? copied = null;
            window.CopyText = text => copied = text;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            copied.ShouldBe(UnsupportedLatex);

            var notice = window.FindControl<TextBlock>("CopyNoticeText")!;
            notice.IsVisible.ShouldBeTrue();
            (notice.Text ?? string.Empty).ShouldContain("已改为复制 LaTeX");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Word模式支持时复制MathML且不提示()
    {
        var window = new FormulaWindow(Pixel, @"\frac{a}{b}", 0.9f);

        try
        {
            window.FindControl<ComboBox>("FormatBox")!.SelectedIndex = 2;

            string? copied = null;
            window.CopyText = text => copied = text;
            window.FindControl<Button>("CopyButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            copied.ShouldNotBeNull();
            copied!.ShouldStartWith("<math");
            window.FindControl<TextBlock>("CopyNoticeText")!.IsVisible.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>提示文案在左侧弹性列里换行，不能压到右侧的格式下拉框。</summary>
    [AvaloniaFact]
    public void 回退提示不压住格式下拉框()
    {
        var window = new FormulaWindow(Pixel, UnsupportedLatex, 0.9f);
        window.Show();

        try
        {
            window.FindControl<ComboBox>("FormatBox")!.SelectedIndex = 2;
            window.CopyText = _ => { };
            window.FindControl<Button>("CopyButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var notice = window.FindControl<TextBlock>("CopyNoticeText")!;
            var combo = window.FindControl<ComboBox>("FormatBox")!;

            notice.IsVisible.ShouldBeTrue();
            notice.Bounds.Width.ShouldBeGreaterThan(0);
            combo.Bounds.Width.ShouldBeGreaterThan(0);

            // 左侧弹性列仍要留出足够宽度放提示（Grid 的两列不会真的重叠，
            // 真正的风险是 * 列被右侧三个固定宽度挤没）
            var leftColumn = (StackPanel)notice.Parent!;
            leftColumn.Bounds.Width.ShouldBeGreaterThan(200);
        }
        finally
        {
            window.Close();
        }
    }
}

