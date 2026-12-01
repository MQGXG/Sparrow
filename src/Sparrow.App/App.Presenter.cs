using Avalonia.Threading;
using Sparrow.App.Views.Presenter;

namespace Sparrow.App;

/// <summary>演示白板的生命周期：一个按钮/热键开，再按一次关。</summary>
public partial class App
{
    private PresenterWindow? _presenter;

    /// <summary>打开或关闭演示白板。已在演示时再触发就退出，避免叠两层窗口。</summary>
    private void TogglePresenter()
    {
        if (_presenter is not null)
        {
            _presenter.Close();
            _presenter = null;
            return;
        }

        var window = new PresenterWindow();
        window.Closed += (_, _) => _presenter = null;
        _presenter = window;
        window.ShowOn();
    }

    /// <summary>热键回调已在线程池上，统一切回 UI 线程。</summary>
    private void TogglePresenterFromHotkey() =>
        Dispatcher.UIThread.Post(TogglePresenter);
}
