<#
  Sparrow 打包脚本：发布（自包含）→ Inno Setup 安装包 → 更新清单。

  产物（artifacts/installer/）：
    Sparrow-Setup-<版本>.exe     ← 动效 D（默认），用户下载这个
    Sparrow-Setup-<版本>-c.exe   ← 动效 C（可选）
    update.json                  ← 应用「检查更新」读取的清单

  发布到 GitHub Releases 时，把这两个文件传到同一个 release：
    Sparrow-Setup-<版本>.exe
    update.json

  示例：
    .\build\pack.ps1 -Version 1.0.0
    .\build\pack.ps1 -Version 1.0.0 -SkipOcr -Notes "修复…"      # 不带 OCR worker，翻译入口保留
    .\build\pack.ps1 -Version 1.0.0 -SkipOcrPlugin               # 连 OCR/翻译入口一起移除
    .\build\pack.ps1 -Version 1.0.0 -Motion C
#>
[CmdletBinding()]
param(
    [string]$Version = '0.1.1',
    [string]$Configuration = 'Release',
    # 安装向导动效：D = 全窗背景动画（默认），C = 左侧竖图动画
    [ValidateSet('C', 'D')]
    [string]$Motion = 'D',
    # 强制关闭动效，用静态外观
    [switch]$NoMotion,
    # 安装包在更新源上的目录；默认是 GitHub 的 latest release 资产
    [string]$FeedBaseUrl = 'https://github.com/MQGXG/Sparrow/releases/latest/download',
    [string]$Notes = '',
    [string]$InnoPath = '',
    # 只跳过 OCR worker/（约 580 MB），保留插件声明，截图工具条的翻译入口仍可用
    [switch]$SkipOcr,
    # 连 OCR 插件声明一起跳过：体积最小，但截图工具条的翻译入口会消失
    [switch]$SkipOcrPlugin,
    [switch]$SkipPublish,
    [switch]$NoManifest
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot

$innoArgs = @{
    Version = $Version
    Configuration = $Configuration
    Motion = $Motion
    NoMotion = $NoMotion
    SkipOcr = $SkipOcr
    SkipOcrPlugin = $SkipOcrPlugin
    SkipPublish = $SkipPublish
}
if ($InnoPath) { $innoArgs.InnoPath = $InnoPath }

& (Join-Path $PSScriptRoot 'inno.ps1') @innoArgs

$suffix = if ($Motion -eq 'D') { '' } else { '-' + $Motion.ToLowerInvariant() }
$installer = Join-Path $root "artifacts/installer/Sparrow-Setup-$Version$suffix.exe"
if (-not (Test-Path $installer -PathType Leaf)) {
    throw "找不到安装包：$installer"
}

if ($NoManifest) {
    return
}

Write-Host '== 生成 update.json ==' -ForegroundColor Cyan

$hash = (Get-FileHash $installer -Algorithm SHA256).Hash.ToLowerInvariant()
$size = (Get-Item $installer).Length

$installerUrl = ''
if ($FeedBaseUrl) {
    $installerUrl = '{0}/{1}' -f $FeedBaseUrl.TrimEnd('/'), (Split-Path $installer -Leaf)
}

$manifest = [ordered]@{
    version = $Version
    installerUrl = $installerUrl
    sha256 = $hash
    size = $size
    notes = $Notes
    publishedAt = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss'Z'")
}

$manifestPath = Join-Path (Split-Path $installer -Parent) 'update.json'
$json = $manifest | ConvertTo-Json -Depth 3
[System.IO.File]::WriteAllText($manifestPath, $json, (New-Object System.Text.UTF8Encoding($false)))

# 发布资产清单：格式和 sha256sum 一致，方便使用者自己核对
$sumsPath = Join-Path (Split-Path $installer -Parent) 'SHA256SUMS.txt'
$manifestHash = (Get-FileHash $manifestPath -Algorithm SHA256).Hash.ToLowerInvariant()
$sums = @(
    "$hash  $(Split-Path $installer -Leaf)",
    "$manifestHash  $(Split-Path $manifestPath -Leaf)"
)
[System.IO.File]::WriteAllText($sumsPath, (($sums -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))

Write-Host ''
Write-Host ("安装包  {0,8:N1} MB  {1}" -f ($size / 1MB), (Split-Path $installer -Leaf))
Write-Host ("清单    {0,8:N1} KB  {1}" -f ((Get-Item $manifestPath).Length / 1KB), (Split-Path $manifestPath -Leaf))
Write-Host ("校验和  {0,8:N1} KB  {1}" -f ((Get-Item $sumsPath).Length / 1KB), (Split-Path $sumsPath -Leaf))
Write-Host "SHA-256 $hash"
Write-Host "地址    $installerUrl"

if (-not $installerUrl) {
    Write-Warning 'installerUrl 为空：手动填 update.json，或下次用 -FeedBaseUrl 指定更新源目录。'
}
