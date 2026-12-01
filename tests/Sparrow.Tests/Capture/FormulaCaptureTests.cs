using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Shouldly;
using Sparrow.App.Views;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// 截图窗口里的公式入口。
///
/// 之前这里误用了 <c>Result</c>（点「确认」后才生成），框选完直接点公式会报
/// 「没有可识别的选区」。现在改为按当前选区实时裁剪，至少守住「没选区时给
/// 明确提示」这一条，避免又退回依赖 Result。
/// </summary>
public sealed class FormulaCaptureTests
{
    [AvaloniaFact]
    public void 没有选区时公式识别给出明确提示()
    {
        var called = false;

        var window = new CaptureWindow
        {
            FormulaRunner = (_, _) =>
            {
                called = true;
                return Task.FromResult(
                    Sparrow.App.Views.Capture.CaptureFormulaResult.Failed("不应调用"));
            }
        };

        window.FindControl<Button>("RecognizeFormulaOption")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        called.ShouldBeFalse();
        window.FindControl<TextBlock>("OcrStatus")!.Text.ShouldBe("先框选要识别的公式");

        window.Close();
    }
}
