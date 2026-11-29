using Avalonia;
using System.Runtime.InteropServices;
using Sparrow.App.Services.Recording;

namespace Sparrow.App.Overlays;

/// <summary>
/// 摄像头预览的唯一入口：录制前由 CreateRecordingSessionAsync 显示，
/// 会话创建后 Attach 到会话，停止/取消时由宿主 Close。
/// 预览窗口本身不拥有 CameraCapture，采集器归会话/调用方释放。
/// </summary>
internal static class CameraPreviewHost
{
    private static CameraPreviewWindow? _window;

    public static CameraPreviewWindow? Current => _window;

    public static void Show(
        CameraCapture camera,
        PixelRect region,
        PixelRect initialRect,
        bool mirror,
        Action<PixelRect> layoutChanged)
    {
        Close();

        _window = new CameraPreviewWindow(camera, region, initialRect, mirror, layoutChanged);
        _window.Show();
    }

    /// <summary>会话创建后把预览的布局目标切到会话。</summary>
    public static void Attach(RecordingSession session) => _window?.Attach(session);

    /// <summary>
    /// 把预览重新提到 z-order 顶部。
    /// 截图遮罩也是 Topmost，激活时会把预览压到下面；录屏中截图时调用，
    /// 让用户仍能看到摄像头。预览本身已排除出抓屏，不会进截图/视频。
    /// </summary>
    public static void BringToFront()
    {
        var window = _window;

        if (window is null || !window.IsVisible)
            return;

        var handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
            return;

        SetWindowPos(
            handle,
            IntPtr.Zero, // HWND_TOP
            0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    /// <summary>截图遮罩关闭后恢复预览可见性并提到最前。</summary>
    public static void RestoreVisible()
    {
        var window = _window;

        if (window is null)
            return;

        if (!window.IsVisible)
            window.Show();

        BringToFront();
    }

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy,
        uint flags);

    public static void Close()
    {
        _window?.Close();
        _window = null;
    }
}
