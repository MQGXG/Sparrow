<#
.SYNOPSIS
    发版前检查产物一致性：版本、文件名、SHA-256、更新清单、校验和文件。

.DESCRIPTION
    只检查「已经产出的东西彼此对不对」，不重新构建。配合
    tools/verify-installer.ps1 使用：那个负责装一遍，这个负责别传错文件。

    检查项：
      1. 安装包和 update.json、SHA256SUMS.txt 都在
      2. update.json 的 version 等于 -Version
      3. update.json 的 sha256 / size 与安装包一致
      4. installerUrl 的文件名就是安装包文件名（改名会 404）
      5. SHA256SUMS.txt 与两个文件的实际哈希一致
      6. 工作区没有未提交改动（只警告，不拦）

.EXAMPLE
    .\tools\check-release.ps1 -Version 0.2.0
    .\tools\check-release.ps1 -Version 0.2.0 -Motion C
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [ValidateSet('C', 'D')][string]$Motion = 'D',
    [string]$Dir = ''
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$installerDir = if ($Dir) { [IO.Path]::GetFullPath((Join-Path (Get-Location) $Dir)) } else { Join-Path $root 'artifacts\installer' }

function Assert-True {
    param([bool]$Condition, [string]$Message, [string]$Detail = '')

    if (-not $Condition) {
        throw ("检查失败：$Message" + $(if ($Detail) { "`n  $Detail" } else { '' }))
    }

    Write-Host "  ok  $Message" -ForegroundColor DarkGreen
}

$suffix = if ($Motion -eq 'D') { '' } else { '-' + $Motion.ToLowerInvariant() }
$installerName = "Sparrow-Setup-$Version$suffix.exe"
$installer = Join-Path $installerDir $installerName
$manifestPath = Join-Path $installerDir 'update.json'
$sumsPath = Join-Path $installerDir 'SHA256SUMS.txt'

Write-Host ''
Write-Host "== 发版产物检查（$Version / 动效 $Motion） ==" -ForegroundColor Cyan
Write-Host "  目录：$installerDir"

if (-not (Test-Path $installerDir -PathType Container)) {
    throw "找不到产物目录：$installerDir。先运行 build\pack.ps1。"
}

Write-Host ''
Assert-True (Test-Path $installer -PathType Leaf) "安装包存在：$installerName"
Assert-True (Test-Path $manifestPath -PathType Leaf) 'update.json 存在'
Assert-True (Test-Path $sumsPath -PathType Leaf) 'SHA256SUMS.txt 存在'

$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json

Assert-True ($manifest.version -eq $Version) '清单版本号与 -Version 一致' "清单里是 $($manifest.version)"

$actualHash = (Get-FileHash $installer -Algorithm SHA256).Hash.ToLowerInvariant()
$actualSize = (Get-Item $installer).Length

Assert-True ($manifest.sha256 -eq $actualHash) '清单 SHA-256 与安装包一致' "清单 $($manifest.sha256) / 实际 $actualHash"
Assert-True ([long]$manifest.size -eq $actualSize) '清单大小与安装包一致' "清单 $($manifest.size) / 实际 $actualSize"

$urlName = ''
try { $urlName = [IO.Path]::GetFileName(([Uri]$manifest.installerUrl).AbsolutePath) } catch { }

Assert-True ($urlName -eq $installerName) 'installerUrl 指向的就是这个文件名' "地址里是 $urlName"

Assert-True ($manifest.installerUrl -like 'https://*') 'installerUrl 是 HTTPS' $manifest.installerUrl

# SHA256SUMS.txt：每行 "<hash>  <文件名>"
$sums = @{}
foreach ($line in (Get-Content $sumsPath)) {
    if ($line -match '^([0-9a-fA-F]{64})\s+\*?(.+)$') {
        $sums[$Matches[2].Trim()] = $Matches[1].ToLowerInvariant()
    }
}

Assert-True ($sums.ContainsKey($installerName)) 'SHA256SUMS.txt 里有安装包'
Assert-True ($sums[$installerName] -eq $actualHash) 'SHA256SUMS.txt 的安装包哈希正确'
Assert-True ($sums.ContainsKey('update.json')) 'SHA256SUMS.txt 里有 update.json'

$manifestHash = (Get-FileHash $manifestPath -Algorithm SHA256).Hash.ToLowerInvariant()
Assert-True ($sums['update.json'] -eq $manifestHash) 'SHA256SUMS.txt 的清单哈希正确'

# 工作区：改了没提交就发版，别人按 tag 检出会对不上
Write-Host ''
$dirty = git -C $root status --porcelain 2>$null

if ($dirty) {
    Write-Warning '工作区有未提交改动，发布前先提交或确认这些改动不影响产物：'
    $dirty | Select-Object -First 20 | ForEach-Object { Write-Host "  $_" }
}
else {
    Write-Host '  ok  工作区干净' -ForegroundColor DarkGreen
}

Write-Host ''
Write-Host '产物一致，可以上传：' -ForegroundColor Green
Write-Host "  $installerName"
Write-Host '  update.json'
Write-Host '  SHA256SUMS.txt'
