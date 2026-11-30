# 安装包、更新与发版

## Inno Setup 7

- **已移除的指令**：`DefaultLanguage`、`WizardResizable`、`LZMAUseSeparateProcess`。
  写进脚本会直接编译失败。`[Languages]` 的第一项就是兜底语言。
- `.iss` 含中文时存 **UTF-8 with BOM**；无 BOM 时 ISCC 按 ANSI 读，中文会乱码。
- ISPP 的 `#if` 支持字符串比较（`#if WizardMotion == "D"`），`#include` 也能写在
  `[Code]` 段里。分支写错时报的是「所在行」的语法错，先看包含进来的那个文件。

## 向导素材

- `WizardImageFile` 是左侧竖图，区域比例固定 164:314（100% DPI 下实测 202×386）。
  给它一张横图会被硬压进竖框，Logo 和文字全部变形。
- **`WizardImageBackColor` 会把左侧图像区域涂成实色，即使 `WizardImageFile` 为空。**
  想做全窗背景（`WizardSetBackImage`）时必须把这行删掉，否则左边永远被一块色块盖住。
- 小图有深色版和浅色版两套（`wizard-small-*` / `wizard-small-light/*`），
  浅色向导配白底深蓝描边的版本，否则白块糊在浅色背景上。
- Inno 不支持 GIF。动效只能在 `[Code]` 里 `SetTimer` 换帧：
  左侧竖图用 `WizardBitmapImage.PngImage`，全窗背景用
  `WizardSetBackImage(TArrayOfGraphic, …)`——后者必须传数组，每帧
  `SetLength(OneFrame, 1)` 再赋 `OneFrame[0]`。
- 只替换 `WizardBitmapImage` 不够，完成页用的是 `WizardBitmapImage2`，两个都要换。
- 帧文件只有 100% 一档时，高 DPI 靠控件拉伸：C 方案要给
  `WizardBitmapImage.Stretch := True`，否则会留白边。

## Pascal 脚本片段

- `{ … }` 是 Pascal 注释。注释里出现 `{tmp}` 这类花括号会**提前闭合注释**，
  后面的 `}` 变成代码，报「语法错误」。要写路径就写 `%TEMP%`。
- `CurPageChanged` / `InitializeWizard` / `DeinitializeSetup` 是**声明式事件**：
  直接定义同名过程即可，不能写 `CurPageChanged := @MyHandler`。
- 所有帧文件用 `dontcopy` 嵌在安装包里，`ExtractTemporaryFile` 解到 `{tmp}`；
  安装器退出时自动清掉。

## 安装与升级

- 应用有 `AppMutex=Sparrow.SingleInstance`。用户开着 Sparrow 时直接跑安装包，
  Inno 会尝试关闭它（Restart Manager，`CloseApplications=yes`）——调试时会打断用户。
  **验证安装器请用 `tools/verify-installer.ps1`**，它用 `/DTestInstall` 编到临时目录。
- 静默安装（应用内更新助手用的）：

  ```text
  /SILENT /SUPPRESSMSGBOXES /NORESTART /SP- /CURRENTUSER /CLOSEAPPLICATIONS /LANG=chinesesimplified /LOG=…
  ```

  少 `SUPPRESSMSGBOXES` 会卡在没人点的对话框上。
- 升级是覆盖安装：Inno 不会删除 `{app}` 下它不认识的文件，所以用户自己放进
  `plugins/` 的插件能活下来——这条要有测试守着。
- 卸载只删程序目录；`[UninstallDelete]` 清 `{app}\plugins`。用户数据在
  `%LOCALAPPDATA%\Sparrow`，安装器从头到尾不碰。
- 索引服务从 `{app}\index-service` 运行，升级前必须停、装完再起，否则 exe 被占用。

## 更新器

- 更新清单是 `update.json`：版本、安装包直链、SHA-256、大小。下载后必须自己重算哈希。
- **`releases/latest/download` 只指向「最新一个非预发布」的 Release。**
  GitHub 上勾了 Pre-release，`latest` 会继续指向上一个正式版，自动更新直接断，
  而且不报错。
- `update.json` 里的 `installerUrl` 写死了安装包文件名，改名即 404；
  要改名就重新跑 `pack.ps1` 生成新清单。
- 更新助手用系统 PowerShell，不新增 exe：安装器要替换 `Sparrow.App.exe`，
  如果助手自己也是这个 exe，Windows 不允许覆盖正在运行的文件，会自锁。
- 只有安装版能原地升级：判断依据是 Inno 写入的
  `HKCU\Software\MQGXG\Sparrow\InstallPath`；开发态 / 绿色版要提示「不是安装版」。

## 发版

- 发版门禁：`tools/verify-installer.ps1` + `tools/check-release.ps1` + CI 全绿。
- 文档和截图更新是必做项：改了用户看得见的行为，README / 使用说明 / 截图一起改。
- 安装向导素材是构建产物，不进仓库；**源 GIF 要进仓库**（它不可再生），
  帧由 `make-motion.ps1` 生成，`inno.ps1` 发现缺失会自动补。
