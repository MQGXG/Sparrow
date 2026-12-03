using Avalonia.Platform;
using Avalonia.Threading;
using Sparrow.App.Views.Presenter;

namespace Sparrow.App;

/// <summary>
/// 演示白板的生命周期：一个热键开，再按一次关。
/// 打开时每台显示器一个窗口，各自独立画；关一个就整组退出。
/// </summary>
public partial class App
{
    private readonly List<PresenterWindow> _presenters = [];

    /// <summary>「切回绘制」热键的显示文本；空 = 用户解绑，穿透提示只引导工具栏。</summary>
    private string _presenterResumeHotkeyText = string.Empty;

    /// <summary>跨屏共享撤销栈；屏拓扑重建时换新实例（旧窗口销毁，条目作废）。</summary>
    private PresenterHistory? _presenterHistory;

    private void TogglePresenter()
    {
        // 关：隐藏而非销毁（重开秒响应，学 WinShun 的窗口复用）。
        // 演示墨迹是一次性的：复位到干净状态，重开从透明画笔起步。
        var visible = _presenters.Where(window => window.IsVisible).ToArray();

        if (visible.Length > 0)
        {
            foreach (var window in visible)
            {
                window.ResetForReopen();
                // 修改：工具栏是独立窗口，Hide 不会联动，必须一起收
                window.HidePresenter();
            }
            return;
        }

        var screens = _presenters.Count > 0
            ? _presenters[0].Screens.All
            : new PresenterWindow(_presenterResumeHotkeyText).Screens.All;

        // 开：屏数没变时复用隐藏的旧窗口，秒级响应
        if (_presenters.Count > 0)
        {
            if (_presenters.Count == screens.Count)
            {
                for (var index = 0; index < screens.Count; index++)
                {
                    // 修改：只调 ShowOn。ShowOn 内部已经 Show()+Activate() 并带出工具栏；
                    // 原来这里再补一次 Show()，会把全屏墨迹窗口提到置顶带最上层，
                    // 把工具栏整条压在下面（关闭再打开后工具条点不动）。
                    _presenters[index].ShowOn(screens[index]);
                }
                return;
            }

            // 显示器增删：销毁重建（复用旧窗口没法补齐新屏）
            foreach (var window in _presenters.ToArray())
                window.Close();

            _presenters.Clear();
            _presenterHistory = null;
        }

        _presenterHistory ??= new PresenterHistory();

        var probe = new PresenterWindow(_presenterResumeHotkeyText, _presenterHistory);
        screens = probe.Screens.All;

        // 极端情况下拿不到屏幕列表：至少把主屏开起来
        if (screens.Count == 0 && probe.Screens.Primary is { } primary)
            screens = [primary];

        foreach (var screen in screens)
        {
            // 第一个窗口就是探测用的那个，避免开一堆空窗口
            var window = _presenters.Count == 0
                ? probe
                : new PresenterWindow(_presenterResumeHotkeyText, _presenterHistory);

            window.Closed += OnPresenterClosed;
            _presenters.Add(window);
            window.ShowOn(screen);
        }
    }

    private void OnPresenterClosed(object? sender, EventArgs e)
    {
        if (sender is PresenterWindow window)
            _presenters.Remove(window);
    }

    /// <summary>穿透后指针交给了下面的程序，用全局热键把墨迹窗口切回可绘制。</summary>
    private void ResumePresenterDrawing()
    {
        foreach (var window in _presenters)
            window.SetClickThrough(false);
    }

    /// <summary>热键回调已在线程池上，统一切回 UI 线程。</summary>
    private void TogglePresenterFromHotkey() =>
        Dispatcher.UIThread.Post(TogglePresenter);

    private void ResumePresenterDrawingFromHotkey() =>
        Dispatcher.UIThread.Post(ResumePresenterDrawing);
}
