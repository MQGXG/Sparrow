<#
.SYNOPSIS
    把某个进程的主窗口截成 PNG，不需要把窗口切到前台。

.DESCRIPTION
    用 PrintWindow(PW_RENDERFULLCONTENT) 取窗口位图：窗口被遮挡、在后台、
    甚至不在当前桌面焦点上也能拍到。适合核对界面改动、给 README 出图。

    注意：
      - 最小化的窗口拍出来是黑的，先还原再拍。
      - 只按进程名匹配，不按窗口标题模糊匹配，避免误伤同名窗口。

.EXAMPLE
    .\tools\capture-window.ps1 -Process Sparrow.App -Output docs\images\tool-wall.png
    .\tools\capture-window.ps1 -Process notepad -Output shot.png -Title 无标题
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Process,
    [Parameter(Mandatory)][string]$Output,
    # 窗口标题包含这个子串时才拍（同一个进程有多个窗口时用）
    [string]$Title = '',
    # 找到窗口后等一会儿再拍，给首帧渲染留时间
    [int]$DelayMs = 400
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @'
using System;
using System.Drawing;
using System.Runtime.InteropServices;

public static class SparrowCapture
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);

    public static bool Save(IntPtr window, string path, out string error)
    {
        error = null;

        if (IsIconic(window))
        {
            error = "窗口已最小化，拍出来会是黑的；先还原再拍";
            return false;
        }

        RECT rect;
        if (!GetWindowRect(window, out rect))
        {
            error = "GetWindowRect 失败";
            return false;
        }

        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;

        if (width <= 0 || height <= 0)
        {
            error = "窗口尺寸无效：" + width + "x" + height;
            return false;
        }

        using (var bitmap = new Bitmap(width, height))
        {
            using (var graphics = Graphics.FromImage(bitmap))
            {
                IntPtr hdc = graphics.GetHdc();
                bool ok = PrintWindow(window, hdc, 2); // PW_RENDERFULLCONTENT
                graphics.ReleaseHdc(hdc);

                if (!ok)
                {
                    error = "PrintWindow 失败（窗口可能有硬件加速表面）";
                    return false;
                }
            }

            var directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory))
            {
                System.IO.Directory.CreateDirectory(directory);
            }

            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }

        return true;
    }
}
'@

$candidates = @(Get-Process -Name $Process -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 })

if ($Title) {
    $candidates = @($candidates | Where-Object { $_.MainWindowTitle -like "*$Title*" })
}

if ($candidates.Count -eq 0) {
    throw "没有找到窗口：进程 $Process$(if ($Title) { "，标题含「$Title」" })"
}

$target = $candidates[0]

if ($DelayMs -gt 0) {
    Start-Sleep -Milliseconds $DelayMs
}

$path = [IO.Path]::GetFullPath((Join-Path (Get-Location) $Output))
$captureError = $null

if (-not [SparrowCapture]::Save($target.MainWindowHandle, $path, [ref]$captureError)) {
    throw $captureError
}

$size = (Get-Item $path).Length

Write-Host ("已保存 {0}  {1:N0} KB" -f $path, ($size / 1KB)) -ForegroundColor Green
