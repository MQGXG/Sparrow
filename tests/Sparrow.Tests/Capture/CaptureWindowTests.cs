using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Shouldly;
using Sparrow.App.Services;
using Sparrow.App.Views;
using Sparrow.Plugin.Sdk.Payloads;
using Xunit;

using Sparrow.App.Views.Capture;

using Sparrow.App.Services.Capture;

namespace Sparrow.Tests;

/// <summary>
/// 截图动作栏的键盘路由。
/// 和面板一样用 headless 验证：真机 keybd_event 对字母键不稳定，
/// 不能作为「快捷键起作用」的证据。
/// </summary>
public sealed partial class CaptureWindowTests
{
    private static CaptureWindow CreateWithActionBar()
    {
        var window = new CaptureWindow();
        window.Show();
        window.ActionBar.IsVisible = true;
        return window;
    }

    [AvaloniaTheory]
    [InlineData(Key.Enter, CaptureAction.Recognize)]
    [InlineData(Key.R, CaptureAction.Recognize)]
    [InlineData(Key.C, CaptureAction.CopyImage)]
    [InlineData(Key.S, CaptureAction.Save)]
    [InlineData(Key.P, CaptureAction.Pin)]
    [InlineData(Key.G, CaptureAction.Scroll)]
    public void 动作栏快捷键_选中对应动作并关闭窗口(Key key, CaptureAction expected)
    {
        var window = CreateWithActionBar();

        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);

        window.Action.ShouldBe(expected);
        window.IsVisible.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void Esc_取消并关闭窗口()
    {
        var window = CreateWithActionBar();

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);

