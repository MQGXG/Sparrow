<#
  生成安装向导的“动图帧”素材（PNG 序列）。

  Inno Setup 不能播放 GIF，但可以在 [Code] 里用 SetTimer 定时替换
  TBitmapImage.PngImage，或用 WizardSetBackImage 换全窗背景。
  本脚本负责把 GIF 转成符合 Inno 尺寸要求的 PNG 帧。

  两套产物：
    motion-c/cNN.png  ← 左侧竖图（164:314），品牌信息叠加在底部
    motion-d/dNN.png  ← 全窗背景（497:360），GIF 原色满铺、人物靠右、左侧白色渐变托住文字

  源 GIF 默认取 assets/motion-source.gif（随仓库分发）。
  帧是产物，不进仓库；build/inno.ps1 发现缺失会自动调用本脚本。

  示例：
    .\build\installer\make-motion.ps1
    .\build\installer\make-motion.ps1 -Frames 20 -Gif D:\art\demo.gif
#>
[CmdletBinding()]
param(
    [string]$Gif = '',
    [string]$Ffmpeg = '',
    [string]$Logo = '',
    [string]$OutDir = '',
    [int]$Frames = 20
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $OutDir) { $OutDir = Join-Path $PSScriptRoot 'assets' }
if (-not $Gif) { $Gif = Join-Path $OutDir 'motion-source.gif' }
if (-not $Logo) { $Logo = Join-Path $root 'src\Sparrow.App\Assets\sparrow-256.png' }

function Resolve-Ffmpeg {
    param([string]$Hint)

    $candidates = @()
    if ($Hint) { $candidates += $Hint }

    # 仓库内的开发用副本 → 应用自动下载的位置 → PATH
    $candidates += @(
        (Join-Path $root 'tools\ffmpeg\ffmpeg.exe'),
        (Join-Path $env:LOCALAPPDATA 'Sparrow\ffmpeg\ffmpeg.exe')
    )

    $command = Get-Command ffmpeg.exe -ErrorAction SilentlyContinue
    if ($command) { $candidates += $command.Source }

    return $candidates |
        Where-Object { $_ -and (Test-Path $_ -PathType Leaf) } |
        Select-Object -First 1
}

if (-not $Ffmpeg) { $Ffmpeg = Resolve-Ffmpeg }

if (-not (Test-Path $Gif -PathType Leaf)) {
    throw "找不到 GIF：$Gif。用 -Gif 指定，或把源文件放到 build\installer\assets\motion-source.gif。"
}
if (-not $Ffmpeg -or -not (Test-Path $Ffmpeg -PathType Leaf)) {
    throw "找不到 ffmpeg。先运行 scripts\fetch-ffmpeg.ps1，或用 -Ffmpeg 指定路径。"
}

$Navy      = [System.Drawing.Color]::FromArgb(7, 11, 22)
$DeepBlue  = [System.Drawing.Color]::FromArgb(14, 34, 80)
$BrandBlue = [System.Drawing.Color]::FromArgb(18, 51, 110)
$GlowBlue  = [System.Drawing.Color]::FromArgb(30, 121, 247)
$Accent    = [System.Drawing.Color]::FromArgb(255, 154, 45)
$Muted     = [System.Drawing.Color]::FromArgb(156, 195, 255)
$Tile      = [System.Drawing.Color]::FromArgb(248, 250, 252)
$TileEdge  = [System.Drawing.Color]::FromArgb(226, 232, 240)

# ---------- 通用绘制 ----------

