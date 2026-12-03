# 打包与发布

> 安装器：Inno Setup 7　平台：win-x64　更新：自建 `update.json` + 完整安装包
>
> 体积表是 2026-11-20 的历史实测；插件数量变化后会有小幅浮动。

## 一、一条命令

```powershell
# 只发布，不打包
.\build\publish.ps1 -SkipOcr

# 发布 + 安装包 + update.json
.\build\pack.ps1 -Version 1.0.0 -SkipOcr
```

产物：

```text
artifacts/installer/
  Sparrow-Setup-1.0.0.exe   ← 用户下载这个
  update.json               ← 应用「检查更新」读取的清单
```

前置：

- 安装 [Inno Setup 7](https://jrsoftware.org/isdl.php)。脚本会自动找
  `D:\Inno Setup 7`、`Program Files` 或 `PATH`；找不到时用 `-InnoPath` 指定。
  **正式发布请用稳定版 7.1.x**；`7.2.0-preview-*` 会在编译时提示
  “Do not use this preview to build installers you will use in production”。
- 不需要 `vpk`，也不需要 .NET SDK 之外的打包工具。

单独生成安装包（已有发布目录时）：

```powershell
.\build\inno.ps1 -Version 1.0.0 -SkipPublish
```

## 二、安装包设计

```text
安装目录：%LOCALAPPDATA%\Programs\Sparrow
权限：    当前用户，不弹 UAC
plugins/：普通目录，用户仍然可以增删插件
注册表：  HKCU\Software\MQGXG\Sparrow（只记录 InstallPath / Version）
```

三条硬约束：

1. **不碰 `%LOCALAPPDATA%\Sparrow`**：设置、剪贴板库、模型、录制、历史都在那里。
   安装器和卸载器都不读不写。
2. **升级覆盖同一目录**：`AppId` 固定，Inno 自动识别为升级。
3. **卸载只删程序目录**：`[UninstallDelete]` 只清理 `{app}\plugins`；
   用户数据目录原样保留。

安装内容来自 `artifacts/publish/win-x64`：

```text
Sparrow.App.exe
plugins/                 ← 13 个内置插件；OCR worker 也在里面
index-service/           ← 可选，设置页里手动安装为 Windows 服务
```

FFmpeg 不随安装包分发：录制/视频工具首次使用时会下载到
`%LOCALAPPDATA%\Sparrow\ffmpeg`，卸载不会删除。

### 绿色包（免安装）

`build/publish.ps1` 默认会在发布完成后额外压一个 zip
（`artifacts/Sparrow-<版本>-win-x64.zip`，`-NoZip` 可关闭）；
`build/pack.ps1` 走的是 `-NoZip`，只出安装包。两者内容完全相同，
就是 `artifacts/publish/win-x64/` 原样打包（`includeBaseDirectory=false`，解压即用）。

| 行为 | 绿色版 |
|---|---|
| 启动 | 解压后双击 `Sparrow.App.exe`，自包含，不需要装 .NET |
| 单实例 | 与安装版共用 `Sparrow.SingleInstance` 互斥量，两者只能开一个 |
| 用户数据 | 与安装版**共用** `%LOCALAPPDATA%\Sparrow`（设置 / 剪贴板 / 模型 / 录制） |
| 自动更新 | ❌ 提示「当前不是安装版」。`UpdateService.IsInstalledCopy()` 要求注册表的 `InstallPath` 等于程序目录 |
| 控制面板 | 不出现，也没有卸载项（`UninstallDisplayIcon` 只对安装版有意义） |
| 卸载 | 删目录；想彻底干净再删 `%LOCALAPPDATA%\Sparrow` |
| 索引服务 | 设置页仍可安装，但服务指向绿色包所在目录，目录一挪就失效 |

绿色包里的 `Sparrow.App.exe` 自带图标（`ApplicationIcon`），所以不需要额外的
`sparrow.ico`——那个文件只在安装版里给「应用和功能」用。

### 图标

| 位置 | 来源 |
|---|---|
| 安装包 / 卸载器 exe | `src/Sparrow.App/Assets/sparrow.ico`（`SetupIconFile`） |
| 开始菜单、桌面快捷方式 | `{app}\Sparrow.App.exe` 的内嵌图标（`ApplicationIcon`） |
| **设置 → 应用 → 已安装的应用** | `{app}\sparrow.ico`（`UninstallDisplayIcon`） |

控制面板那一项单独指向 `{app}\sparrow.ico` 而不是主程序：主程序被手动删除或被
杀软隔离时，条目不会退回系统通用图标。`sparrow.ico` 含 16–256 共 9 档 32bpp 帧，
控制面板用的 32/48 是原生帧，不会拉伸糊掉。

`tools/verify-installer.ps1` 会断言图标文件落地、且卸载注册项的 `DisplayIcon`
指向它。

### 安装向导外观

#### 两套动效（`-Motion`）

安装向导有两套外观，由 `inno.ps1` / `pack.ps1` 的 `-Motion` 选择，默认 `D`：

| 取值 | 形态 | 页面风格 | 产物 |
|---|---|---|---|
| `D` | 全窗背景动画（596×432），角色靠右、左侧品牌栏 | 浅色，深色字 | `Sparrow-Setup-<版本>.exe` |
| `C` | 左侧竖图动画（202×386），底部海报式落款 | 深色（跟随系统） | `Sparrow-Setup-<版本>-c.exe` |

```powershell
.\build\pack.ps1 -Version 1.0.0 -Motion D    # 默认，发布这个
.\build\inno.ps1 -Version 1.0.0 -SkipPublish -Motion C
```

两者的 `[Code]` 分别在 `build/installer/wizard/wizard-c.iss` 和
`wizard-d.iss`，由 `Sparrow.iss` 按 `WizardMotion` 预处理变量 `#include`。
改动动画只改这两个文件，不要写进 `Sparrow.iss` 的公共 `[Code]`。

- **D**：清空 `WizardImageFile`（否则左侧会留一块实色把背景盖住），
  用 `WizardSetBackImage` 铺满整窗；浅色底所以关掉 `dynamic`。
  只有欢迎页播放，翻页时 `KillTimer` 并换回纯色底，避免表单页正文压在角色上。
  正文用 `ScaleX/ScaleY` 重新排版：26px 左基线、标题 16pt 深蓝、
  正文 9pt 墨灰，和背景图里的 Logo 同一条基线。
- **C**：保留 `WizardImageFile` 竖图，运行时用
  `WizardBitmapImage.PngImage` 逐帧替换；全部页面都播放。

#### 静态素材和帧

两条独立的素材链，**产物都不进仓库**：

```powershell
.\build\installer\make-assets.ps1   # 静态图：纯 System.Drawing，离线可跑
.\build\installer\make-motion.ps1   # 动效帧：需要 ffmpeg
```

约定：

- **源 GIF 进仓库**：`build/installer/assets/motion-source.gif`（2.1 MB）。
  它是唯一不可再生的东西，`make-motion.ps1` 默认就读这个路径；
  换素材时直接替换文件，或临时用 `-Gif` 指定。
- **帧不进仓库**：`motion-c/`、`motion-d/` 已在 `.gitignore` 里。
  C / D 每次视觉迭代都会重生成，提交它们只会让 git 历史无限膨胀。
- **打包时自动补齐**：`build/inno.ps1` 发现静态图缺失就跑 `make-assets.ps1`，
  发现帧缺失就跑 `make-motion.ps1`；两者都补不上时退回静态外观并给出警告，
  **不会中断打包**。`-NoMotion` 可显式跳过错动效。
  对应到 `Sparrow.iss` 是预处理变量 `WizardAnimated`（`1`/`0`）。
- `motion-c/` 输出 `c001..c020.png`（202×386），`motion-d/` 输出
  `d001..d020.png`（596×432），默认 20 帧 / 250ms 一帧，和原 GIF 的 5 秒对齐。
- 100% DPI 下 C 约 1.8 MB、D 约 3.5 MB；帧以 `dontcopy` 方式嵌进安装包，
  安装时解到 `%TEMP%`，用完由 Inno 删除。
- 抽帧优先用 `tools\ffmpeg\ffmpeg.exe`，其次
  `%LOCALAPPDATA%\Sparrow\ffmpeg\ffmpeg.exe`，最后查 PATH。
- 目前只生成 100% 一档，高 DPI 由 Inno 拉伸；要更清晰就给 `make-motion.ps1`
  加多档尺寸，代价是安装包按比例变大。

#### 静态图规格

- 已设置 `DisableWelcomePage=no`：Inno 默认跳过欢迎页，而动效和品牌大图
  都只在欢迎页出现；不打开欢迎页就看不到。
- `WizardImageFile` 是**左侧竖图**，Inno 固定按 164:314 显示。大图提供
  202x386 / 269x515 / 336x643 / 430x824 四档；不要用横图，否则会被硬压进
  竖框，Logo 和文字都会变形。
- 小图是正方形，提供 58 / 77 / 97 / 124 / 159 五档。D 用的是浅色版
  （`wizard-small-light/`，白底 + 深蓝描边），C 用深色版。
- 大图采用左对齐排版：Logo 底板、`Sparrow`、橙色短线、`TOOLBOX`、
  能力清单和作者署名；Logo 按原始比例绘制，不会拉伸。
- Inno 只支持 BMP/PNG **静态图**，不支持 GIF。动画是 `SetTimer` 在运行时
  逐帧换图实现的；全窗背景（497:360）和左侧竖图（164:314）不是一回事。

### 索引服务的升级

索引服务是可选项，由设置页以管理员权限安装。它从 `{app}\index-service` 运行，
升级时 exe 会被占用，所以安装器会：

1. 检测 `SparrowIndexService` 是否存在；
2. 提示用户，并请求管理员权限执行 `sc stop`；
3. 复制新文件；
4. 安装完成后 `sc start`。

如果用户在设置里装过服务，升级时看到一次 UAC 是正常的。

## 三、实测体积（不含 OCR）

| 产物 | 大小 |
|---|---:|
| 发布目录（自包含） | **135.3 MB** |
| `Sparrow-Setup-0.1.0.exe`（动效 D，含 20 帧） | **70.9 MB** |
| `Sparrow-Setup-0.1.0-c.exe`（动效 C，含 20 帧） | **70.1 MB** |
| 同上但 `-NoMotion`（静态向导，无帧） | **68.2 MB** |

安装包体积 ≈ 发布目录经 lzma2/max 压缩后的结果。动效帧只占 1.8–3.5 MB，
差异主要来自压缩率；插件数量变化对体积的影响比帧大得多。

发布目录构成：

| 部分 | 大小 | 说明 |
|---|---:|---|
| 根目录（.NET 运行时 + 应用 + 托管库） | 116.0 MB | 自包含，目标机不需要装 .NET |
| `runtimes/win-x64/native` | 19.1 MB | LLamaSharp 4 套 CPU 变体 + Skia / HarfBuzz / sqlite |
| `plugins/` | 0.2 MB+ | 插件本身很小；OCR worker 另算 |

**已剔除**：第三方包带出来的调试符号。`libSkiaSharp.pdb` 80 MB、`libHarfBuzzSharp.pdb` 20 MB，
发布后不再需要，`publish.ps1` 会统一删掉 —— 这一项把 235 MB 降到了 135 MB。

> `publish.ps1` 现在按 `Directory.Build.props` 里的宿主 TFM 找插件目录。
> 以前写死 `net10.0` 会读到旧目录，导致发布包少插件。

## 四、含 OCR 的体积（OCR 单独分发）

OCR worker 是 Paddle 推理链路，体积远大于宿主本身：

| 产物 | 大小 |
|---|---:|
| 发布目录（含 OCR） | 719.3 MB |
| 安装包（含 OCR） | 约 330 MB |

`plugins/sparrow.plugin.ocr/worker/` 单独就有 583.9 MB：

| 部分 | 大小 | 说明 |
|---|---:|---|
| Paddle 原生库（`paddle_inference_c` / `mklml` / `mkldnn` / `phi`） | ≈ 268 MB | 推理运行时，无法裁 |
| `Sdcb.PaddleOCR.Models.Local(.V5)` | ≈ 131 MB | 内嵌多语言文字模型 |
| OpenCV 原生库 | ≈ 86 MB | 文字检测的预处理 |
| .NET 运行时（自包含） | ≈ 76 MB | 干净机器也能起来 |
| 表格模型 `models/table`（SLANet） | 7.7 MB | 本地表格结构识别 |

> 「安装包 < 80 MB」只对**不含 OCR** 的安装包成立。
> 含 OCR 的完整包是 300 MB 以上，这是 Paddle 推理链路的固定成本。

### 运行时组件（不随包分发的模型）

除了压掉安装包，更彻底的做法是**把模型从包里拿出来按需获取**。清单在
`src/Sparrow.App/Resources/components.json`（随程序集嵌入），由
`src/Sparrow.App/Services/Components/` 里的 `ComponentPackage` / `ComponentCatalog`
解析和校验。

清单记录什么：

- 每个组件有 `id` / `version` / `license`，逐文件写死 `size` 和 `sha256`；
- 启动时只做格式校验，单条写错只跳过该条，不影响其它组件，也不会拖垮启动。

**宿主不内置下载器。** 真实的模型下载由各自的消费方实现；需要联网的插件通过
`IToolHost.Http`（宿主代理）发请求，用户在 **设置 › 模型 › 允许插件联网** 打开后才可用，
宿主只放行 HTTPS 并统一管理连接池与超时：

| 消费方 | 负责的模型 |
|---|---|
| `plugins/sparrow.plugin.ocr/FormulaModelInstaller` | 公式识别（Pix2Text MFR），逐文件核对大小与 SHA-256 |
| `LocalModelManager` | 本地翻译 GGUF 模型 |
| `FfmpegLocator` | FFmpeg 运行时 |

这样插件可以按自己的版本节奏更新、通过 ALC 隔离运行，不必等宿主发版。
如果以后要统一入口，再引入下载器；目前不保留没人调用的 `ComponentStore`。

目录约定仍然有效：

- 组件放在 `%LOCALAPPDATA%\Sparrow\components\{id}`（用户可在「设置 → 通用 → 组件目录」改，
  改后重启生效）；
- 消费方通过环境变量 `SPARROW_COMPONENTS_DIR` 找到组件目录
  （宿主启动时按设置写入；OCR worker 由插件转发同一个值）；
- OCR worker 优先读 `components/ocr-table/models/table`，没有就回落到随包的 `models/table`。

打一个组件包（生成 zip + 可直接粘进清单的条目）：

```powershell
.\build\make-component.ps1 -Id ocr-table -Name "表格结构识别模型（SLANet）" `
    -Version slanet-v1 -License "Apache-2.0（PaddleOCR）" `
    -Prefix models/table `
    -Source plugins\sparrow.plugin.ocr\worker\models\table `
    -BaseUrl https://example.com/components
```

产物在 `artifacts/components/`：`Sparrow-<id>-<version>.zip` 和 `<id>.component.json`。
目前没有自动下载器，zip 用于手动放置到组件目录，或将来接入托管后由消费方下载。

`ocr-table` 目前 `sources` 为空 —— 还没有托管地址，OCR 仍然用随包分发的
7.7 MB 表格模型。等模型有了稳定托管地址，把 `models/table` 从 `publish.ps1`
的产物里排除，安装包就少这 7.7 MB。

## 五、更新（自建更新器）

### 清单格式

更新源根目录放一个 `update.json`：

```json
{
  "version": "1.1.0",
  "installerUrl": "https://github.com/MQGXG/Sparrow/releases/latest/download/Sparrow-Setup-1.1.0.exe",
  "sha256": "…64 位十六进制…",
  "size": 123456789,
  "notes": "修复…",
  "publishedAt": "2026-11-29T12:00:00Z"
}
```

`build/pack.ps1` 会自动计算 `sha256` 和 `size`。`installerUrl` 默认按
`-FeedBaseUrl` + 文件名生成；GitHub Releases 用：

```text
https://github.com/MQGXG/Sparrow/releases/latest/download
```

### 应用里的流程

```text
设置 › 关于 › 更新
  → 读 update.json
  → 比较版本（只比 major.minor.build）
  → 下载到 %LOCALAPPDATA%\Sparrow\updates\
  → 校验大小 + SHA-256
  → 启动 PowerShell 更新助手
  → 主程序退出
  → 助手等主进程结束 → 静默运行安装器 → 重新启动 Sparrow
```

要点：

- **只有安装版能更新**：开发态（`dotnet run`）和绿色版会提示「当前不是安装版」。
  判断依据是 Inno 写入的 `HKCU\Software\MQGXG\Sparrow\InstallPath`。
- **只接受 HTTPS**：`http://localhost` 和 `127.0.0.1` 留给本地调试。
- **必须校验 SHA-256**：安装包和清单来自同一个源，哈希不匹配直接删除。
- 更新源地址保存在 `settings.json` 的 `UpdateFeedUrl`。默认是官方 GitHub Releases，
  可以改成自己的 HTTPS 目录；留空也会回落到官方源。
- 不做增量更新：每次下载完整安装包，逻辑简单，失败也不会留下半个版本。

### 为什么不用新的 exe 做助手

安装器要替换 `Sparrow.App.exe`。如果助手本身也是这个 exe，安装器就覆盖不了它
（Windows 不允许覆盖正在运行的文件）。改用一个独立的小 exe 又要多一个项目、
多一份发布物；系统自带的 PowerShell 正好能完成「等进程退出 → 静默安装 → 重启」。

助手脚本写到 `%LOCALAPPDATA%\Sparrow\updates\apply-update.ps1`，内容固定，
只使用 ASCII 字符，避免 PowerShell 5.1 的编码问题。

### 发布一次更新

1. 改版本号，构建：

   ```powershell
   .\build\pack.ps1 -Version 1.1.0 -SkipOcr -Notes "修复…"
   ```

2. 把这三个文件上传到**同一个** GitHub Release / HTTPS 目录：

   ```text
   Sparrow-Setup-1.1.0.exe
   update.json
   SHA256SUMS.txt
   ```

   `SHA256SUMS.txt` 是 `pack.ps1` 顺带生成的，格式和 `sha256sum` 一致，
   使用者可以自己核对下载到的文件。

3. **Release label 必须选 `None`，不能勾 Pre-release。**
   `update.json` 里的地址是 `releases/latest/download/...`，而 GitHub 的
   `latest` 只指向「最新一个非预发布」的 Release。勾了 Pre-release 之后
   `latest` 会继续指向上一个正式版，**自动更新直接断掉**，且不会有任何报错。

4. 文件名不能改。`update.json` 里的 `installerUrl` 写死了安装包文件名，
   上传后改名就是 404；要改名就重新跑 `pack.ps1` 生成新清单。

5. 确认 `update.json` 里的 `installerUrl` 能从外网访问：

   ```text
   https://github.com/MQGXG/Sparrow/releases/latest/download/update.json
   ```

6. 上传前先跑一遍产物门禁，它会核对版本、文件名、哈希和更新地址：

   ```powershell
   .\tools\check-release.ps1 -Version 1.1.0
   ```

7. 打开旧版本 →「设置 › 关于 › 更新」→ 检查更新，验证下载、安装、重启。
8. 首次升级后确认：热键、托盘、插件目录、设置都还在。

> 版本号只比较 `major.minor.build`。发布和当前安装版相同的版本号，
> 应用不会提示更新——这是预期行为，不是没读到清单。

### 代码签名

没有证书也能安装，但 Windows SmartScreen 会提示「未知发布者」。有证书时：

```powershell
.\build\pack.ps1 -Version 1.1.0 -SkipOcr `
  -SignTool 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.22621.0\x64\signtool.exe' `
  -Certificate 'C:\keys\sparrow.pfx'
```

密码用 `-CertificatePassword`，或提前把证书导入当前用户证书库后改用指纹。

## 六、干净机器验收清单

- [ ] `Sparrow-Setup-<版本>.exe` 安装 → 首次启动 < 3 分钟可导出
- [ ] 安装目录在 `%LOCALAPPDATA%\Programs\Sparrow`，`plugins/` 可写
- [ ] 托盘、全局热键、剪贴板面板都正常
- [ ] 安装/卸载都不动 `%LOCALAPPDATA%\Sparrow` 下的用户数据
- [ ] 卸载后无残留热键注册、无残留 `SparrowIndexService`
- [ ] 升级一次后热键、插件、设置仍可用
- [ ] `update.json` 能从外网访问，SHA-256 与安装包一致
- [ ] OCR 插件单独分发时的目录完整性（`worker/` 里要同时有
      `Sparrow.Ocr.Worker.exe`、`models/table`、原生库和 .NET 运行时）
