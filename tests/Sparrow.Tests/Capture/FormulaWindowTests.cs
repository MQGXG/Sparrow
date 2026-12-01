using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using CSharpMath.Avalonia;
using Shouldly;
using Sparrow.App.Views;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// 公式窗口：原图、LaTeX 编辑、渲染同步、复制与置信度提示。
/// 无头宿主只加载 Fluent 主题，窗口里的颜色资源缺失时靠 DynamicResource 回退。
/// </summary>
public sealed class FormulaWindowTests
{
    // 1×1 PNG：窗口只需要能解码出一张位图。
    private const string TinyPng =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";

    [AvaloniaFact]
    public void 构造后显示原图与LaTeX()
    {
        var window = new FormulaWindow(Png(), @"\frac{a}{b}", 0.95f);

        window.FindControl<TextBox>("LatexBox")!.Text.ShouldBe(@"\frac{a}{b}");
        window.FindControl<MathView>("FormulaView")!.LaTeX.ShouldBe(@"\frac{a}{b}");

        window.Close();
    }

    [AvaloniaFact]
    public void 低置信度提示核对()
    {
        var window = new FormulaWindow(Png(), "x", 0.5f);

        window.FindControl<TextBlock>("ConfidenceText")!.Text!.ShouldContain("核对");

        window.Close();
    }

    [AvaloniaFact]
    public void 复制调用宿主委托()
    {
        string? copied = null;
        var window = new FormulaWindow(Png(), @"\sqrt{2}", 0.99f)
        {
            CopyText = text => copied = text
        };

        window.FindControl<Button>("CopyButton")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        copied.ShouldBe(@"\sqrt{2}");

        window.Close();
    }

    [AvaloniaFact]
    public void 编辑同步到渲染()
    {
        var window = new FormulaWindow(Png(), "x", 0.99f);

        window.FindControl<TextBox>("LatexBox")!.Text = @"\sum_{i=1}^{n} i";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        window.FindControl<MathView>("FormulaView")!.LaTeX.ShouldBe(@"\sum_{i=1}^{n} i");

        window.Close();
    }

    [AvaloniaFact]
    public void 切到Markdown后复制带美元符号()
    {
        string? copied = null;
        var window = new FormulaWindow(Png(), @"\frac{a}{b}", 0.99f)
        {
            CopyText = text => copied = text
        };

        window.FindControl<ComboBox>("FormatBox")!.SelectedIndex = 1;

        window.FindControl<Button>("CopyButton")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        copied.ShouldBe("$$\n\\frac{a}{b}\n$$");
        window.FindControl<Button>("CopyButton")!.Content!.ToString().ShouldBe("已复制");

        window.Close();
    }

    [AvaloniaFact]
    public void 切到Word后复制MathML()
    {
        string? copied = null;
        var window = new FormulaWindow(Png(), @"\frac{a}{b}", 0.99f)
        {
            CopyText = text => copied = text
        };

        window.FindControl<ComboBox>("FormatBox")!.SelectedIndex = 2;

        window.FindControl<Button>("CopyButton")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        copied.ShouldNotBeNull();
        copied!.ShouldContain("<mfrac>");

        window.Close();
    }

    private static byte[] Png() => Convert.FromBase64String(TinyPng);
}