function New-RoundedPath {
    param([float]$X, [float]$Y, [float]$Width, [float]$Height, [float]$Radius)

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [math]::Min($Radius * 2, [math]::Min($Width, $Height))
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc($X + $Width - $d, $Y, $d, $d, 270, 90)
    $path.AddArc($X + $Width - $d, $Y + $Height - $d, $d, $d, 0, 90)
    $path.AddArc($X, $Y + $Height - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-Canvas {
    param([int]$Width, [int]$Height)

    $bmp = New-Object System.Drawing.Bitmap($Width, $Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    return @($bmp, $g)
}

function Add-ImageFit {
    param(
        [System.Drawing.Graphics]$Graphics,
        [System.Drawing.Image]$Image,
        [System.Drawing.RectangleF]$Rect
    )

    $factor = [math]::Min($Rect.Width / $Image.Width, $Rect.Height / $Image.Height)
    $w = $Image.Width * $factor
    $h = $Image.Height * $factor
    $x = $Rect.X + ($Rect.Width - $w) / 2.0
    $y = $Rect.Y + ($Rect.Height - $h) / 2.0
    $Graphics.DrawImage($Image, (New-Object System.Drawing.RectangleF($x, $y, $w, $h)))
}

# 按 fill 方式铺满目标区域（会裁剪），用于把横图塞进竖版面板。
function Add-ImageFill {
    param(
        [System.Drawing.Graphics]$Graphics,
        [System.Drawing.Image]$Image,
        [float]$Width,
        [float]$Height,
        [float]$OffsetX = 0,
        [float]$OffsetY = 0,
        [float]$Zoom = 1.0
    )

    $factor = [math]::Max($Width / $Image.Width, $Height / $Image.Height) * $Zoom
    $w = $Image.Width * $factor
    $h = $Image.Height * $factor
    $x = ($Width - $w) / 2.0 + $OffsetX
    $y = ($Height - $h) / 2.0 + $OffsetY
    $Graphics.DrawImage($Image, (New-Object System.Drawing.RectangleF($x, $y, $w, $h)))
}

# 压暗并染成品牌深蓝：先铺半透明深色，再叠一层蓝，避免原图的亮粉色背景跳出来。
function Add-DarkenOverlay {
    param(
        [System.Drawing.Graphics]$Graphics,
        [int]$Width,
        [int]$Height,
        [int]$NavyAlpha,
        [int]$BlueAlpha
    )

    $rect = New-Object System.Drawing.Rectangle(0, 0, $Width, $Height)
    $navyBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb($NavyAlpha, $Navy.R, $Navy.G, $Navy.B))
    $Graphics.FillRectangle($navyBrush, $rect)
    $navyBrush.Dispose()

    if ($BlueAlpha -gt 0) {
        $blueBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb($BlueAlpha, $DeepBlue.R, $DeepBlue.G, $DeepBlue.B))
        $Graphics.FillRectangle($blueBrush, $rect)
        $blueBrush.Dispose()
    }
}

function Add-VerticalGradient {
    param(
        [System.Drawing.Graphics]$Graphics,
        [int]$Width,
        [int]$Height,
        [float]$From,
        [float]$To,
        [System.Drawing.Color]$Top,
        [System.Drawing.Color]$Bottom,
        [int]$TopAlpha,
        [int]$BottomAlpha
    )

    $y1 = [int]($Height * $From)
    $y2 = [int]($Height * $To)
    if ($y2 -le $y1) { return }

    $rect = New-Object System.Drawing.Rectangle(0, $y1, $Width, ($y2 - $y1))
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect,
        [System.Drawing.Color]::FromArgb($TopAlpha, $Top.R, $Top.G, $Top.B),
        [System.Drawing.Color]::FromArgb($BottomAlpha, $Bottom.R, $Bottom.G, $Bottom.B),
        90.0)
    $Graphics.FillRectangle($brush, $rect)
    $brush.Dispose()
}

function Add-HorizontalGradient {
    param(
        [System.Drawing.Graphics]$Graphics,
        [int]$Width,
        [int]$Height,
        [System.Drawing.Color]$Color,
        [int]$LeftAlpha,
        [int]$RightAlpha
    )

    $rect = New-Object System.Drawing.Rectangle(0, 0, $Width, $Height)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect,
        [System.Drawing.Color]::FromArgb($LeftAlpha, $Color.R, $Color.G, $Color.B),
        [System.Drawing.Color]::FromArgb($RightAlpha, $Color.R, $Color.G, $Color.B),
        0.0)
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $blend.Colors = @(
        [System.Drawing.Color]::FromArgb($LeftAlpha, $Color.R, $Color.G, $Color.B),
        [System.Drawing.Color]::FromArgb([int](($LeftAlpha + $RightAlpha) / 2), $Color.R, $Color.G, $Color.B),
        [System.Drawing.Color]::FromArgb($RightAlpha, $Color.R, $Color.G, $Color.B))
    $blend.Positions = @(0.0, 0.45, 1.0)
    $brush.InterpolationColors = $blend
    $Graphics.FillRectangle($brush, $rect)
    $brush.Dispose()
}