        window.Action.ShouldBe(CaptureAction.None);
        window.IsVisible.ShouldBeFalse();
    }

    /// <summary>还没截完图时，字母键不应该提前触发动作。</summary>
    [AvaloniaFact]
    public void 动作栏未出现时_快捷键不生效()
    {
        var window = new CaptureWindow();
        window.Show();

        window.KeyPress(Key.P, RawInputModifiers.None, PhysicalKey.None, null);

        window.Action.ShouldBe(CaptureAction.None);
        window.IsVisible.ShouldBeTrue();

        window.Close();
    }

    /// <summary>拖拽过程中要实时显示选区尺寸（物理像素）。</summary>
    [AvaloniaFact]
    public void 拖拽时显示选区尺寸()
    {
        var window = new CaptureWindow();
        window.Show();

        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseMove(new Point(300, 250));

        window.SizeBadge.IsVisible.ShouldBeTrue();
        window.WidthBox.Text.ShouldNotBeNullOrEmpty();
        window.HeightBox.Text.ShouldNotBeNullOrEmpty();

        window.Close();
    }

    /// <summary>中文输入法下字母键是 ImeProcessed，要按物理键还原，快捷键不能失效。</summary>
    [AvaloniaTheory]
    [InlineData(PhysicalKey.Enter, CaptureAction.Recognize)]
    [InlineData(PhysicalKey.C, CaptureAction.CopyImage)]
    [InlineData(PhysicalKey.S, CaptureAction.Save)]
    [InlineData(PhysicalKey.P, CaptureAction.Pin)]
    [InlineData(PhysicalKey.G, CaptureAction.Scroll)]
    public void 输入法处理过的按键_仍按物理键触发动作(PhysicalKey physicalKey, CaptureAction expected)
    {
        var window = CreateWithActionBar();

        window.KeyPress(Key.ImeProcessed, RawInputModifiers.None, physicalKey, null);

        window.Action.ShouldBe(expected);
        window.IsVisible.ShouldBeFalse();
    }

    /// <summary>就地 OCR：每行一个框，叠在选区上。</summary>
    [AvaloniaFact]
    public void 识别结果_按行框叠加()
    {
        var window = new CaptureWindow();
        window.Show();
        window.Selection.IsVisible = true;
        window.Selection.Width = 200;
        window.Selection.Height = 100;

        window.ShowOcrResult(new CaptureOcrResult(
            "HELLO OCR\n第二行",
            [
                new OcrTextLine("HELLO OCR", 10, 20, 90, 20),
                new OcrTextLine("第二行", 0, 60, 60, 20)
            ]));

        window.OcrLayer.IsVisible.ShouldBeTrue();
        window.OcrLayer.Children.Count.ShouldBe(2);
        window.OcrTextBar.IsVisible.ShouldBeTrue();
        window.CopyImageButton.IsVisible.ShouldBeTrue();
        window.OcrStatus.Text.ShouldNotBeNull().ShouldContain("2 行");

        window.Close();
    }

    /// <summary>复制一部分后点空白：只取消选择，识别结果保留，不必重新识别。</summary>
    [AvaloniaFact]
    public void 识别后点空白_先取消选择再退出()
    {
        var window = new CaptureWindow();
        window.Show();
        window.Selection.IsVisible = true;
        window.Selection.Width = 200;
        window.Selection.Height = 100;

        window.ShowOcrResult(new CaptureOcrResult(
            "HELLO OCR\n第二行",
            [
                new OcrTextLine("HELLO OCR", 10, 20, 90, 20),
                new OcrTextLine("第二行", 0, 60, 60, 20)
            ]));

        var firstBox = window.OcrLayer.Children
            .OfType<Avalonia.Controls.Shapes.Rectangle>()
            .First();
        window.ToggleOcrBoxSelection(firstBox);
        window.HasOcrSelection().ShouldBeTrue();

        // 点空白只清掉选择；识别结果始终保留，像平常选中文本一样继续操作
        window.MouseDown(new Point(170, 90), MouseButton.Left);
        window.MouseUp(new Point(170, 90), MouseButton.Left);

        window.OcrLayer.IsVisible.ShouldBeTrue();
        window.HasOcrSelection().ShouldBeFalse();

        // 连续点空白也不会退出识别
        window.MouseDown(new Point(170, 90), MouseButton.Left);
        window.MouseUp(new Point(170, 90), MouseButton.Left);

        window.OcrLayer.IsVisible.ShouldBeTrue();

        // 退出识别走 Esc
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.OcrLayer.IsVisible.ShouldBeFalse();

        window.Close();
    }

    /// <summary>识别框三档：全部显示 / 悬停隐藏 / 关闭。</summary>
    [AvaloniaFact]
    public void 识别框模式_切换后框可见性变化()
    {
        var window = new CaptureWindow { CaptureOcrBoxMode = OcrBoxMode.Hover };
        window.Show();
        window.Selection.IsVisible = true;
        window.Selection.Width = 200;
        window.Selection.Height = 100;

        window.ShowOcrResult(new CaptureOcrResult(
            "A\nB",
            [
                new OcrTextLine("A", 0, 0, 10, 10),
                new OcrTextLine("B", 0, 20, 10, 10)
            ]));

        var boxes = window.OcrLayer.Children.OfType<Avalonia.Controls.Shapes.Rectangle>().ToList();
        boxes.Count.ShouldBe(2);
        boxes.ShouldAllBe(box => !box.IsVisible);
        window.OcrLayer.IsHitTestVisible.ShouldBeTrue();

        window.CaptureOcrBoxMode = OcrBoxMode.All;
        boxes.ShouldAllBe(box => box.IsVisible);

        window.CaptureOcrBoxMode = OcrBoxMode.Off;
        boxes.ShouldAllBe(box => !box.IsVisible);
        window.OcrLayer.IsHitTestVisible.ShouldBeFalse();

        window.Close();
    }

    /// <summary>有识别结果时，Esc 先清 overlay，不直接关窗。</summary>
    [AvaloniaFact]
    public void 有识别结果时_Esc先清除overlay()
    {
        var window = new CaptureWindow();
        window.Show();
        window.Selection.Width = 100;
        window.Selection.Height = 50;

        window.ShowOcrResult(new CaptureOcrResult(
            "A",
            [new OcrTextLine("A", 0, 0, 10, 10)]));

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);

        window.OcrLayer.IsVisible.ShouldBeFalse();
        window.IsVisible.ShouldBeTrue();

        window.Close();
    }

}
