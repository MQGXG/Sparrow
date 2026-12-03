# 架构说明（Architecture）

> 这份文档只回答「代码怎么放」。工具本身的行为看 [`tool-catalog.md`](tool-catalog.md)，插件机制看 [`plugin-model.md`](plugin-model.md)，输入模型看 [`context-model.md`](context-model.md)。

---

## 一、设计目标

架构为「**工具集合会持续变多，且每个工具都能独立存在**」服务，不是为「框架很完整」服务。由此推出四条约束：

1. **工具 = 插件**。加工具是加一个插件项目，不是加一个类。
2. **宿主不知道任何具体工具**。宿主的代码里不应出现 `Json`、`Ocr`、`Clipboard` 这类词。
3. **插件只能看到 SDK**，看不到宿主内部结构。
4. **工具崩了不能拖垮壳**（托管异常范围；原生崩溃是已知限制，见 plugin-model）。

---

## 二、项目结构

### 2.1 宿主（3 个项目 + 索引服务 + OCR worker）

```text
Sparrow/
├─ Sparrow.slnx
├─ Directory.Build.props          公共编译设置
├─ Directory.Packages.props       集中包版本（唯一版本来源）
├─ global.json                    锁定 SDK 10.0.103
├─ .editorconfig                  缩进 / 编码 / 换行约定
├─ .github/workflows/ci.yml       Release 构建 + 测试 + 漏洞审计
│
├─ src/
│  ├─ Sparrow.Plugin.Sdk/         ← 契约包，对外发布，向后兼容承诺
│  │  ├─ ITool.cs  IToolHost.cs
│  │  ├─ ToolDescriptor.cs  ToolParameter.cs
│  │  ├─ ToolContext.cs  ToolResult.cs
│  │  ├─ Inputs.cs  Payloads.cs  ClipboardHistory.cs
│  │  └─ Enums.cs
│  │
│  ├─ Sparrow.Plugin.Ui/          ← 可选 UI 契约（不强制插件引用）
│  │  ├─ IToolViewFactory.cs  IToolViewContext.cs
│  │  ├─ PluginSection.cs  PluginHint.cs
│  │  ├─ PluginNumberField.cs  PluginTimeline.cs
│  │  └─ Themes/PluginControls.axaml
│  │
│  ├─ Sparrow.App/                ← Avalonia 壳 + ViewModel + 服务 + 平台互操作
│     ├─ Program.cs  App.axaml(.cs)  App.*.cs（执行 / 截图 / 录制 / AI 分部）
│     ├─ Shell/                   托盘、热键、单实例、剪贴板监听、粘贴注入
│     ├─ Plugins/                 扫描 / 清单 / ALC / 加载 / ToolHost / ToolCatalog
│     ├─ ViewModels/              面板、工作区、剪贴板、设置
│     ├─ Views/ Controls/ Styles/ 截图窗口、工作区、设置、工具条、标注渲染
│     ├─ Overlays/                窗口拾取、录制条、倒计时、Toast
│     ├─ Services/
│     │  ├─ Tools/ToolRunner.cs   ← 工具执行唯一入口（后台 + 超时 + 取消）
│     │  ├─ Clipboard/            ClipboardHistoryStore.*、粘贴服务、分类
│     │  ├─ Recording/            WGC 取帧、WASAPI、ffmpeg 编码
│     │  ├─ Files/MftFileIndex.cs 只读索引快照 + 命名管道查询
│     │  ├─ LanShare/             LocalSend 协议：发现 / TLS / 上传 / 下载
│     │  └─ Capture/              屏幕捕获 / 滚动拼接 / UI Automation
│     ├─ Settings/  History/
│     └─ Converters/
│
│  ├─ Sparrow.IndexService/       ← SYSTEM 权限的 Windows 索引服务（MFT + USN）
│  └─ third_party/Lertaro/        ← MIT vendor：MFT / Snapshot / 文件名查询
│
├─ plugins/                        ← 每个工具一个插件项目（13 个）
│  ├─ sparrow.plugin.json-format/
│  ├─ sparrow.plugin.ocr/
│  │  └─ worker/                  ← 独立进程，stdio 调用，Paddle 模型
│  └─ …
│
├─ tests/
│  ├─ Sparrow.Tests/              主测试（xUnit v3 + Avalonia Headless）
│  └─ Sparrow.Plugin.UiSpike/     P3/P4 UI 契约夹具（被主测试复制成插件样例）
│
├─ tools/                         6 个开发探针 + ffmpeg 运行依赖
│                                 （不参与 slnx / CI，用途见 tools/README.md）
├─ docs/  build/  scripts/
```

