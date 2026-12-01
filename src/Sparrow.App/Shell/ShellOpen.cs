using System.Diagnostics;

namespace Sparrow.App.Shell;

/// <summary>
/// 用系统默认程序打开文件、文件夹或 URL。
/// 统一 ProcessStartInfo 的参数构造，避免各处重复写 UseShellExecute。
/// </summary>
internal static class ShellOpen
{
    /// <summary>用系统默认程序打开文件或 URL。</summary>
    public static void Open(string target) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });

    /// <summary>在资源管理器中打开文件夹。路径带引号，含空格时也能正确打开。</summary>
    public static void Folder(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });

    /// <summary>在资源管理器中选中文件。</summary>
    public static void RevealInExplorer(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
}
