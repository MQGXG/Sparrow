using Avalonia.Headless.XUnit;
using Shouldly;
using Sparrow.App.Overlays;
using Xunit;

namespace Sparrow.Tests;

/// <summary>
/// 图钉相关窗口的 XAML 冒烟测试：图标资源路径 / 几何解析有错时，
/// 构造窗口就会抛异常，不用等到用户点开拾取流程才发现。
/// </summary>
public sealed class PinOverlayResourceTests
{
    [AvaloniaFact]
    public void 图钉指示窗口_能加载XAML()
    {
        var window = new PinIndicatorWindow(0, () => { });
        window.Close();

        window.ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void 拾取窗口_能加载XAML()
    {
        var window = new WindowPickerWindow("测试");
        window.Close();

        window.ShouldNotBeNull();
    }
}