### 2.2 项目数量怎么控制

```text
宿主  3 个（Sdk / Ui / App）+ 索引服务（IndexService）+ OCR worker（随 OCR 插件构建）
插件  每个工具 1 个（当前 13 个）
```

听起来项目会变多，但这和「20 个按概念层次拆的项目」是两回事：

| | 按层次拆（已否决） | 按插件拆（现在） |
|---|---|---|
| 项目边界依据 | 概念（Application / Presentation / Infrastructure） | 交付单元（一个工具） |
| 每个项目的内容 | 薄，但互相都要引用 | 厚，只依赖 Sdk |
| 加功能的成本 | 跨 3–4 个项目改代码 | 加一个目录 |
| 删功能的成本 | 留下死代码和空壳项目 | 删一个目录 |
| 编译时间 | 线性增长 | 可增量（未变的插件不重编译） |

**代价**：每个插件项目有约 3–5 个文件是样板（csproj / plugin.json / 一个空类）。

**对策**：计划提供 `dotnet new sparrow-tool` 模板（尚未落地，见 [`tool-development.md`](tool-development.md)）；当前按现有插件目录复制骨架。

### 2.3 宿主级子系统

有些能力不是「一次输入 → 输出」，因此不按插件实现，但仍要有明确边界：

| 子系统 | 位置 | 为什么在宿主 |
|---|---|---|
| 截图 / 录制 | `Views/CaptureWindow.*`、`Services/Recording` | 产生输入、持有 UI 与会话状态 |
| 文件索引 | `Services/Files/MftFileIndex.cs` + `Sparrow.IndexService` | 需要 SYSTEM 权限维护 MFT / USN 索引，宿主只读快照 |
| 局域网互传 | `Services/LanShare` | 常驻监听、TLS 服务端、接收确认与落盘 |
| 剪贴板历史 | `Services/Clipboard/ClipboardHistoryStore.*` | 需要宿主数据读写与富 UI |

**浮动工具条窗口**（截图工具条的录制宿主 / 全屏录制控制条 / 演示工具栏）统一继承
`Overlays/FloatingToolWindow`：无边框置顶不抢焦点、可选捕获排除（不进别的程序录的视频）、
可选输入区域裁剪（窗口比内容大时空白不挡下层点击，`SetWindowRgn`）。
录制条的按钮 UI 在 `Overlays/RecordingBarControl`（UserControl），区域录制内嵌行与
独立窗口共用一份；各宿主只保留自己的会话交互与收尾。分层的参照是 snow-shot 的
`ScreenshotFloatingToolPaletteWindow`（窗口基类）+ `ScreenshotToolPalette`（控件集）。

工具按钮的外观（32×32、图标描边、选中态、色块、分隔线）在 App 级
`Styles/ToolPalette.axaml`，截图工具条与演示工具栏（独立窗口）共用一份；
主题颜色 token 在 `Styles/Tokens.axaml`（唯一颜色来源，测试宿主合并同一份）。
两个坑记在这里：① 独立窗口拿不到 `CaptureWindow` 的局部样式，共享外观必须挂
App 级，否则图标 `Path` 没有 `Stroke`——有几何但画不出来；② `SizeToContent`
窗口的 `Width`/`Height` 是 `NaN`，输入区域换算必须用客户区实际尺寸，否则
`SetWindowRgn` 会得到空区域，整个窗口鼠标穿透（看得见、点不到）。

③ 演示白板的工具栏必须 `Show(owner)` 挂在主窗口名下。两个窗口都是 `Topmost`，
谁最后 `Show`/激活谁在上面；复用路径里多调一次 `window.Show()` 就会把全屏墨迹
窗口提到工具栏之上，整条按钮都点不到（关闭再打开必现，冷启动第一次正常）。
同理，主窗口 `Hide()` 不会连带隐藏独立窗口：关演示要显式收工具栏，且工具栏
只建一次，否则每开关一次就泄漏一条。

**标注共享渲染层**（`Views/Rendering/`）：模型（`IAnnotation` record 族）、几何
（`AnnotationGeometry`）、位图合成（`AnnotationRenderer`，导出用）、**实时自绘**
（`AnnotationPainter`：IAnnotation → DrawingContext）与命中（`AnnotationHitTest`）
五件齐了。截图预览层（NoteLayer，纯几何族走 `AnnotationItemControl` 每条一个自绘
控件，z 序 = Children 顺序）与演示白板（`InkSurface`）消费同一份渲染与命中——
画法一处定义。文本/序号/马赛克/放大镜族仍走控件版（需要排版度量或底图像素），
分批迁移。分层的参照是 WinShun 的 `AnnotationCanvas` / snow-shot 绘图引擎的
「模型 → 渲染中立显示项 → 宿主派生缓存」协议（Sparrow 量级取协议不取性能工程）。

