; ============================================================
;  Sparrow 安装包（Inno Setup 7）
;
;  由 build/inno.ps1 调用，通常不直接双击编译。
;
;  设计前提：
;    - 当前用户安装，不弹 UAC；plugins/ 保持可写
;    - 只写程序目录和 HKCU 注册表，不碰 %LOCALAPPDATA%\Sparrow 下的用户数据
;    - 升级覆盖同一目录；卸载只删程序目录
;    - 静默更新由应用内的更新助手调用：
;        /SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /LANG=...
; ============================================================

#ifndef Version
  #define Version "0.1.1"
#endif

#ifndef Version4
  #define Version4 "0.1.1.0"
#endif

#ifndef SourceDir
  #define SourceDir "..\.."
#endif

; 安装向导动效：
;   "D" = 全窗背景动画（推荐，浅色、品牌栏在左，只有欢迎页播放）
;   "C" = 左侧竖图动画（深色，像游戏启动器）
; 由 build/inno.ps1 -Motion 传入，默认 D。
#ifndef WizardMotion
  #define WizardMotion "D"
#endif

; C 版产物加 -c 后缀，避免和默认的 D 版互相覆盖。
#ifndef OutputSuffix
  #define OutputSuffix ""
#endif

; 动效帧是否可用：由 build/inno.ps1 探测（缺失时会先尝试用 GIF 重新生成）。
; "0" 表示退回静态外观——安装包照样能打，只是没有动画。
#ifndef WizardAnimated
  #define WizardAnimated "1"
#endif

; ---------- 安装器自测 ----------
; tools/verify-installer.ps1 用 /DTestInstall 把同一份脚本再编一次：
; 换 AppId / 名称 / 目录 / 载荷，不建快捷方式、不写注册表、不拉起程序、
; 不碰索引服务。这样才能在本机真实地「装一次、升一次、卸一次」，
; 又不会碰到用户正在用的 Sparrow。
#ifdef TestInstall
  #define SparrowAppId "{{9C1D0B42-3E77-4E51-9A3C-1B77D2C4E001}"
  #define SparrowAppName "Sparrow Test"
  #ifndef TargetDir
    #define TargetDir "C:\SparrowTest"
  #endif
  #ifndef PayloadDir
    #define PayloadDir "C:\SparrowTestPayload"
  #endif
  #ifndef TestOutputDir
    #define TestOutputDir "."
  #endif
#else
  #define SparrowAppId "{{B7E1F4C2-4A9D-4F2B-9C61-5D2F0A8E7C13}"
  #define SparrowAppName "Sparrow"
  #ifndef TargetDir
    #define TargetDir "{localappdata}\Programs\Sparrow"
  #endif
  #ifndef PayloadDir
    #define PayloadDir SourceDir + "\artifacts\publish\win-x64"
  #endif
#endif

