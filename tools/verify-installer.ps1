<#
.SYNOPSIS
    真装、真升级、真卸载一遍安装器，但完全不碰本机正在用的 Sparrow。

.DESCRIPTION
    用 /DTestInstall 把 build/installer/Sparrow.iss 再编一次：换 AppId、名称、
    安装目录和载荷，不建快捷方式、不写注册表、不拉起程序、不碰索引服务。
    然后用静默参数装到 -WorkDir 下，逐项验证：

      1. 全新安装：程序文件和卸载器到位
      2. 覆盖升级：旧文件被替换，用户自己放进 plugins/ 的插件还在
      3. 静默卸载：程序目录清空

    用户数据目录（%LOCALAPPDATA%\Sparrow）只读检查，前后必须一致。

    覆盖不到的部分：索引服务、真实 Sparrow 的退出流程、向导页面本身。
    那些要在虚拟机里点一遍，见 docs/release-checklist.md。

.EXAMPLE
    .\tools\verify-installer.ps1 -WorkDir build\verify-installer

.NOTES
    失败时会把工作目录留着方便排查，并尽量把测试安装卸干净。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$WorkDir,
    [string]$Iscc = '',
    # 单个安装器进程的上限：卡住就是失败，不要无限等
    [int]$TimeLimitSec = 120
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$work = [IO.Path]::GetFullPath((Join-Path (Get-Location) $WorkDir))
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())

# 只允许清自己创建的目录：仓库内或临时目录下
$insideRepo = $work.StartsWith([IO.Path]::GetFullPath($root), [StringComparison]::OrdinalIgnoreCase)
$insideTemp = $work.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase)

if (-not ($insideRepo -or $insideTemp)) {
    throw "拒绝在仓库和临时目录之外操作：$work"
}

function Write-Step {
    param([string]$Text)
    Write-Host ''
    Write-Host "== $Text ==" -ForegroundColor Cyan
}

function Assert-True {
    param([bool]$Condition, [string]$Message)

    if (-not $Condition) {
        throw "断言失败：$Message"
    }

    Write-Host "  ok  $Message" -ForegroundColor DarkGreen
}

function Resolve-Iscc {
    param([string]$Hint)

    $candidates = @()

    if ($Hint) {
        $candidates += if (Test-Path $Hint -PathType Leaf) { (Resolve-Path $Hint).Path } else { Join-Path $Hint 'ISCC.exe' }
    }

    if ($env:INNO_SETUP_HOME) { $candidates += (Join-Path $env:INNO_SETUP_HOME 'ISCC.exe') }

    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { $candidates += $command.Source }

    $candidates += @(
        'D:\Inno Setup 7\ISCC.exe',
        'D:\Inno Setup 6\ISCC.exe',
        'C:\Program Files\Inno Setup 7\ISCC.exe',
        'C:\Program Files (x86)\Inno Setup 7\ISCC.exe',
        'C:\Program Files\Inno Setup 6\ISCC.exe',
        'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
    )

    $found = $candidates | Where-Object { $_ -and (Test-Path $_ -PathType Leaf) } | Select-Object -First 1

    if (-not $found) {
        throw '找不到 ISCC.exe。安装 Inno Setup 后用 -Iscc 指定，或设置 INNO_SETUP_HOME。'
    }

    return $found
}

function Invoke-Setup {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string[]]$Arguments
    )

    $process = Start-Process -FilePath $Path -ArgumentList $Arguments -PassThru -Wait:$false

    if (-not $process.WaitForExit($TimeLimitSec * 1000)) {
        try { $process.Kill() } catch { }
        throw "安装器超过 $TimeLimitSec 秒没有结束：$Path"
    }

    return $process.ExitCode
}

function Wait-For {
    param([scriptblock]$Condition, [int]$TimeoutSec = 60, [string]$Message = '等待超时')

    $deadline = (Get-Date).AddSeconds($TimeoutSec)

    while ((Get-Date) -lt $deadline) {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 250
    }

    throw $Message
}

function New-Payload {
    param([string]$Directory, [string]$Version)

    New-Item -ItemType Directory -Force (Join-Path $Directory 'plugins\internal') | Out-Null

    # 内容带版本号：升级后能直接看出文件确实被换掉了
    Set-Content -Path (Join-Path $Directory 'Sparrow.App.exe') -Value "payload-$Version" -Encoding ascii
    Set-Content -Path (Join-Path $Directory 'plugins\internal\demo.dll') -Value "plugin-$Version" -Encoding ascii
}