---

## 三、依赖规则（编译器强制）

```text
Sparrow.Plugin.Sdk  → 不依赖任何项目（只允许 BCL + Microsoft.Extensions.*.Abstractions）
Sparrow.App         → 依赖 Sdk；另以 ReferenceOutputAssembly=false glob 引用 plugins/*，
                      只为构建顺序与产物复制，不是运行时依赖
plugins/*           → 只依赖 Sdk；OCR 插件额外引用同目录 worker 子项目
tests/*             → 依赖 App / Sdk 和已接入测试的插件
```

### 3.1 边界断言（不是靠自觉）

`tests/Sparrow.Tests/Plugins/PluginBoundaryTests.cs` 当前自动化 4 条：

```text
1. 宿主源码里不得出现具体工具 ID
2. 宿主源码里不得引用插件命名空间（Sparrow.Plugin.Sdk 除外）
3. 宿主源码里不得散落插件参数键（parameters["..."]）
4. 插件 csproj 不得引用 Sparrow.App
```

另外四条仍是人工 / 构建期检查，尚未进入上述测试：

```text
5. Sparrow.Plugin.Sdk 的 ProjectReference 数量 = 0
6. plugins/* 的 ProjectReference 只能是 Sdk（OCR worker 例外）
7. plugins/* 的 csproj 不得出现 Avalonia
8. Sparrow.App 对 plugins/* 的引用必须是构建期依赖（ReferenceOutputAssembly=false、Private=false）
```

第 1、3 条最有用。边界一旦变成「宿主知道某个插件」，插件化就会慢慢退化成编译期内置。

### 3.2 插件允许与禁止的依赖

| 允许 | 禁止 |
|---|---|
| `System.Text.Json` | `Avalonia.*` |
| `SkiaSharp` / `Svg.Skia` | `Sparrow.App` |
| `Microsoft.Extensions.Logging.Abstractions` | 其他插件 |
| 第三方纯计算库 | `Microsoft.Data.Sqlite`（存储归宿主） |

判断标准：**会不会产生副作用**。纯计算可以直连，副作用必须走 `IToolHost`。

### 3.3 SDK 打包时的坑

