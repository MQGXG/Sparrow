using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Sparrow.App.Services;
using Sparrow.App.Services.Recording;
using Sparrow.App.Shell;

using Sparrow.App.Services.Capture;

namespace Sparrow.App.Overlays;

/// <summary>
/// 屏幕录制控制条（参考 Snow-shot 的录屏工具条布局）。
///
/// UI 在共享的 <see cref="RecordingBarControl"/>（区域录制的内嵌行同款）；
/// 窗口骨架（无边框/置顶/不抢焦点/捕获排除）在基类 <see cref="FloatingToolWindow"/>；
/// 本窗口只负责会话交互：停止/暂停/取消/落盘回调、计时、Esc、定位。
/// </summary>
public partial class RecordingBarWindow : FloatingToolWindow
{
    private readonly RecordingSession? _session;
    private readonly PixelRect? _region;
    private readonly DispatcherTimer _timer;
    private bool _closed;
    private bool _copyOnFinish;

    /// <summary>结束时回调：成功给文件路径（取消/失败为 null），第二个参数是是否已复制到剪贴板。</summary>
    public event Action<string?, bool>? Finished;

    /// <summary>控制条只给用户看，不进录屏（基类在打开时统一排除）。</summary>
    protected override bool ExcludeFromCaptureOnOpen => true;

    /// <summary>XAML 设计器需要无参构造。</summary>
    public RecordingBarWindow() : this(null, null)
    {
    }

    internal RecordingBarWindow(RecordingSession? session, PixelRect? region = null)
    {
        InitializeComponent();

        _session = session;
        _region = region;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += (_, _) => UpdateElapsed();

        // 控件事件 → 会话交互（强类型接线，漏接编译不过）
        Bar.StopRequested += (_, _) => _ = StopAndFinishAsync();
        Bar.SaveRequested += (_, _) => _ = StopAndFinishAsync();
        Bar.PauseToggleRequested += (_, _) => TogglePause();
        Bar.CopyRequested += (_, _) => CopyAndFinish();
        Bar.OpenFolderRequested += (_, _) => OpenOutputFolder();
        Bar.CancelRequested += (_, _) => CancelRecording();
        Bar.DragHandlePressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        };

        if (_session is not null)
        {
            _session.StateChanged += OnStateChanged;

            Bar.SetAudio(_session.HasMicrophone, _session.HasSystemAudio);
        }

        Opened += (_, _) =>
        {
            // 捕获排除在基类（SPARROW_TOOL_CAPTURE=1 可取消，便于截图调试）
            PlaceNearRegion();
            UpdateElapsed();
            _timer.Start();
        };

        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;

            e.Handled = true;
            CancelRecording();
        };

        Closed += (_, _) =>
        {
            _timer.Stop();

            if (_session is not null)
                _session.StateChanged -= OnStateChanged;
        };
    }

    /// <summary>
    /// 控制条位置：区域录制贴在选区下方（放不下就上方，再不行贴屏幕底部），
    /// 全屏录制贴主屏底部居中。
    /// </summary>
    private void PlaceNearRegion()
    {
        var screen = Screens.Primary;
        if (screen is null)
            return;

        // SizeToContent 之后以实际客户区为准；还没量出来就按经验尺寸兜底。
        var widthDip = ClientSize.Width > 0 ? ClientSize.Width : 420;
        var heightDip = ClientSize.Height > 0 ? ClientSize.Height : 40;

        var bounds = screen.Bounds;
        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        var width = (int)Math.Ceiling(widthDip * scale);
        var height = (int)Math.Ceiling(heightDip * scale);

        if (_region is { } region && region.Width > 0 && region.Height > 0)
        {
            var x = region.X + (region.Width - width) / 2;
            var y = region.Y + region.Height + (int)(12 * scale);

            // 选区下方放不下就放到上方
            if (y + height > bounds.Bottom)
                y = region.Y - height - (int)(12 * scale);

            // 上方也放不下（选区几乎全屏）就贴屏幕底部
            if (y < bounds.Y)
                y = bounds.Bottom - height - (int)(72 * scale);

            Position = new PixelPoint(
                Math.Clamp(x, bounds.X + 8, bounds.Right - width - 8),
                Math.Clamp(y, bounds.Y + 8, bounds.Bottom - height - 8));
            return;
        }

        // 全屏录制：贴主屏底部居中
        Position = new PixelPoint(
            bounds.X + Math.Max(0, (bounds.Width - width) / 2),
            bounds.Y + Math.Max(0, (bounds.Height - height - (int)(72 * scale))));
    }

    private void UpdateElapsed()
    {
        if (_session is null)
            return;

        Bar.SetElapsed(_session.Elapsed.ToString(@"hh\:mm\:ss"));
    }

    private void OnStateChanged(RecordingState state, string? error)
    {
        Dispatcher.UIThread.Post(() =>
        {
            switch (state)
            {
                case RecordingState.Recording:
                    Bar.SetPaused(false);
                    break;

                case RecordingState.Paused:
                    Bar.SetPaused(true);
                    break;

                case RecordingState.Stopping:
                    Bar.SetStopping();
                    break;

                case RecordingState.Completed:
                    FinishWith(_session?.OutputPath);
                    break;

                case RecordingState.Faulted:
                    FinishWith(null);
                    break;
            }
        });
    }

    private void FinishWith(string? path)
    {
        if (_closed)
            return;

        _closed = true;
        var copy = _copyOnFinish;
        _copyOnFinish = false;
        var copied = path is not null && copy && RecordingClipboard.CopyFile(path);

        Finished?.Invoke(path, copied);
        Close();
    }

    /// <summary>停止 → 保存 → 把录屏文件放进剪贴板（对齐 Snow-shot 的 Copy recording）。</summary>
    private void CopyAndFinish()
    {
        if (_session is null || _closed)
            return;

        _copyOnFinish = true;
        _ = StopAndFinishAsync();
    }

    /// <summary>外部（热键/托盘）请求停止并保存。</summary>
    public void RequestStop()
    {
        if (_session is null || _closed)
            return;

        _ = StopAndFinishAsync();
    }

    private async Task StopAndFinishAsync()
    {
        if (_session is null || _closed)
            return;

        Bar.SetStopping();

        var path = await _session.StopAsync();
        FinishWith(path);
    }

    private void TogglePause()
    {
        if (_session is null)
            return;

        if (_session.State == RecordingState.Recording)
            _session.Pause();
        else if (_session.State == RecordingState.Paused)
            _session.Resume();
    }

    private void CancelRecording()
    {
        _session?.Abandon();
        FinishWith(null);
    }

    private void OpenOutputFolder()
    {
        var directory = Path.GetDirectoryName(_session?.OutputPath);

        if (directory is null || !Directory.Exists(directory))
            return;

        ShellOpen.Folder(directory);
    }
}
