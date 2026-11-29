<#
  生成安装向导使用的品牌图片（PNG）。

  Inno Setup 只支持 BMP/PNG，不支持 GIF 动画；这里用代码绘制静态背景，
  需要换品牌色或改版时重新运行本脚本即可。

  重要：WizardImageFile 是左侧竖图，Inno 要求宽高比 164:314。
  如果给横图，安装器会把整张图硬压进竖框，Logo 和文字都会变形。

  产物（build/installer/assets/）：
    wizard-large-<宽>x<高>.png        ← 左侧大图（竖版，按 DPI 提供多个尺寸）
    wizard-small-<边长>.png           ← 右上角小图（正方形，深色向导用）
    wizard-small-light/<边长>.png     ← 右上角小图（浅色向导用，白底 + 深蓝描边 + 投影）

  动效帧不在这里生成，见 make-motion.ps1。

  示例：
    .\build\installer\make-assets.ps1
#>
[CmdletBinding()]
param(
    [string]$Logo = '',
    [string]$OutDir = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $Logo) {
    $Logo = Join-Path $root 'src\Sparrow.App\Assets\sparrow-256.png'
}
if (-not $OutDir) {
    $OutDir = Join-Path $PSScriptRoot 'assets'
}

if (-not (Test-Path $Logo -PathType Leaf)) {
    throw "找不到 Logo：$Logo"
}

New-Item -ItemType Directory -Force $OutDir | Out-Null

# 品牌色：取自 sparrow-256.png
$Navy = [System.Drawing.Color]::FromArgb(7, 11, 22)        # #070B16
$DeepBlue = [System.Drawing.Color]::FromArgb(14, 34, 80)   # #0E2250
$BrandBlue = [System.Drawing.Color]::FromArgb(18, 51, 110) # #12336E
$GlowBlue = [System.Drawing.Color]::FromArgb(30, 121, 247) # #1E79F7
$Accent = [System.Drawing.Color]::FromArgb(255, 154, 45)   # #FF9A2D
$Muted = [System.Drawing.Color]::FromArgb(156, 195, 255)   # #9CC3FF
$Tile = [System.Drawing.Color]::FromArgb(248, 250, 252)    # #F8FAFC
$TileEdge = [System.Drawing.Color]::FromArgb(226, 232, 240) # #E2E8F0

function New-RoundedPath {
    param(
        [float]$X, [float]$Y, [float]$Width, [float]$Height, [float]$Radius
    )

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

# 按原始比例把图片放进目标矩形，避免任何拉伸变形。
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

function Add-Background {
    param(
        [System.Drawing.Graphics]$Graphics,
        [int]$Width,
        [int]$Height
    )

    $rect = New-Object System.Drawing.Rectangle(0, 0, $Width, $Height)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $Navy, $BrandBlue, 90.0)
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $blend.Colors = @($Navy, $DeepBlue, $BrandBlue)
    $blend.Positions = @(0.0, 0.56, 1.0)
    $brush.InterpolationColors = $blend
    $Graphics.FillRectangle($brush, $rect)
    $brush.Dispose()

    # 右下角蓝色光晕
    $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glow.AddEllipse($Width * 0.38, $Height * 0.52, $Width * 1.05, $Width * 1.05)
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush($glow)
    $pgb.CenterColor = [System.Drawing.Color]::FromArgb(84, $GlowBlue.R, $GlowBlue.G, $GlowBlue.B)
    $pgb.SurroundColors = [System.Drawing.Color[]]@([System.Drawing.Color]::FromArgb(0, $GlowBlue.R, $GlowBlue.G, $GlowBlue.B))
    $Graphics.FillPath($pgb, $glow)
    $pgb.Dispose()
    $glow.Dispose()

    # 顶部微弱冷光，避免上半部分太闷
    $topGlow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $topGlow.AddEllipse(-$Width * 0.55, -$Width * 0.75, $Width * 1.6, $Width * 1.6)
    $tgb = New-Object System.Drawing.Drawing2D.PathGradientBrush($topGlow)
    $tgb.CenterColor = [System.Drawing.Color]::FromArgb(26, 120, 180, 255)
    $tgb.SurroundColors = [System.Drawing.Color[]]@([System.Drawing.Color]::FromArgb(0, 120, 180, 255))
    $Graphics.FillPath($tgb, $topGlow)
    $tgb.Dispose()
    $topGlow.Dispose()

    # 点阵纹理
    $dot = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(15, 255, 255, 255))
    $step = [math]::Max(9, [int]($Width / 20.0))
    $size = [math]::Max(1.0, $Width / 202.0 * 1.1)
    for ($y = $step; $y -lt $Height; $y += $step) {
        for ($x = $step; $x -lt $Width; $x += $step) {
            $Graphics.FillEllipse($dot, $x, $y, $size, $size)
        }
    }
    $dot.Dispose()

    # 右下角细圆环，增加几何层次
    $ringPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(12, 255, 255, 255), [math]::Max(1.0, $Width / 202.0))
    $ringSize = $Width * 0.92
    $Graphics.DrawEllipse($ringPen, ($Width * 0.58), ($Height * 0.02), $ringSize, $ringSize)
    $ringPen.Dispose()
}