$isccPath = Resolve-Iscc -Hint $Iscc
$iss = Join-Path $root 'build\installer\Sparrow.iss'

if (-not (Test-Path $iss -PathType Leaf)) {
    throw "找不到安装脚本：$iss"
}

if (Test-Path $work) {
    Remove-Item $work -Recurse -Force
}

$payloadV1 = Join-Path $work 'payload-v1'
$payloadV2 = Join-Path $work 'payload-v2'
$outDir = Join-Path $work 'dist'
$appDir = Join-Path $work 'app'

New-Item -ItemType Directory -Force $outDir | Out-Null
New-Payload -Directory $payloadV1 -Version 'v1'
New-Payload -Directory $payloadV2 -Version 'v2'

# 用户数据目录：只读比对，确认安装/卸载都没碰过它
$userData = Join-Path $env:LOCALAPPDATA 'Sparrow'
$userDataExisted = Test-Path $userData
$userDataStamp = if ($userDataExisted) { (Get-Item $userData).LastWriteTimeUtc } else { $null }

Write-Step '编译测试安装器'
Write-Host "  ISCC：$isccPath"
Write-Host "  工作目录：$work"

$builds = @(
    @{ Version = '9.9.1'; Payload = $payloadV1 },
    @{ Version = '9.9.2'; Payload = $payloadV2 }
)

foreach ($build in $builds) {
    $core = $build.Version
    $version4 = "$core.0"
    $arguments = @(
        '/DTestInstall',
        "/DVersion=$core",
        "/DVersion4=$version4",
        "/DPayloadDir=$($build.Payload)",
        "/DTargetDir=$appDir",
        "/DTestOutputDir=$outDir",
        $iss
    ) -join ' '

    $compiler = Start-Process -FilePath $isccPath -ArgumentList $arguments -NoNewWindow -Wait -PassThru

    if ($compiler.ExitCode -ne 0) {
        throw "编译 $(@($build.Version)) 失败（ISCC 退出码 $($compiler.ExitCode)）"
    }

    Write-Host "  编好 $core" -ForegroundColor DarkGreen
}

$setupV1 = Join-Path $outDir 'Sparrow-Test-Setup-9.9.1.exe'
$setupV2 = Join-Path $outDir 'Sparrow-Test-Setup-9.9.2.exe'

Assert-True (Test-Path $setupV1) '生成了 9.9.1 测试安装包'
Assert-True (Test-Path $setupV2) '生成了 9.9.2 测试安装包'

$silent = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', '/CURRENTUSER', '/CLOSEAPPLICATIONS')

# 显式给 /DIR：Inno 会记住同一 AppId 上一次的安装路径，自测必须每次落到 -WorkDir 下
$installArgs = $silent + @("/DIR=$appDir")

$succeeded = $false

