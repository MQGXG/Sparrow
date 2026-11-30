<#
  把一个目录打包成「运行时组件」，并输出可直接粘进
  src\Sparrow.App\Resources\components.json 的条目。

  组件 = 不随主程序分发的大文件（模型、原生库）。清单里逐文件写死
  大小和 SHA-256，宿主下载后逐文件核对：来源可以是任意镜像，
  但只要有一个字节不对就装不上。

  示例：
    .\build\make-component.ps1 -Id ocr-table -Name "表格结构识别模型（SLANet）" `
        -Version slanet-v1 -License "Apache-2.0（PaddleOCR）" `
        -Source plugins\sparrow.plugin.ocr\worker\models\table `
        -BaseUrl https://example.com/components
#>
[CmdletBinding()]
param(
    # 组件 ID：小写字母 / 数字 / 连字符，同时是安装目录名
    [Parameter(Mandatory)][string]$Id,
    # 要打包的目录；目录内容会成为组件根目录
    [Parameter(Mandatory)][string]$Source,
    # 包内路径前缀：组件根目录下的布局，例如 models/table
    [string]$Prefix = '',
    [string]$Name = '',
    [string]$Version = 'v1',
    [string]$License = '',
    # 托管地址前缀；给了就写进 sources，不给则留空（暂不下载）
    [string]$BaseUrl = '',
    [string]$OutDir = ''
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root 'artifacts/components' }
if (-not $Name) { $Name = $Id }

if ($Id -notmatch '^[a-z0-9-]+$') { throw "组件 ID 只能用小写字母、数字和连字符：$Id" }

$sourceDir = (Resolve-Path $Source).Path
if (-not (Test-Path $sourceDir -PathType Container)) { throw "找不到组件源目录：$Source" }

New-Item -ItemType Directory -Force $OutDir | Out-Null

$zipName = "Sparrow-$Id-$Version.zip"
$zipPath = Join-Path $OutDir $zipName
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# 条目路径相对源目录，分隔符统一成 "/"：解压方按清单里的路径找文件
# 注意别把 $Prefix（参数）覆盖掉：PowerShell 变量不区分大小写。
$sourcePrefix = $sourceDir.TrimEnd('\') + '\'
$pathPrefix = if ($Prefix) { $Prefix.Trim('/').TrimEnd('/') + '/' } else { '' }

$entries = @(Get-ChildItem $sourceDir -Recurse -File | ForEach-Object {
    [pscustomobject]@{
        FullName = $_.FullName
        Relative = $pathPrefix + $_.FullName.Substring($sourcePrefix.Length).Replace('\', '/')
        Size     = $_.Length
    }
})

if ($entries.Count -eq 0) { throw "源目录里没有文件：$sourceDir" }

$zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($entry in $entries) {
        $item = $zip.CreateEntry($entry.Relative, [System.IO.Compression.CompressionLevel]::Optimal)
        $target = $item.Open()

        try {
            $input = [System.IO.File]::OpenRead($entry.FullName)

            try {
                $input.CopyTo($target)
            }
            finally {
                $input.Dispose()
            }
        }
        finally {
            $target.Dispose()
        }
    }
}
finally {
    $zip.Dispose()
}

$files = @($entries | ForEach-Object {
    [ordered]@{
        path   = $_.Relative
        size   = $_.Size
        sha256 = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
})

$sources = @()
if ($BaseUrl) { $sources = @("$($BaseUrl.TrimEnd('/'))/$zipName") }

$manifest = [ordered]@{
    id      = $Id
    name    = $Name
    version = $Version
}

if ($License) { $manifest.license = $License }

$manifest['sources'] = $sources
$manifest['files'] = $files

$json = $manifest | ConvertTo-Json -Depth 6
$manifestPath = Join-Path $OutDir "$Id.component.json"
[System.IO.File]::WriteAllText($manifestPath, $json, (New-Object System.Text.UTF8Encoding($false)))

$totalBytes = ($entries | Measure-Object Size -Sum).Sum

Write-Host ''
Write-Host ("组件包  {0,8:N1} MB  {1}" -f ((Get-Item $zipPath).Length / 1MB), $zipPath) -ForegroundColor Green
Write-Host ("解压后  {0,8:N1} MB  {1} 个文件" -f ($totalBytes / 1MB), $entries.Count)
Write-Host ("清单    $manifestPath")
Write-Host ''
Write-Host '把下面这段替换进 src\Sparrow.App\Resources\components.json：'
Write-Host ''
Write-Host $json
