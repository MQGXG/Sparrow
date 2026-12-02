using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Shouldly;
using Sparrow.App.Overlays;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// 全屏/窗口录制控制条的行为基线。
///
/// 控制条 UI 已抽成共享控件（RecordingBarControl，区域录制的内嵌行
/// 同款），这些用例守住窗口层的行为：事件接线、Esc 取消、空会话守卫。
/// 控件内部的按钮/图标行为在 RecordingBarControlTests 里守。
/// 会话逻辑（停止/暂停/落盘）由宿主测试与真机录制覆盖。
/// </summary>
public sealed class RecordingBarWindowTests
{
    /// <summary>经共享控件取内部元素：FindControl 不跨 UserControl 的 NameScope。</summary>
    private static T Bar<T>(RecordingBarWindow window, string name)
        where T : Control
    {
        var bar = window.FindControl<RecordingBarControl>("Bar");
        bar.ShouldNotBeNull();
        return bar.FindControl<T>(name).ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void 控制条按钮与读数齐备()
    {
        var window = new RecordingBarWindow();

        Bar<Button>(window, "RecordButton");
        Bar<Button>(window, "PauseButton");
        Bar<Button>(window, "CopyRecordingButton");
        Bar<Button>(window, "OpenFolderButton");
        Bar<TextBlock>(window, "ElapsedText").Text.ShouldBe("00:00:00");
    }

    [AvaloniaFact]
    public void 独立窗口形态_把手与保存键可见()
    {
        var window = new RecordingBarWindow();

        Bar<Border>(window, "DragHandle").IsVisible.ShouldBeTrue();
        Bar<Button>(window, "SaveButton").IsVisible.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void 暂停图标默认显示_继续图标隐藏()
    {
        var window = new RecordingBarWindow();

        Bar<StackPanel>(window, "PauseGlyph").IsVisible.ShouldBeTrue();
        Bar<Avalonia.Controls.Shapes.Path>(window, "ResumeGlyph").IsVisible.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void 没有会话时麦克风与系统声半透明()
    {
        var window = new RecordingBarWindow();

        Bar<Avalonia.Controls.Shapes.Path>(window, "MicrophoneGlyph").Opacity.ShouldBe(0.3);
        Bar<Avalonia.Controls.Shapes.Path>(window, "SystemAudioGlyph").Opacity.ShouldBe(0.3);
    }

    [AvaloniaFact]
    public void Esc触发取消_以空结果回调宿主()
    {
        var window = new RecordingBarWindow();

        string? finishedPath = "未触发";
        var copiedFlag = true;
        window.Finished += (path, copied) =>
        {
            finishedPath = path;
            copiedFlag = copied;
        };

        window.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Escape
        });

        // 取消：没有产物、也没有复制到剪贴板
        finishedPath.ShouldBeNull();
        copiedFlag.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void 点击停止_空会话不崩溃()
    {
        var window = new RecordingBarWindow();

        // session 为 null：停止/暂停的守卫路径必须静默返回
        Bar<Button>(window, "RecordButton")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Bar<Button>(window, "PauseButton")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    [AvaloniaFact]
    public void 点击复制_空会话不触发结束回调()
    {
        var window = new RecordingBarWindow();

        var finished = false;
        window.Finished += (_, _) => finished = true;

        Bar<Button>(window, "CopyRecordingButton")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        finished.ShouldBeFalse();
    }
}