try {
    Write-Step '全新安装 9.9.1'
    $code = Invoke-Setup -Path $setupV1 -Arguments ($installArgs + "/LOG=$work\install-v1.log")
    Assert-True ($code -eq 0) "安装器退出码为 0（实际 $code）"
    Assert-True (Test-Path (Join-Path $appDir 'Sparrow.App.exe')) '主程序已落地'
    Assert-True (Test-Path (Join-Path $appDir 'plugins\internal\demo.dll')) '子目录递归复制'
    Assert-True (Test-Path (Join-Path $appDir 'unins000.exe')) '卸载器已生成'
    Assert-True ((Get-Content (Join-Path $appDir 'Sparrow.App.exe') -Raw).Trim() -eq 'payload-v1') '落地的是 v1 内容'

    # 控制面板图标：独立文件 + 卸载注册项指向它（不指向主程序）
    $iconFile = Join-Path $appDir 'sparrow.ico'
    Assert-True (Test-Path $iconFile) '图标文件 sparrow.ico 已落地'

    $uninstallEntry = Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' -ErrorAction SilentlyContinue |
        ForEach-Object { Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue } |
        Where-Object { $_.DisplayName -eq 'Sparrow Test' } |
        Select-Object -First 1

    Assert-True ($null -ne $uninstallEntry) '找到了测试安装的卸载注册项'
    Assert-True ($uninstallEntry.DisplayIcon -eq $iconFile) "DisplayIcon 指向 sparrow.ico（实际：$($uninstallEntry.DisplayIcon)）"

    Write-Step '放一个用户插件，再覆盖升级到 9.9.2'
    $userPlugin = Join-Path $appDir 'plugins\my-plugin'
    New-Item -ItemType Directory -Force $userPlugin | Out-Null
    Set-Content -Path (Join-Path $userPlugin 'plugin.json') -Value '{ "id": "my-plugin" }' -Encoding utf8
    Set-Content -Path (Join-Path $appDir 'user-notes.txt') -Value 'keep me' -Encoding utf8

    $code = Invoke-Setup -Path $setupV2 -Arguments ($installArgs + "/LOG=$work\install-v2.log")
    Assert-True ($code -eq 0) "升级安装退出码为 0（实际 $code）"
    Assert-True ((Get-Content (Join-Path $appDir 'Sparrow.App.exe') -Raw).Trim() -eq 'payload-v2') '主程序被替换成 v2'
    Assert-True ((Get-Content (Join-Path $appDir 'plugins\internal\demo.dll') -Raw).Trim() -eq 'plugin-v2') '插件目录内的文件也更新'
    Assert-True (Test-Path (Join-Path $userPlugin 'plugin.json')) '升级没有删掉用户自己放的插件'
    Assert-True (Test-Path (Join-Path $appDir 'user-notes.txt')) '升级没有删掉用户放在程序目录的其他文件'

    Write-Step '静默卸载'
    $uninstaller = Join-Path $appDir 'unins000.exe'
    $code = Invoke-Setup -Path $uninstaller -Arguments @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')

    Wait-For -TimeoutSec 60 -Message '卸载器 60 秒内没有删完程序目录' -Condition {
        -not (Test-Path (Join-Path $appDir 'unins000.exe'))
    }

    Assert-True (-not (Test-Path (Join-Path $appDir 'plugins\my-plugin'))) '卸载按 [UninstallDelete] 清掉了 plugins'
    Assert-True (-not (Test-Path (Join-Path $appDir 'Sparrow.App.exe'))) '卸载删掉了主程序'

    # 安装器只删自己装的东西：用户手工放进程序目录的文件留下是预期行为
    $leftover = @(Get-ChildItem $appDir -Recurse -File -Force -ErrorAction SilentlyContinue)
    $unexpected = @($leftover | Where-Object { $_.Name -ne 'user-notes.txt' })

    if ($unexpected.Count -gt 0) {
        Write-Host ("  残留：" + ($unexpected.Name -join ', ')) -ForegroundColor Yellow
    }

    Assert-True ($unexpected.Count -eq 0) '卸载没留下任何安装器自己放的文件'
    Assert-True (Test-Path (Join-Path $appDir 'user-notes.txt')) '用户自己放的文件保留（安装器不管它）'

    Write-Step '用户数据未被触碰'
    $afterExists = Test-Path $userData

    if ($userDataExisted) {
        Assert-True $afterExists '用户数据目录仍然存在'
        Assert-True ((Get-Item $userData).LastWriteTimeUtc -eq $userDataStamp) '用户数据目录的修改时间没变'
    }
    else {
        Assert-True (-not $afterExists) '测试没有凭空创建用户数据目录'
    }

    $succeeded = $true
}
finally {
    if (-not $succeeded) {
        # 尽量把测试安装卸掉，别在「应用和功能」里留一条 Sparrow Test
        $uninstaller = Join-Path $appDir 'unins000.exe'

        if (Test-Path $uninstaller) {
            Write-Host ''
            Write-Host '清理：尝试卸载测试安装…' -ForegroundColor Yellow

            try {
                Invoke-Setup -Path $uninstaller -Arguments @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') | Out-Null
            }
            catch {
                Write-Host "  卸载失败，请手动删除 $appDir" -ForegroundColor Yellow
            }
        }

        Write-Host ''
        Write-Host "工作目录保留在：$work" -ForegroundColor Yellow
    }
}

Write-Step '结果'
Write-Host '安装器验真通过：全新安装 / 覆盖升级 / 静默卸载 / 用户数据 四项都正常。' -ForegroundColor Green
Write-Host "证据：$work\install-v1.log、install-v2.log"