function Add-BrandBase {
    param([System.Drawing.Graphics]$Graphics, [int]$Width, [int]$Height)

    $rect = New-Object System.Drawing.Rectangle(0, 0, $Width, $Height)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $Navy, $BrandBlue, 90.0)
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $blend.Colors = @($Navy, $DeepBlue, $BrandBlue)
    $blend.Positions = @(0.0, 0.56, 1.0)
    $brush.InterpolationColors = $blend
    $Graphics.FillRectangle($brush, $rect)
    $brush.Dispose()
}

function Add-LogoTile {
    param(
        [System.Drawing.Graphics]$Graphics,
        [float]$X, [float]$Y, [float]$Size, [float]$Scale
    )

    $radius = $Size * 0.24
    $path = New-RoundedPath -X $X -Y $Y -Width $Size -Height $Size -Radius $radius
    $brush = New-Object System.Drawing.SolidBrush($Tile)
    $Graphics.FillPath($brush, $path)
    $brush.Dispose()

    $pen = New-Object System.Drawing.Pen($TileEdge, [math]::Max(1.0, 1.0 * $Scale))
    $Graphics.DrawPath($pen, $path)
    $pen.Dispose()
    $path.Dispose()

    $inset = $Size * 0.1
    $rect = New-Object System.Drawing.RectangleF(($X + $inset), ($Y + $inset), ($Size - 2 * $inset), ($Size - 2 * $inset))
    $img = [System.Drawing.Image]::FromFile($Logo)
    try { Add-ImageFit -Graphics $Graphics -Image $img -Rect $rect } finally { $img.Dispose() }
}

function Add-TrackedText {
    param(
        [System.Drawing.Graphics]$Graphics,
        [string]$Text,
        [System.Drawing.Font]$Font,
        [System.Drawing.Brush]$Brush,
        [float]$X,
        [float]$Y,
        [float]$Spacing
    )

    $sf = [System.Drawing.StringFormat]::GenericTypographic
    foreach ($ch in $Text.ToCharArray()) {
        $Graphics.DrawString([string]$ch, $Font, $Brush, [System.Drawing.PointF]::new($X, $Y), $sf)
        $X += $Graphics.MeasureString([string]$ch, $Font, [System.Drawing.PointF]::new(0, 0), $sf).Width + $Spacing
    }
}