插件项目必须这样引用 SDK，否则产物里会拷一份 `Sparrow.Plugin.Sdk.dll`，导致 ALC 加载后 `ITool` 类型不匹配（见 [`plugin-model.md`](plugin-model.md#七alc-隔离的五条铁律)）：

```xml
<ProjectReference Include="..\..\src\Sparrow.Plugin.Sdk\Sparrow.Plugin.Sdk.csproj">
  <Private>false</Private>
  <ExcludeAssets>runtime</ExcludeAssets>
</ProjectReference>
```

---

## 四、工具契约（SDK 里的真实形状）

```csharp
// Sparrow.Plugin.Sdk/ITool.cs
public interface ITool
{
    ToolDescriptor Descriptor { get; }
    Task<ToolResult> ExecuteAsync(ToolContext context, CancellationToken ct);
}
```

**只有两个成员。** 元数据是静态属性（面板搜索不需要加载程序集执行），执行是唯一的副作用入口。

```csharp
public sealed record ToolDescriptor
{
    public required string Id { get; init; }              // sparrow.json.format
    public required string Name { get; init; }            // JSON 格式化
    public required string Category { get; init; }        // json
    public string Description { get; init; } = "";
    public string[] Keywords { get; init; } = [];
    public InputShape Accepts { get; init; }
    public OutputShape Produces { get; init; }
    public PlatformCapability Requires { get; init; }
    public IReadOnlyList<ToolParameter> Parameters { get; init; } = [];
    public int Order { get; init; }
}
```

```csharp
public sealed record ToolResult
{
    public required bool Success { get; init; }
    public IToolPayload? Payload { get; init; }           // 非空即成功
    public ToolError? Error { get; init; }
    public IReadOnlyList<ToolAction> Actions { get; init; } = [];
    public TimeSpan Duration { get; init; }
}
```

### 为什么 `ITool` 只有一个执行方法

| 常见设计 | 问题 |
|---|---|
| `InitializeAsync()` | 让「元数据可见」和「资源就绪」耦合 → 面板必须先加载程序集才能搜索 → 冷启动变慢 |
| `GetParameters()` | 参数表是静态的，放 `Descriptor` 即可 |
| `Dispose()` / `IAsyncDisposable` | 工具实例应无状态；有状态资源（模型、连接）放独立进程或 `IToolHost` |

**工具实例必须无状态、可并发。** 这是让调度器简单的唯一前提，也是让插件能随时卸载的前提。

---

## 五、版本钉死

`Directory.Packages.props` 是唯一版本来源。**以下三个版本禁止「顺手升级」。**

| 包 | 钉死版本 | 为什么不能升 |
|---|---|---|
| `Avalonia` / `Avalonia.Desktop` / `Avalonia.Themes.Fluent` | **12.1.6** | 核心与扩展包版本不同步，见 5.2 |
| `SkiaSharp` | **3.119.4** | 由 `Avalonia.Skia 12.1.6` 决定 |
| `Svg.Skia` | **5.1.1** | 5.2.0 起依赖 SkiaSharp 4.148.0，与 Avalonia 冲突 |

`Avalonia.AvaloniaEdit` 当前未引用；将来接入时钉 **12.0.0**，注意包名不是 `AvaloniaEdit`（那个停在 0.10.12）。

### 5.1 依赖冲突的实证

```text
Avalonia.Skia 12.1.6        → SkiaSharp 3.119.4, HarfBuzzSharp 8.3.1.3
Svg.Skia 5.2.3（最新）      → SkiaSharp 4.148.0,  HarfBuzzSharp 14.2.0   ← 冲突
Svg.Skia 5.1.1              → SkiaSharp 3.119.2,  HarfBuzzSharp 8.3.1.3   ← 兼容
```

SkiaSharp 3.x → 4.x 是 ABI 破坏性升级。NuGet 会把版本统一到 4.148.0，导致 `Avalonia.Skia` 在 4.x 二进制上运行，**编译通过、首次渲染崩溃**。

### 5.2 扩展包版本矩阵

| 包 | 可用最高版 | 处理 |
|---|---|---|
| `Avalonia.Controls.DataGrid` | 12.1.2 | 用到时单独钉 12.1.2 |
| `Avalonia.Controls.ItemsRepeater` | 12.0.0 | 用到时单独钉 12.0.0 |
| `Avalonia.Diagnostics`（DevTools） | 无 12.x | **接入方式需按 Avalonia 12 文档重查**，不要沿用 11.x 的 `AttachDevTools()` |

`Directory.Packages.props` 因此**不能**用 `<AvaloniaVersion>` 一个变量控制所有 Avalonia 包。

### 5.3 插件侧的版本策略

插件**锁自己的依赖版本**，与宿主无关（这正是 ALC 隔离的价值）：

```text
json-format 插件     → System.Text.Json（BCL，跟随宿主 runtime）
svg 插件             → SkiaSharp 3.119.4（必须与宿主一致，因为共享 native）
ocr 插件             → 独立进程，不受此约束
```

**例外**：SkiaSharp 是 native 库，同一进程内只能存在一份。所以多个插件各自带一份 SkiaSharp 3.119.4，运行时仍是同一份 native 库。**这要求所有用 SkiaSharp 的插件必须锁同一个版本**，由 `Directory.Packages.props` 统一强制。

---

## 六、OCR 为什么独立进程

| 事实 | 数字 |
|---|---|
| `Sdcb.PaddleInference.runtime.win64.mkl` | 77.7 MB |
| `OpenCvSharp4.runtime.win` | 38.0 MB |
| PaddleOCR 原生 RID 覆盖 | win-x64 / linux-x64 / osx-x64，**无 arm64** |

三条后果：

1. **主包不可能 < 60MB** → OCR 组件首次使用时下载，不随主包分发。
2. **常驻内存不可能 < 150MB** → 模型不能常驻主进程。
3. **ARM 平台无解** → 明确「OCR 支持 Windows x64 / Linux x64 / macOS x64；ARM 走系统 OCR 兜底或置灰」。

```text
Sparrow.App (主进程)
   │
   └─ Ocr 插件（普通插件，plugins/sparrow.plugin.ocr）
        │  只负责：截图的区域 → 传给 worker → 收文本
        └─ stdio(JSON 长度前缀) ──▶  Sparrow.Ocr.Worker (子进程)
                                      ├─ 加载 Paddle 模型
                                      ├─ 识别
                                      └─ 空闲 60s 自动退出
```

**注意**：worker 是 OCR 插件目录下的子项目，不是独立宿主项目；OCR **插件**本身仍是普通插件（B 档），只是把重活委托给子进程。这样「每个工具都是插件」不破例。

---

## 七、错误与取消约定

所有工具执行统一走 `Sparrow.App/Services/Tools/ToolRunner.cs`，调用方不再直接 `await tool.ExecuteAsync`：

```text
1. Task.Run 到线程池：同步插件（JSON / Base64 / 图片转换）不会阻塞 UI 线程
2. 调用方传 CancellationToken：命令面板 Esc、工作区「取消」按钮都能中断
3. 兜底超时 10 分钟：插件忽略取消时，宿主不会无限等待；超时返回 ToolResult.Timeout
4. 插件异常仍抛给调用方，由 Panel / Workspace 转成 ToolError 并落日志
```

```csharp
var result = await ToolRunner.ExecuteAsync(entry.Tool, context, cancellationToken);
```

**插件不得自己弹窗、不得自己写日志文件、不得读设置文件。** 只能返回结果。
UI 线程未处理异常由 `Dispatcher.UIThread.UnhandledException` 记录并标记 Handled；
后台线程与未观察任务异常写入 `CrashLog`，避免 WinExe 静默退出。

**插件卸载顺序**：`ToolHost.Dispose()` 先执行 `OnDispose` 登记的清理回调，再 `PluginLoadContext.Unload()`。顺序反了会让 Timer / 事件订阅把 ALC 拉住。

---

## 八、决策记录（ADR）

| # | 决策 | 理由 | 何时可推翻 |
|---|---|---|---|
| ADR-001 | 项目按「插件」拆，不按「层次」拆 | 层次拆分带来跨项目引用成本，插件拆分带来独立删除/分发能力 | 不推翻 |
| ADR-002 | **每个工具都是独立插件程序集**（ALC 隔离） | 集合能长期维持小，靠边界不靠自律；能砍、能禁用、能独立演进 | 不推翻 |
| ADR-003 | `ToolResult` 用 `IToolPayload` 而非可空字段 | 可空字段让「发送到其他工具」退化成 null 检查，且无法表达空结果 | 不推翻 |
| ADR-004 | SkiaSharp 钉 3.119.4 | Avalonia 12.1.6 的 ABI 要求；4.x 会运行时崩 | Avalonia 官方升到 4.x 时同步升 |
| ADR-005 | OCR 走独立进程 | 78MB+38MB 原生、无 arm64、模型吃内存 | 换成轻量引擎时 |
| ADR-006 | 不做插件市场、不做插件沙箱 | ALC 不是安全边界；插件必须可信 | 决定支持第三方分发时，需子进程 + 受限 IPC |
| ADR-007 | 内置工具也走插件机制，无双轨 | 双轨必然导致「内置能做的插件做不了」，边界一破就回单体 | 不推翻 |
| ADR-008 | 插件禁用时真卸载（ALC 回收） | 否则「禁用」只是隐藏，内存仍占着 | 不推翻 |
| ADR-009 | 文件索引由独立 Windows 服务维护 | MFT / USN 需要 SYSTEM 权限；宿主只读快照，避免常驻提权 | 改用用户态索引时 |
| ADR-010 | 局域网互传按宿主能力实现 | 常驻监听、TLS 服务端、接收确认与落盘不是无状态工具调用 | 协议改为纯工具调用时 |

---

## 九、日志与数据位置

```text
%LOCALAPPDATA%\Sparrow\                  （Windows）
~/Library/Application Support/Sparrow/   （macOS）
~/.local/share/Sparrow/                  （Linux）
├─ settings.json        普通设置（含 schemaVersion、disabledPlugins、插件设置）
├─ parameters.json      工具参数的上次值（宿主 UI 状态）
├─ clipboard.db         SQLite：剪贴板历史 / 收藏 / 会话
├─ secrets.bin          加密密钥（DPAPI / Keychain / libsecret）
├─ results/{id}.svg     大结果文件（超 256KB 才落盘）
├─ plugins/             用户放入的插件（与安装目录的 plugins 合并扫描）
└─ logs/                按天文件 sparrow-yyyyMMdd.log；当前未自动清理
```

Windows 上另有两处数据：

- `%ProgramData%\Sparrow\indexes`：文件索引快照（只含文件名、路径等元数据）
- `%LOCALAPPDATA%\Sparrow\LanShare`：局域网互传证书与状态

**插件数据隔离**：每个插件的设置存 `settings.json` 的 `plugins.{pluginId}` 节点下，不单独占文件；工具参数另存 `parameters.json`。

**日志红线**：禁止记录完整剪贴板内容、密钥、AI 请求原文。只记 `pluginId` / `toolId` / 耗时 / 结果大小 / 错误类型。
