using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia;

namespace Sparrow.App.Overlays;

/// <summary>
/// 录制控制条的共享 UI（参考 Snow-shot 的录屏工具条布局）：
/// 停止、暂停/继续、计时、麦克风/系统声、复制、打开目录、取消、保存。
///
/// 两个宿主：
///   - <see cref="RecordingBarWindow"/>（全屏/窗口录制）：显示拖拽把手与保存键；
///   - 截图窗口的录制行（区域录制）：贴在截图工具条下方，拖拽走截图条。
///
/// 本控件只做 UI 与展示状态，会话交互（停止/暂停/落盘/收尾）通过事件
/// 交给宿主——收尾路径两边完全不同（独立窗口关自己，截图窗口关整窗）。
/// 计时与状态机的驱动也留在宿主（两边各自已有 200ms 计时器）。
/// </summary>
public partial class RecordingBarControl : UserControl
{
    /// <summary>停止并保存。</summary>
    public event EventHandler? StopRequested;

    /// <summary>暂停 / 继续（按当前会话状态切换，由宿主判断）。</summary>
    public event EventHandler? PauseToggleRequested;

    /// <summary>停止 → 保存 → 把录屏文件放进剪贴板。</summary>
    public event EventHandler? CopyRequested;

    /// <summary>打开保存目录。</summary>
    public event EventHandler? OpenFolderRequested;

    /// <summary>取消并删除本次录制。</summary>
    public event EventHandler? CancelRequested;

    /// <summary>停止并保存（保存键，语义与停止相同，仅独立窗口显示）。</summary>
    public event EventHandler? SaveRequested;

    /// <summary>拖拽把手被按下：独立窗口用它做 BeginMoveDrag，内嵌行不订阅。</summary>
    public event EventHandler<PointerPressedEventArgs>? DragHandlePressed;

    /// <summary>显示拖拽把手（独立窗口），内嵌行不显示（拖拽归截图条）。</summary>
    public static readonly StyledProperty<bool> ShowDragHandleProperty =
        AvaloniaProperty.Register<RecordingBarControl, bool>(nameof(ShowDragHandle));

    /// <summary>显示保存键（独立窗口），内嵌行不显示（停止键即保存）。</summary>
    public static readonly StyledProperty<bool> ShowSaveButtonProperty =
        AvaloniaProperty.Register<RecordingBarControl, bool>(nameof(ShowSaveButton));

    public bool ShowDragHandle
    {
        get => GetValue(ShowDragHandleProperty);
        set => SetValue(ShowDragHandleProperty, value);
    }

    public bool ShowSaveButton
    {
        get => GetValue(ShowSaveButtonProperty);
        set => SetValue(ShowSaveButtonProperty, value);
    }

    public RecordingBarControl()
    {
        InitializeComponent();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ShowDragHandleProperty)
            DragHandle.IsVisible = ShowDragHandle;
        else if (change.Property == ShowSaveButtonProperty)
            SaveButton.IsVisible = ShowSaveButton;
    }

    /// <summary>
    /// 暂停/继续图标切换，并恢复停止/暂停键：宿主在会话状态变化时调用。
    /// Recording / Paused 都是可交互态（Stopping 后不会回到它们，实际序列
    /// 里停止键只在 Recording 态恢复，这里一并恢复无行为差异）。
    /// </summary>
    public void SetPaused(bool paused)
    {
        PauseGlyph.IsVisible = !paused;
        ResumeGlyph.IsVisible = paused;
        PauseButton.IsEnabled = true;
        RecordButton.IsEnabled = true;
    }

    /// <summary>计时读数：宿主的计时器驱动。</summary>
    public void SetElapsed(string text) => ElapsedText.Text = text;

    /// <summary>麦克风 / 系统声图标点亮（会话创建时设置一次）。</summary>
    public void SetAudio(bool hasMicrophone, bool hasSystemAudio)
    {
        MicrophoneGlyph.Opacity = hasMicrophone ? 1 : 0.3;
        SystemAudioGlyph.Opacity = hasSystemAudio ? 1 : 0.3;
    }

    /// <summary>停止中：停止/暂停禁用，防重复触发。</summary>
    public void SetStopping()
    {
        RecordButton.IsEnabled = false;
        PauseButton.IsEnabled = false;
        CopyRecordingButton.IsEnabled = false;
    }

    private void OnStopClick(object? sender, RoutedEventArgs e) =>
        StopRequested?.Invoke(this, e);

    private void OnPauseClick(object? sender, RoutedEventArgs e) =>
        PauseToggleRequested?.Invoke(this, e);

    private void OnCopyClick(object? sender, RoutedEventArgs e) =>
        CopyRequested?.Invoke(this, e);

    private void OnOpenFolderClick(object? sender, RoutedEventArgs e) =>
        OpenFolderRequested?.Invoke(this, e);

    private void OnCancelClick(object? sender, RoutedEventArgs e) =>
        CancelRequested?.Invoke(this, e);

    private void OnSaveClick(object? sender, RoutedEventArgs e) =>
        SaveRequested?.Invoke(this, e);

    private void OnDragHandle(object? sender, PointerPressedEventArgs e) =>
        DragHandlePressed?.Invoke(this, e);
}
