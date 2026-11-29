<#
  Sparrow 发布脚本。

  产物结构（artifacts/publish/win-x64/）：
    Sparrow.App.exe
    plugins/
      sparrow.plugin.json-format/
      sparrow.plugin.dev-base64/
      sparrow.plugin.ocr/          ← 里面 worker/ 是 OCR 子进程
    ...

  为什么插件要单独搬：插件不是 App 的 ProjectReference，
  dotnet publish 不会带上它们。插件由 plugins/Directory.Build.targets
  复制到 App 的 bin 目录，发布时再原样搬过去。
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$Version = '0.1.0',
    [switch]$SkipOcr,
    [switch]$NoZip
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$publishDir = Join-Path $artifacts "publish/$Runtime"

# 宿主 TFM 是 net10.0-windows…，不是插件的 net10.0。
# 写死 net10.0 会读到旧目录，发布包会少掉后加的插件。
[xml]$buildProps = [System.IO.File]::ReadAllText(
    (Join-Path $root 'Directory.Build.props'))
$hostTfm = @($buildProps.Project.PropertyGroup |
    ForEach-Object { $_.SparrowHostTargetFramework } |
    Where-Object { $_ }) | Select-Object -First 1

if (-not $hostTfm) {
    throw 'Directory.Build.props 里找不到 SparrowHostTargetFramework'
}

$pluginBin = Join-Path $root "src/Sparrow.App/bin/$Configuration/$hostTfm/plugins"

Write-Host "== 1/5 构建（$Configuration） ==" -ForegroundColor Cyan
dotnet build (Join-Path $root 'Sparrow.slnx') -c $Configuration -p:Version=$Version -v quiet
if ($LASTEXITCODE -ne 0) { throw '构建失败' }

Write-Host "== 2/5 发布 App（$Runtime，自包含） ==" -ForegroundColor Cyan
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
dotnet publish (Join-Path $root 'src/Sparrow.App/Sparrow.App.csproj') `
    -c $Configuration -r $Runtime --self-contained true `
    -p:Version=$Version -p:DebugType=None -p:DebugSymbols=false `
    -o $publishDir -v quiet
if ($LASTEXITCODE -ne 0) { throw '发布失败' }

# 索引服务也必须单独「自包含」发布：它由 SYSTEM 服务直接启动，
# 目标机不一定装过 .NET 运行时；框架依赖版本会在干净机器上起不来。
Write-Host "== 3/5 发布索引服务（$Runtime，自包含） ==" -ForegroundColor Cyan
$indexServiceDir = Join-Path $publishDir 'index-service'
if (Test-Path $indexServiceDir) { Remove-Item $indexServiceDir -Recurse -Force }
dotnet publish (Join-Path $root 'src/Sparrow.IndexService/Sparrow.IndexService.csproj') `
    -c $Configuration -r $Runtime --self-contained true `
    -p:Version=$Version -p:DebugType=None -p:DebugSymbols=false `
    -o $indexServiceDir -v quiet
if ($LASTEXITCODE -ne 0) { throw '索引服务发布失败' }


Write-Host "== 4/5 复制插件 ==" -ForegroundColor Cyan
if (-not (Test-Path $pluginBin)) { throw "找不到插件输出目录：$pluginBin" }

$targetPlugins = Join-Path $publishDir 'plugins'
New-Item -ItemType Directory -Force $targetPlugins | Out-Null

foreach ($plugin in Get-ChildItem $pluginBin -Directory) {
    if ($SkipOcr -and $plugin.Name -eq 'sparrow.plugin.ocr') {
        Write-Host "  跳过 $($plugin.Name)（-SkipOcr）"
        continue
    }

    Copy-Item $plugin.FullName -Destination $targetPlugins -Recurse -Force
    Write-Host "  $($plugin.Name)"
}

# OCR worker 必须单独「自包含」发布：
# 常规构建产出的是框架依赖版本，而宿主是自包含发布、目标机没有 .NET 运行时，
# 直接复制过去在干净机器上会报 Could not resolve CoreCLR path。
if (-not $SkipOcr) {
    Write-Host "  发布 OCR worker（自包含）…"
    $workerProject = Join-Path $root 'plugins/sparrow.plugin.ocr/worker/Sparrow.Ocr.Worker.csproj'
    $workerDir = Join-Path $targetPlugins 'sparrow.plugin.ocr/worker'

    Remove-Item $workerDir -Recurse -Force -ErrorAction SilentlyContinue
    dotnet publish $workerProject `
        -c $Configuration -r $Runtime --self-contained true `
        -p:Version=$Version -p:DebugType=None -p:DebugSymbols=false `
        -o $workerDir -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'OCR worker 发布失败' }
}

# 第三方包和插件都会带调试符号（libSkiaSharp.pdb 就有 80MB），发布产物不需要
$pdbs = Get-ChildItem $publishDir -Recurse -File -Filter *.pdb
if ($pdbs) {
    $pdbSize = ($pdbs | Measure-Object Length -Sum).Sum
    $pdbs | Remove-Item -Force
    Write-Host ("  已移除 {0} 个 PDB（{1:N1} MB）" -f $pdbs.Count, ($pdbSize / 1MB))
}

$size = (Get-ChildItem $publishDir -Recurse -File | Measure-Object Length -Sum).Sum
Write-Host ("== 5/5 完成：{0:N1} MB → {1} ==" -f ($size / 1MB), $publishDir) -ForegroundColor Green

if (-not $NoZip) {
    $zip = Join-Path $artifacts "Sparrow-$Version-$Runtime.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }

    Write-Host '打包 zip（大文件，需要一会儿）…'
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $publishDir, $zip,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false)

    Write-Host ("zip：{0:N1} MB → {1}" -f ((Get-Item $zip).Length / 1MB), $zip) -ForegroundColor Green
}
