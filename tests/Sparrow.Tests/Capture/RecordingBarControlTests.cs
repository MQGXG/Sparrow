using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Shouldly;
using Sparrow.App.Overlays;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// 共享录制条的 UI 行为：事件出口、展示状态、两个宿主的形态开关。
/// 会话逻辑（停止/暂停/落盘）在各宿主的测试与真机录制里覆盖。
/// </summary>
public sealed class RecordingBarControlTests
{
    [AvaloniaFact]
    public void 按钮点击_触发对应事件()
    {
        var control = new RecordingBarControl();

        var fired = new List<string>();
        control.StopRequested += (_, _) => fired.Add("stop");
        control.PauseToggleRequested += (_, _) => fired.Add("pause");
        control.CopyRequested += (_, _) => fired.Add("copy");
        control.OpenFolderRequested += (_, _) => fired.Add("folder");
        control.CancelRequested += (_, _) => fired.Add("cancel");
        control.SaveRequested += (_, _) => fired.Add("save");

        control.FindControl<Button>("RecordButton")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        control.FindControl<Button>("PauseButton")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        control.FindControl<Button>("CopyRecordingButton")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        control.FindControl<Button>("OpenFolderButton")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        control.FindControl<Button>("CancelButton")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        control.FindControl<Button>("SaveButton")!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        fired.ShouldBe(["stop", "pause", "copy", "folder", "cancel", "save"]);
    }

    [AvaloniaFact]
    public void SetPaused_切换暂停与继续图标()
    {
        var control = new RecordingBarControl();

        control.FindControl<StackPanel>("PauseGlyph")!.IsVisible.ShouldBeTrue();
        control.FindControl<Avalonia.Controls.Shapes.Path>("ResumeGlyph")!.IsVisible.ShouldBeFalse();

        control.SetPaused(true);

        control.FindControl<StackPanel>("PauseGlyph")!.IsVisible.ShouldBeFalse();
        control.FindControl<Avalonia.Controls.Shapes.Path>("ResumeGlyph")!.IsVisible.ShouldBeTrue();

        control.SetPaused(false);

        control.FindControl<StackPanel>("PauseGlyph")!.IsVisible.ShouldBeTrue();
        control.FindControl<Avalonia.Controls.Shapes.Path>("ResumeGlyph")!.IsVisible.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void SetElapsed_更新计时读数()
    {
        var control = new RecordingBarControl();

        control.SetElapsed("00:01:23");

        control.FindControl<TextBlock>("ElapsedText")!.Text.ShouldBe("00:01:23");
    }

    [AvaloniaFact]
    public void SetAudio_点亮对应的图标()
    {
        var control = new RecordingBarControl();

        control.FindControl<Avalonia.Controls.Shapes.Path>("MicrophoneGlyph")!.Opacity.ShouldBe(0.3);
        control.FindControl<Avalonia.Controls.Shapes.Path>("SystemAudioGlyph")!.Opacity.ShouldBe(0.3);

        control.SetAudio(true, false);

        control.FindControl<Avalonia.Controls.Shapes.Path>("MicrophoneGlyph")!.Opacity.ShouldBe(1);
        control.FindControl<Avalonia.Controls.Shapes.Path>("SystemAudioGlyph")!.Opacity.ShouldBe(0.3);
    }

    [AvaloniaFact]
    public void SetStopping_禁用停止暂停与复制()
    {
        var control = new RecordingBarControl();

        control.SetStopping();

        control.FindControl<Button>("RecordButton")!.IsEnabled.ShouldBeFalse();
        control.FindControl<Button>("PauseButton")!.IsEnabled.ShouldBeFalse();
        control.FindControl<Button>("CopyRecordingButton")!.IsEnabled.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void 默认是内嵌行形态_把手与保存键隐藏()
    {
        var control = new RecordingBarControl();

        control.FindControl<Border>("DragHandle")!.IsVisible.ShouldBeFalse();
        control.FindControl<Button>("SaveButton")!.IsVisible.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void 独立窗口形态_打开把手与保存键()
    {
        var control = new RecordingBarControl
        {
            ShowDragHandle = true,
            ShowSaveButton = true
        };

        control.FindControl<Border>("DragHandle")!.IsVisible.ShouldBeTrue();
        control.FindControl<Button>("SaveButton")!.IsVisible.ShouldBeTrue();
    }
}