[Setup]
AppId={#SparrowAppId}
AppName={#SparrowAppName}
AppVersion={#Version}
AppVerName={#SparrowAppName} {#Version}
AppPublisher=MQGXG
AppPublisherURL=https://github.com/MQGXG/Sparrow
AppSupportURL=https://github.com/MQGXG/Sparrow/issues
AppUpdatesURL=https://github.com/MQGXG/Sparrow/releases
DefaultDirName={#TargetDir}
DefaultGroupName={#SparrowAppName}
DisableProgramGroupPage=yes
; 默认是 yes，会直接跳过欢迎页；左侧品牌大图只在欢迎页和完成页显示。
DisableWelcomePage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#ifdef TestInstall
OutputDir={#TestOutputDir}
OutputBaseFilename=Sparrow-Test-Setup-{#Version}
; 自测要每次都装到 -WorkDir 指定的目录，别沿用上一次的安装路径
UsePreviousAppDir=no
UsePreviousSetupType=no
UsePreviousTasks=no
#else
OutputDir={#SourcePath}..\..\artifacts\installer
OutputBaseFilename=Sparrow-Setup-{#Version}{#OutputSuffix}
#endif
SetupIconFile={#SourcePath}..\..\src\Sparrow.App\Assets\sparrow.ico
; 单独放一份图标：UninstallDisplayIcon 指向它而不是 Sparrow.App.exe，
; 主程序被手动删除或杀软隔离时，控制面板里的条目不会退回系统通用图标。
UninstallDisplayIcon={app}\sparrow.ico
UninstallDisplayName={#SparrowAppName}
#if WizardMotion == "D"
; ---------- 动效 D：全窗背景 ----------
; 左侧不放竖图，整窗由 WizardSetBackImage 铺 596x432 的帧；
; 浅色底 + 深色字，所以不开 dynamic（避免系统深色模式把正文冲掉）。
WizardStyle=modern windows11
WizardImageFile=
WizardImageFileDynamicDark=
WizardSmallImageFile={#SourcePath}assets\wizard-small-light\wizard-small-light-58.png,{#SourcePath}assets\wizard-small-light\wizard-small-light-77.png,{#SourcePath}assets\wizard-small-light\wizard-small-light-97.png,{#SourcePath}assets\wizard-small-light\wizard-small-light-124.png,{#SourcePath}assets\wizard-small-light\wizard-small-light-159.png
WizardSmallImageFileDynamicDark={#SourcePath}assets\wizard-small-light\wizard-small-light-58.png,{#SourcePath}assets\wizard-small-light\wizard-small-light-77.png,{#SourcePath}assets\wizard-small-light\wizard-small-light-97.png,{#SourcePath}assets\wizard-small-light\wizard-small-light-124.png,{#SourcePath}assets\wizard-small-light\wizard-small-light-159.png
WizardBackColor=#FBF5F3
WizardBackColorDynamicDark=#FBF5F3
#else
; ---------- 动效 C：左侧竖图 ----------
; 左侧大图必须是竖版：Inno 的 WizardImageFile 区域固定为 164:314。
; 给横图会被硬压进竖框，Logo 和文字都会变形（全窗背景才用 497:360）。
WizardStyle=modern dynamic windows11
WizardImageFile={#SourcePath}assets\wizard-large-202x386.png,{#SourcePath}assets\wizard-large-269x515.png,{#SourcePath}assets\wizard-large-336x643.png,{#SourcePath}assets\wizard-large-430x824.png
WizardImageFileDynamicDark={#SourcePath}assets\wizard-large-202x386.png,{#SourcePath}assets\wizard-large-269x515.png,{#SourcePath}assets\wizard-large-336x643.png,{#SourcePath}assets\wizard-large-430x824.png
WizardSmallImageFile={#SourcePath}assets\wizard-small-58.png,{#SourcePath}assets\wizard-small-77.png,{#SourcePath}assets\wizard-small-97.png,{#SourcePath}assets\wizard-small-124.png,{#SourcePath}assets\wizard-small-159.png
WizardSmallImageFileDynamicDark={#SourcePath}assets\wizard-small-58.png,{#SourcePath}assets\wizard-small-77.png,{#SourcePath}assets\wizard-small-97.png,{#SourcePath}assets\wizard-small-124.png,{#SourcePath}assets\wizard-small-159.png
WizardImageBackColor=#0A1020
WizardImageBackColorDynamicDark=#0A1020
#endif
Compression=lzma2/max
SolidCompression=yes
SetupLogging=yes
CloseApplications=yes
RestartApplications=no
#ifndef TestInstall
; 自测模式不要这个互斥量：本机可能正开着 Sparrow，安装器会被自己挡在门外。
AppMutex=Sparrow.SingleInstance
#endif
MinVersion=10.0.19041
VersionInfoVersion={#Version4}
VersionInfoProductVersion={#Version}
VersionInfoCompany=MQGXG
VersionInfoDescription=Sparrow Setup
VersionInfoProductName=Sparrow
; 不写 DefaultLanguage：Inno 7 已移除该指令。
; [Languages] 的第一项就是兜底语言（中文），ShowLanguageDialog=auto 会在
; 系统语言不是中/英时弹出选择框。
ShowLanguageDialog=auto

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
#ifndef TestInstall
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
#endif

[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; 控制面板/卸载项图标：和主程序分开存放，主程序被删也不影响「应用和功能」里的显示
Source: "{#SourcePath}..\..\src\Sparrow.App\Assets\sparrow.ico"; DestDir: "{app}"; DestName: "sparrow.ico"; Flags: ignoreversion
#ifndef TestInstall
#if WizardAnimated == "1"
#if WizardMotion == "D"
Source: "{#SourcePath}assets\motion-d\*.png"; DestDir: "{tmp}"; Flags: dontcopy
#else
Source: "{#SourcePath}assets\motion-c\*.png"; DestDir: "{tmp}"; Flags: dontcopy
#endif
#endif
#endif

#ifndef TestInstall
[Icons]
Name: "{autoprograms}\Sparrow"; Filename: "{app}\Sparrow.App.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Sparrow"; Filename: "{app}\Sparrow.App.exe"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{group}\卸载 Sparrow"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\Sparrow.App.exe"; Description: "{cm:LaunchProgram,Sparrow}"; Flags: nowait postinstall skipifsilent

[Registry]
Root: HKCU; Subkey: "Software\MQGXG\Sparrow"; ValueType: string; ValueName: "InstallPath"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\MQGXG\Sparrow"; ValueType: string; ValueName: "Version"; ValueData: "{#Version}"
#endif

[UninstallDelete]
; 用户自己往 plugins/ 里放的插件也一起清掉；用户数据在 %LOCALAPPDATA%\Sparrow，不在这里
Type: filesandordirs; Name: "{app}\plugins"

[Code]
#ifndef TestInstall
const
  IndexServiceName = 'SparrowIndexService';

#if WizardMotion == "D"
#include "wizard\wizard-d.iss"
#else
#if WizardAnimated == "1"
#include "wizard\wizard-c.iss"
#endif
#endif

{ 以管理员权限运行一条命令；用户取消 UAC 时返回 False。 }
function RunElevated(const FileName, Params: String): Boolean;
var
  ResultCode: Integer;
begin
  Result := ShellExec('runas', FileName, Params, '', SW_HIDE,
    ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

function IsIndexServiceInstalled: Boolean;
var
  ResultCode: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\sc.exe'), 'query ' + IndexServiceName,
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

{ 索引服务从安装目录运行；升级前必须先停，否则 exe 被占用。 }
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';

  if not IsIndexServiceInstalled then
    Exit;

  if MsgBox('检测到 Sparrow 索引服务正在使用安装目录中的文件。' + #13#10 +
            '安装程序需要管理员权限先停止它，安装完成后会自动重新启动。' + #13#10#13#10 +
            '继续安装吗？', mbConfirmation, MB_YESNO) <> IDYES then
  begin
    Result := '请先在「设置 → 文件搜索」中卸载索引服务，再重新安装 Sparrow。';
    Exit;
  end;

  RunElevated(ExpandConstant('{sys}\sc.exe'), 'stop ' + IndexServiceName);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and IsIndexServiceInstalled then
    RunElevated(ExpandConstant('{sys}\sc.exe'), 'start ' + IndexServiceName);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep <> usUninstall then
    Exit;

  if not IsIndexServiceInstalled then
    Exit;

  if MsgBox('检测到 Sparrow 索引服务。' + #13#10 +
            '卸载程序需要管理员权限来停止并删除它。' + #13#10#13#10 +
            '现在一并卸载索引服务吗？', mbConfirmation, MB_YESNO) <> IDYES then
  begin
    MsgBox('索引服务已保留。请在重启前手动删除，或重新安装 Sparrow 后在设置中卸载。',
      mbInformation, MB_OK);
    Exit;
  end;

  RunElevated(ExpandConstant('{sys}\cmd.exe'),
    '/c "sc stop ' + IndexServiceName + ' & sc delete ' + IndexServiceName + '"');
end;

#endif