# C 版：底部海报式落款，把角色留在上半部分。
function Add-PosterFooter {
    param([System.Drawing.Graphics]$Graphics, [int]$Width, [int]$Height, [float]$Scale)

    $left = 18 * $Scale

    # 底部压暗，保证文字可读
    Add-VerticalGradient -Graphics $Graphics -Width $Width -Height $Height `
        -From 0.52 -To 1.0 -Top $Navy -Bottom $Navy -TopAlpha 0 -BottomAlpha 246

    $titleFont = New-Object System.Drawing.Font('Bahnschrift SemiBold', (25 * $Scale), [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $titleBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $sf = [System.Drawing.StringFormat]::GenericTypographic
    $Graphics.DrawString('Sparrow', $titleFont, $titleBrush, [System.Drawing.PointF]::new($left, (268 * $Scale)), $sf)

    $lineBrush = New-Object System.Drawing.SolidBrush($Accent)
    $Graphics.FillRectangle($lineBrush, (New-Object System.Drawing.RectangleF($left, (300 * $Scale), (24 * $Scale), (2 * $Scale))))

    $tagFont = New-Object System.Drawing.Font('Bahnschrift Light', (8.5 * $Scale), [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $tagBrush = New-Object System.Drawing.SolidBrush($Muted)
    Add-TrackedText -Graphics $Graphics -Text 'TOOLBOX' -Font $tagFont -Brush $tagBrush `
        -X $left -Y (309 * $Scale) -Spacing (3.6 * $Scale)

    $footFont = New-Object System.Drawing.Font('Bahnschrift Light', (7 * $Scale), [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $footBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(140, 156, 195, 255))
    Add-TrackedText -Graphics $Graphics -Text 'MQGXG' -Font $footFont -Brush $footBrush `
        -X $left -Y (362 * $Scale) -Spacing (2.2 * $Scale)

    $titleFont.Dispose(); $titleBrush.Dispose(); $lineBrush.Dispose()
    $tagFont.Dispose(); $tagBrush.Dispose(); $footFont.Dispose(); $footBrush.Dispose()
}

# ---------- 帧合成 ----------

function New-FrameC {
    param([System.Drawing.Image]$Source, [int]$Width, [int]$Height, [string]$OutputPath)

    $scale = $Width / 202.0
    $canvas = New-Canvas -Width $Width -Height $Height
    $bmp = $canvas[0]; $g = $canvas[1]
    try {
        Add-BrandBase -Graphics $g -Width $Width -Height $Height
        Add-ImageFill -Graphics $g -Image $Source -Width $Width -Height $Height
        Add-DarkenOverlay -Graphics $g -Width $Width -Height $Height -NavyAlpha 170 -BlueAlpha 70

        # 整体压暗，让角色只作为纹理存在
        Add-VerticalGradient -Graphics $g -Width $Width -Height $Height `
            -From 0.0 -To 1.0 -Top $Navy -Bottom $DeepBlue -TopAlpha 60 -BottomAlpha 90

        # 顶部再压一层，托住 Logo
        Add-VerticalGradient -Graphics $g -Width $Width -Height $Height `
            -From 0.0 -To 0.42 -Top $Navy -Bottom $Navy -TopAlpha 210 -BottomAlpha 0

        Add-LogoTile -Graphics $g -X (18 * $scale) -Y (20 * $scale) -Size (40 * $scale) -Scale $scale
        Add-PosterFooter -Graphics $g -Width $Width -Height $Height -Scale $scale

        $bmp.Save($OutputPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $g.Dispose(); $bmp.Dispose()
    }
}

# 把角色右对齐、边缘渐隐到全透明，这样它能直接叠在向导自己的背景色上，
# 不会出现一块看得见边界的“蓝色方块”。
if (-not ('SparrowAlphaMask' -as [type])) {
    Add-Type -TypeDefinition @'
using System;using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class SparrowAlphaMask
{
    public static void Apply(Bitmap bmp, float leftStart, float leftEnd,
        float topEnd, float bottomStart, float maxAlpha)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int w = bmp.Width, h = bmp.Height;
            int stride = data.Stride;
            byte[] buf = new byte[stride * h];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);

            for (int y = 0; y < h; y++)
            {
                float yn = (float)y / h;
                float fy = 1f;
                if (yn < topEnd) fy = yn / topEnd;
                if (yn > bottomStart) fy = Math.Min(fy, (1f - yn) / (1f - bottomStart));
                if (fy < 0f) fy = 0f;

                for (int x = 0; x < w; x++)
                {
                    float xn = (float)x / w;
                    float fx;
                    if (xn <= leftStart) fx = 0f;
                    else if (xn >= leftEnd) fx = 1f;
                    else fx = (xn - leftStart) / (leftEnd - leftStart);

                    float a = fx * fy * maxAlpha;
                    int i = y * stride + x * 4;
                    buf[i + 3] = (byte)(buf[i + 3] * a / 255f);
                }
            }

            Marshal.Copy(buf, 0, data.Scan0, buf.Length);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }
}
'@ -ReferencedAssemblies 'System.Drawing'
}

function New-FrameD {
    param([System.Drawing.Image]$Source, [int]$Width, [int]$Height, [string]$OutputPath)

    # 整窗背景：GIF 原色满铺，人物整体右移，左侧留出干净的文字栏。
    # 不做深色叠加，只在左侧压一层柔和的白色渐变托住文字和 Logo。
    $scale = $Width / 596.0
    $canvas = New-Canvas -Width $Width -Height $Height
    $bmp = $canvas[0]; $g = $canvas[1]
    try {
        Add-ImageFill -Graphics $g -Image $Source -Width $Width -Height $Height `
            -OffsetX (88 * $scale) -OffsetY (4 * $scale)

        $rect = New-Object System.Drawing.Rectangle(0, 0, $Width, $Height)
        $paper = [System.Drawing.Color]::FromArgb(255, 253, 251)
        $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect,
            [System.Drawing.Color]::FromArgb(245, $paper),
            [System.Drawing.Color]::FromArgb(0, $paper), 0.0)
        $blend = New-Object System.Drawing.Drawing2D.ColorBlend(5)
        $blend.Colors = @(
            [System.Drawing.Color]::FromArgb(250, $paper),
            [System.Drawing.Color]::FromArgb(240, $paper),
            [System.Drawing.Color]::FromArgb(165, $paper),
            [System.Drawing.Color]::FromArgb(40, $paper),
            [System.Drawing.Color]::FromArgb(0, $paper))
        $blend.Positions = @(0.0, 0.30, 0.50, 0.68, 1.0)
        $brush.InterpolationColors = $blend
        $g.FillRectangle($brush, $rect)
        $brush.Dispose()

        # 品牌标：和左侧文字栏共用同一条左基线
        Add-LogoTile -Graphics $g -X (26 * $scale) -Y (22 * $scale) -Size (40 * $scale) -Scale $scale

        $sf = [System.Drawing.StringFormat]::GenericTypographic
        $nameFont = New-Object System.Drawing.Font('Bahnschrift SemiBold', (21 * $scale), [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
        $nameBrush = New-Object System.Drawing.SolidBrush($DeepBlue)
        $g.DrawString('Sparrow', $nameFont, $nameBrush, [System.Drawing.PointF]::new((76 * $scale), (28 * $scale)), $sf)
        $nameFont.Dispose(); $nameBrush.Dispose()

        $tagFont = New-Object System.Drawing.Font('Bahnschrift Light', (7.5 * $scale), [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
        $tagBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(190, 58, 63, 74))
        Add-TrackedText -Graphics $g -Text 'TOOLBOX' -Font $tagFont -Brush $tagBrush `
            -X (77 * $scale) -Y (54 * $scale) -Spacing (3.2 * $scale)
        $tagFont.Dispose(); $tagBrush.Dispose()

        $bmp.Save($OutputPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $g.Dispose(); $bmp.Dispose()
    }
}

# ---------- 抽帧 ----------

$tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ('sparrow-motion-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $tempDir | Out-Null

try {
    $fps = [double]$Frames / 5.0
    Write-Host "从 GIF 抽取 $Frames 帧（$fps fps）..."
    & $Ffmpeg -hide_banner -loglevel error -i $Gif -vf "fps=$fps" "$tempDir\src%03d.png"
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg 抽帧失败（exit $LASTEXITCODE）" }

    $sources = Get-ChildItem $tempDir -Filter 'src*.png' | Sort-Object Name
    if ($sources.Count -eq 0) { throw "没有抽到任何帧" }
    Write-Host "实际抽到 $($sources.Count) 帧"

    $dirC = Join-Path $OutDir 'motion-c'
    $dirD = Join-Path $OutDir 'motion-d'
    foreach ($d in @($dirC, $dirD)) {
        New-Item -ItemType Directory -Force $d | Out-Null
        Get-ChildItem $d -Filter '*.png' -File | Remove-Item -Force
    }

    $i = 0
    foreach ($f in $sources) {
        $i++
        $name = 'c{0:D3}.png' -f $i
        $img = [System.Drawing.Image]::FromFile($f.FullName)
        try {
            New-FrameC -Source $img -Width 202 -Height 386 -OutputPath (Join-Path $dirC $name)
            New-FrameD -Source $img -Width 596 -Height 432 -OutputPath (Join-Path $dirD ('d{0:D3}.png' -f $i))
        }
        finally { $img.Dispose() }
        Write-Host ("  帧 {0}/{1}" -f $i, $sources.Count)
    }

    Write-Host ''
    Write-Host "完成：$dirC / $dirD" -ForegroundColor Green
}
finally {
    Remove-Item $tempDir -Recurse -Force -ErrorAction SilentlyContinue
}
