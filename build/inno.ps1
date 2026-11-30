<#
  Sparrow 安装包脚本（Inno Setup）。

  前置：
    - 已安装 Inno Setup 6/7（默认找 D:\Inno Setup 7、Program Files 或 PATH）
    - artifacts/publish/win-x64 已存在，或不要加 -SkipPublish

  安装向导素材是产物，不进仓库：静态图缺失会自动跑 make-assets.ps1，
  动效帧缺失会自动跑 make-motion.ps1（需要 assets/motion-source.gif）。
  两者都补不上时退回静态外观，不阻塞打包。

  产物：
    artifacts/installer/Sparrow-Setup-<版本>.exe       ← 动效 D（默认）
    artifacts/installer/Sparrow-Setup-<版本>-c.exe    ← 动效 C

  示例：
    .\build\inno.ps1 -Version 1.0.0
    .\build\inno.ps1 -Version 1.0.0 -SkipPublish -SkipOcr      # 不带 OCR worker，翻译入口保留
    .\build\inno.ps1 -Version 1.0.0 -SkipPublish -Motion C
#>
[CmdletBinding()]
param(
    [string]$Version = '0.1.0',
    [string]$Configuration = 'Release',
    # 安装向导动效：D = 全窗背景动画，C = 左侧竖图动画
    [ValidateSet('C', 'D')]
    [string]$Motion = 'D',
    # 强制关闭动效，用静态外观（跳过自动生成帧）
    [switch]$NoMotion,
    [string]$InnoPath = '',
    [string]$OutputDir = '',
    [switch]$SkipPublish,
    # 只跳过 OCR worker/，保留插件声明（截图工具条的翻译入口仍可用）
    [switch]$SkipOcr,
    # 连 OCR 插件声明一起跳过：翻译入口会消失
    [switch]$SkipOcrPlugin,
    # 可选代码签名：给 signtool.exe、证书路径和密码
    [string]$SignTool = '',
    [string]$Certificate = '',
    [string]$CertificatePassword = '',
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $root 'artifacts/publish/win-x64'
$outDir = if ($OutputDir) { $OutputDir } else { Join-Path $root 'artifacts/installer' }

function Resolve-Iscc {
    param([string]$Hint)

    $candidates = @()

    if ($Hint) {
        if (Test-Path $Hint -PathType Leaf) {
            $candidates += (Resolve-Path $Hint).Path
        } else {
            $candidates += (Join-Path $Hint 'ISCC.exe')
        }
    }

    if ($env:INNO_SETUP_HOME) {
        $candidates += (Join-Path $env:INNO_SETUP_HOME 'ISCC.exe')
    }

    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) {
        $candidates += $command.Source
    }

    $candidates += @(
        'D:\Inno Setup 7\ISCC.exe',
        'D:\Inno Setup 6\ISCC.exe',
        'C:\Program Files\Inno Setup 7\ISCC.exe',
        'C:\Program Files (x86)\Inno Setup 7\ISCC.exe',
        'C:\Program Files\Inno Setup 6\ISCC.exe',
        'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
    )

    return $candidates |
        Where-Object { $_ -and (Test-Path $_ -PathType Leaf) } |
        Select-Object -First 1
}

if (-not $SkipPublish) {
    Write-Host "== 1/2 发布（$Configuration） ==" -ForegroundColor Cyan

    $publishArgs = @{
        Configuration = $Configuration
        Version = $Version
        NoZip = $true
    }
    if ($SkipOcr) { $publishArgs.SkipOcr = $true }
    if ($SkipOcrPlugin) { $publishArgs.SkipOcrPlugin = $true }

    & (Join-Path $PSScriptRoot 'publish.ps1') @publishArgs
}

if (-not (Test-Path $publishDir -PathType Container)) {
    throw "找不到发布目录：$publishDir。先运行 build\publish.ps1，或去掉 -SkipPublish。"
}

$assetsDir = Join-Path $PSScriptRoot 'installer/assets'

function Test-WizardAssets {
    param([string]$Dir)

    return (Test-Path (Join-Path $Dir 'wizard-large-202x386.png')) -and
        (Test-Path (Join-Path $Dir 'wizard-small-light\wizard-small-light-58.png'))
}

function Test-MotionFrames {
    param([string]$Dir)

    if (-not (Test-Path $Dir -PathType Container)) { return $false }
    return ((Get-ChildItem $Dir -Filter '*.png' -File | Measure-Object).Count -gt 0)
}

# 静态素材：纯 System.Drawing 绘制，离线可跑，缺了就直接补上
if (-not (Test-WizardAssets $assetsDir)) {
    Write-Host '  安装向导图片缺失，正在生成…' -ForegroundColor Yellow
    & (Join-Path $PSScriptRoot 'installer/make-assets.ps1')
    if (-not (Test-WizardAssets $assetsDir)) {
        throw "生成安装向导图片失败：$assetsDir"
    }
}