# 在面板下半部分放一组编号条目，既填补留白，也交代产品能力。
function Add-FeatureList {
    param(
        [System.Drawing.Graphics]$Graphics,
        [int]$Width,
        [float]$Scale
    )

    $left = 20 * $Scale
    $items = @('CLIPBOARD', 'CAPTURE', 'SEARCH')
    $numberFont = New-Object System.Drawing.Font('Bahnschrift SemiBold', (7.5 * $Scale), [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $labelFont = New-Object System.Drawing.Font('Bahnschrift Light', (8 * $Scale), [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $numberBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(220, 255, 154, 45))
    $labelBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(205, 156, 195, 255))
    $sf = [System.Drawing.StringFormat]::GenericTypographic
    $spacing = 1.9 * $Scale
    $y = 286 * $Scale

    for ($n = 0; $n -lt $items.Count; $n++) {
        $number = ('0{0}' -f ($n + 1))
        $Graphics.DrawString($number, $numberFont, $numberBrush, [System.Drawing.PointF]::new($left, $y), $sf)

        $x = $left + 17 * $Scale
        foreach ($ch in $items[$n].ToCharArray()) {
            $Graphics.DrawString([string]$ch, $labelFont, $labelBrush, [System.Drawing.PointF]::new($x, $y), $sf)
            $x += $Graphics.MeasureString([string]$ch, $labelFont, [System.Drawing.PointF]::new(0, 0), $sf).Width + $spacing
        }
        $y += 18 * $Scale
    }

    # 列表上方细线
    $hairPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(34, 255, 255, 255), [math]::Max(1.0, $Scale))
    $Graphics.DrawLine($hairPen, $left, (274 * $Scale), ($left + 28 * $Scale), (274 * $Scale))
    $hairPen.Dispose()

    $numberFont.Dispose()
    $labelFont.Dispose()
    $numberBrush.Dispose()
    $labelBrush.Dispose()
}

function Add-Wordmark {
    param(
        [System.Drawing.Graphics]$Graphics,
        [int]$Width,
        [float]$Scale
    )

    # 左对齐的海报式排版：在窄长面板里比居中堆叠更有设计感
    $left = 20 * $Scale

    # 品牌字：Bahnschrift 偏几何/工具感，比默认 UI 字体更有辨识度
    $titleFont = New-Object System.Drawing.Font('Bahnschrift SemiBold', (33 * $Scale), [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $titleFormat = New-Object System.Drawing.StringFormat
    $titleFormat.Alignment = [System.Drawing.StringAlignment]::Near
    $titleFormat.LineAlignment = [System.Drawing.StringAlignment]::Center
    $titleBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $titleRect = New-Object System.Drawing.RectangleF($left, (150 * $Scale), ($Width - $left - 6 * $Scale), (42 * $Scale))
    $Graphics.DrawString('Sparrow', $titleFont, $titleBrush, $titleRect, $titleFormat)

    # 橙色短线
    $lineWidth = 34 * $Scale
    $lineRect = New-Object System.Drawing.RectangleF($left, (200 * $Scale), $lineWidth, (2.5 * $Scale))
    $lineBrush = New-Object System.Drawing.SolidBrush($Accent)
    $Graphics.FillRectangle($lineBrush, $lineRect)

    # 字母间距的 TOOLBOX
    $tagFont = New-Object System.Drawing.Font('Bahnschrift Light', (9.5 * $Scale), [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $tagBrush = New-Object System.Drawing.SolidBrush($Muted)
    $tag = 'TOOLBOX'
    $spacing = 4.2 * $Scale
    $sf = [System.Drawing.StringFormat]::GenericTypographic
    $widths = @()
    foreach ($ch in $tag.ToCharArray()) {
        $widths += $Graphics.MeasureString([string]$ch, $tagFont, [System.Drawing.PointF]::new(0, 0), $sf).Width
    }
    $x = $left + 0.5 * $Scale
    $y = 210 * $Scale
    for ($i = 0; $i -lt $tag.Length; $i++) {
        $Graphics.DrawString([string]$tag[$i], $tagFont, $tagBrush, [System.Drawing.PointF]::new($x, $y), $sf)
        $x += $widths[$i] + $spacing
    }

    # 底部作者署名
    $footFont = New-Object System.Drawing.Font('Bahnschrift Light', (7.5 * $Scale), [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $footBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(150, 156, 195, 255))
    $foot = 'MQGXG'
    $footSpacing = 2.6 * $Scale
    $fwidths = @()
    foreach ($ch in $foot.ToCharArray()) {
        $fwidths += $Graphics.MeasureString([string]$ch, $footFont, [System.Drawing.PointF]::new(0, 0), $sf).Width
    }
    $fx = $left
    $fy = 350 * $Scale
    for ($i = 0; $i -lt $foot.Length; $i++) {
        $Graphics.DrawString([string]$foot[$i], $footFont, $footBrush, [System.Drawing.PointF]::new($fx, $fy), $sf)
        $fx += $fwidths[$i] + $footSpacing
    }

    # 署名上方细线
    # （列表已经有分隔线，这里不再重复）

    $titleFont.Dispose()
    $titleFormat.Dispose()
    $titleBrush.Dispose()
    $lineBrush.Dispose()
    $tagFont.Dispose()
    $tagBrush.Dispose()
    $footFont.Dispose()
    $footBrush.Dispose()
}

function New-WizardLarge {
    param(
        [int]$Width,
        [int]$Height,
        [string]$OutputPath
    )

    # 以 202x386 为基准等比缩放（Inno 6.6+ 在 100% DPI 下的左侧图区域）
    $scale = $Width / 202.0
    $canvas = New-Canvas -Width $Width -Height $Height
    $bmp = $canvas[0]
    $g = $canvas[1]

    try {
        Add-Background -Graphics $g -Width $Width -Height $Height

        # Logo 白色圆角底板
        $tileSize = 88 * $scale
        $tileX = 20 * $scale
        $tileY = 46 * $scale
        $radius = 21 * $scale

        $tilePath = New-RoundedPath -X $tileX -Y $tileY -Width $tileSize -Height $tileSize -Radius $radius
        $tileBrush = New-Object System.Drawing.SolidBrush($Tile)
        $g.FillPath($tileBrush, $tilePath)
        $tileBrush.Dispose()

        $edgePen = New-Object System.Drawing.Pen($TileEdge, [math]::Max(1.0, 1.0 * $scale))
        $g.DrawPath($edgePen, $tilePath)
        $edgePen.Dispose()
        $tilePath.Dispose()

        $logoInset = 9 * $scale
        $logoRect = New-Object System.Drawing.RectangleF(
            ($tileX + $logoInset),
            ($tileY + $logoInset),
            ($tileSize - 2 * $logoInset),
            ($tileSize - 2 * $logoInset))
        $logoImage = [System.Drawing.Image]::FromFile($Logo)
        Add-ImageFit -Graphics $g -Image $logoImage -Rect $logoRect
        $logoImage.Dispose()

        Add-Wordmark -Graphics $g -Width $Width -Scale $scale
        Add-FeatureList -Graphics $g -Width $Width -Scale $scale

        $bmp.Save($OutputPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

function New-WizardSmall {
    param(
        [int]$Size,
        [string]$OutputPath
    )

    $canvas = New-Canvas -Width $Size -Height $Size
    $bmp = $canvas[0]
    $g = $canvas[1]

    try {
        $radius = $Size * 0.22
        $path = New-RoundedPath -X 0 -Y 0 -Width $Size -Height $Size -Radius $radius
        $brush = New-Object System.Drawing.SolidBrush($Tile)
        $g.FillPath($brush, $path)
        $brush.Dispose()

        $edgePen = New-Object System.Drawing.Pen($TileEdge, [math]::Max(1.0, $Size / 58.0))
        $g.DrawPath($edgePen, $path)
        $edgePen.Dispose()
        $path.Dispose()

        $inset = $Size * 0.11
        $logoRect = New-Object System.Drawing.RectangleF($inset, $inset, ($Size - 2 * $inset), ($Size - 2 * $inset))
        $logoImage = [System.Drawing.Image]::FromFile($Logo)
        Add-ImageFit -Graphics $g -Image $logoImage -Rect $logoRect
        $logoImage.Dispose()

        $bmp.Save($OutputPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

# 浅色向导用的小图：白底 + 深蓝描边 + 柔和投影，避免白块糊在浅色背景上。
function New-WizardSmallLight {
    param(
        [int]$Size,
        [string]$OutputPath
    )

    $canvas = New-Canvas -Width $Size -Height $Size
    $bmp = $canvas[0]
    $g = $canvas[1]

    try {
        $inset = [math]::Max(2.0, $Size * 0.06)
        $w = $Size - 2 * $inset
        $radius = $w * 0.24

        for ($i = 3; $i -ge 1; $i--) {
            $spread = $i * $Size * 0.012
            $shadowPath = New-RoundedPath -X ($inset - $spread * 0.4) -Y ($inset + $spread) `
                -Width ($w + $spread * 0.8) -Height ($w + $spread * 0.8) -Radius $radius
            $alpha = [int](18 / $i)
            $shadowBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb($alpha, 14, 34, 80))
            $g.FillPath($shadowBrush, $shadowPath)
            $shadowBrush.Dispose()
            $shadowPath.Dispose()
        }

        $path = New-RoundedPath -X $inset -Y $inset -Width $w -Height $w -Radius $radius
        $brush = New-Object System.Drawing.SolidBrush($Tile)
        $g.FillPath($brush, $path)
        $brush.Dispose()

        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(150, 18, 51, 110), [math]::Max(1.0, $Size / 90.0))
        $g.DrawPath($pen, $path)
        $pen.Dispose()
        $path.Dispose()

        $logoInset = $w * 0.12
        $logoRect = New-Object System.Drawing.RectangleF(
            ($inset + $logoInset),
            ($inset + $logoInset),
            ($w - 2 * $logoInset),
            ($w - 2 * $logoInset))
        $logoImage = [System.Drawing.Image]::FromFile($Logo)
        Add-ImageFit -Graphics $g -Image $logoImage -Rect $logoRect
        $logoImage.Dispose()

        $bmp.Save($OutputPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

# Inno 6.6+：WizardImageFile 区域宽高比固定 164:314。
# 取官方推荐的 100% / 125% / 150% / 200% 四档，175% 由 430x824 缩小，仍然清晰。
$largeSizes = @(
    @(202, 386),
    @(269, 515),
    @(336, 643),
    @(430, 824)
)

$smallSizes = @(58, 77, 97, 124, 159)

# 清理旧命名（横版大图），避免 assets/ 里留下会误导的过期文件
Get-ChildItem $OutDir -Filter 'wizard-large-*.png' -File | Remove-Item -Force

foreach ($size in $largeSizes) {
    $path = Join-Path $OutDir ("wizard-large-{0}x{1}.png" -f $size[0], $size[1])
    New-WizardLarge -Width $size[0] -Height $size[1] -OutputPath $path
    Write-Host "生成 $([IO.Path]::GetFileName($path))"
}

foreach ($size in $smallSizes) {
    $path = Join-Path $OutDir ("wizard-small-{0}.png" -f $size)
    New-WizardSmall -Size $size -OutputPath $path
    Write-Host "生成 $([IO.Path]::GetFileName($path))"
}

# 浅色向导（动效 D）专用小图，放子目录避免和深色版混淆
$lightDir = Join-Path $OutDir 'wizard-small-light'
New-Item -ItemType Directory -Force $lightDir | Out-Null
Get-ChildItem $lightDir -Filter '*.png' -File | Remove-Item -Force

foreach ($size in $smallSizes) {
    $path = Join-Path $lightDir ("wizard-small-light-{0}.png" -f $size)
    New-WizardSmallLight -Size $size -OutputPath $path
    Write-Host "生成 wizard-small-light/$([IO.Path]::GetFileName($path))"
}

Write-Host ''
Write-Host "完成：$OutDir" -ForegroundColor Green
