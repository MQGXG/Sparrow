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

    private void TogglePresenter()
    {
        if (_presenters.Count > 0)
        {
            foreach (var window in _presenters.ToArray())
                window.Close();

            _presenters.Clear();
            return;
        }

        var probe = new PresenterWindow();
        var screens = probe.Screens.All;

        // 极端情况下拿不到屏幕列表：至少把主屏开起来
        if (screens.Count == 0 && probe.Screens.Primary is { } primary)
            screens = [primary];

        foreach (var screen in screens)
        {
            // 第一个窗口就是探测用的那个，避免开一堆空窗口
            var window = _presenters.Count == 0 ? probe : new PresenterWindow();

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