# 动效帧：是产物，不入库；缺了就用仓库里的 motion-source.gif 重建
$framesDir = Join-Path $assetsDir ('motion-' + $Motion.ToLowerInvariant())
$animated = '0'

if ($NoMotion) {
    Write-Host '  动效：已通过 -NoMotion 关闭，使用静态外观' -ForegroundColor Yellow
}
elseif (Test-MotionFrames $framesDir) {
    $animated = '1'
}
else {
    $gif = Join-Path $assetsDir 'motion-source.gif'
    if (Test-Path $gif -PathType Leaf) {
        Write-Host '  动效帧缺失，正在从 GIF 生成…' -ForegroundColor Yellow
        try {
            & (Join-Path $PSScriptRoot 'installer/make-motion.ps1') -Frames 20
        }
        catch {
            Write-Warning "生成动效帧失败：$($_.Exception.Message)"
        }

        if (Test-MotionFrames $framesDir) { $animated = '1' }
    }
    else {
        Write-Warning "找不到动效源：$gif"
    }

    if ($animated -eq '0') {
        Write-Warning '没有可用的动效帧，本次使用静态外观（安装包仍可正常使用）'
    }
}

$iscc = Resolve-Iscc -Hint $InnoPath
if (-not $iscc) {
    throw '找不到 ISCC.exe。安装 Inno Setup 后用 -InnoPath 指定，或设置环境变量 INNO_SETUP_HOME。'
}

# Inno 的 VersionInfoVersion 必须是四段数字；预发布后缀只进文件名和显示名
$core = ($Version -split '-')[0]
$parts = $core.Split('.')
$numbers = @()
for ($i = 0; $i -lt 4; $i++) {
    $value = 0
    if ($i -lt $parts.Count -and $parts[$i] -match '^\d+$') {
        $value = [int]$parts[$i]
    }
    $numbers += $value
}
$version4 = $numbers -join '.'

New-Item -ItemType Directory -Force $outDir | Out-Null

# C 版加 -c 后缀，和默认的 D 版共存
$suffix = if ($Motion -eq 'D') { '' } else { '-' + $Motion.ToLowerInvariant() }

Write-Host '== 2/2 生成安装包（Inno Setup） ==' -ForegroundColor Cyan
Write-Host "  ISCC：$iscc"
if ($animated -eq '1') {
    Write-Host "  动效：$Motion"
} else {
    Write-Host '  动效：静态外观'
}

$isccArgs = @(
    "/DVersion=$Version",
    "/DVersion4=$version4",
    "/DSourceDir=$root",
    "/DWizardMotion=$Motion",
    "/DWizardAnimated=$animated",
    "/DOutputSuffix=$suffix",
    "/O$outDir",
    (Join-Path $PSScriptRoot 'installer/Sparrow.iss')
)

# 用 Start-Process 而不是 &：Windows PowerShell 会把 ISCC 写到 stderr 的
# 警告当成 NativeCommandError；配合 $ErrorActionPreference='Stop' 会误判失败。
function Quote-IsccArg([string]$value) {
    if ($value -match '[\s"]') {
        return '"' + ($value -replace '"', '\"') + '"'
    }
    return $value
}

$isccCommandLine = ($isccArgs | ForEach-Object { Quote-IsccArg $_ }) -join ' '
$isccProcess = Start-Process -FilePath $iscc -ArgumentList $isccCommandLine `
    -NoNewWindow -Wait -PassThru

if ($isccProcess.ExitCode -ne 0) {
    throw "ISCC 失败（退出码 $($isccProcess.ExitCode)）"
}

$installer = Join-Path $outDir "Sparrow-Setup-$Version$suffix.exe"
if (-not (Test-Path $installer -PathType Leaf)) {
    throw "ISCC 成功退出，但没有找到安装包：$installer"
}

if ($SignTool -or $Certificate) {
    if (-not $SignTool -or -not $Certificate) {
        throw '代码签名需要同时提供 -SignTool 和 -Certificate。'
    }

    Write-Host '== 签名 ==' -ForegroundColor Cyan

    $signArgs = @('sign', '/fd', 'SHA256', '/f', $Certificate)
    if ($CertificatePassword) {
        $signArgs += @('/p', $CertificatePassword)
    }
    if ($TimestampUrl) {
        $signArgs += @('/tr', $TimestampUrl, '/td', 'SHA256')
    }
    $signArgs += $installer

    & $SignTool @signArgs
    if ($LASTEXITCODE -ne 0) {
        throw "签名失败（退出码 $LASTEXITCODE）"
    }
}

$size = (Get-Item $installer).Length
Write-Host ''
Write-Host ("安装包：{0:N1} MB → {1}" -f ($size / 1MB), $installer) -ForegroundColor Green
