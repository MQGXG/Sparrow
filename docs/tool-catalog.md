# 工具清单（Tool Catalog）

> **这份文档是工具集合的唯一事实来源。** 新增、改名、改状态，只改这里；其他文档引用它，不复制它。

工具集合不是一张平铺的列表，而是一张**输入 × 输出矩阵**。矩阵决定了哪些工具能互相接力，也暴露了集合里缺什么。

> 文件搜索、局域网互传、截图、屏幕录制是宿主能力，不是工具，不在本表；分类见 [`plugin-inventory.md`](plugin-inventory.md) 第二节。

---

## 一、工具的组织模型

一个工具 = 一个函数，签名固定：

```text
Tool : InputShape × Params → OutputShape
```

**任何工具都不得引入第四种要素**（不改窗口、不改主题、不注册快捷键、不直接读写数据库）。这保证「加工具不改壳」。

### 1.1 输入形态

| 形态 | 含义 | 典型来源 |
|---|---|---|
| `Text` | 纯文本 / 代码 | 剪贴板、选区、手输、上一个工具 |
| `RichText` | 带格式文本（HTML / RTF） | 剪贴板 |
| `Image` | 位图 | 剪贴板、截图、文件拖入 |
| `Files` | 一个或多个路径 | 拖入、文件选择器、剪贴板文件 |
| `Selection` | 当前前台应用选中的文本 | UI Automation |
| `Nothing` | 无输入（生成类工具） | 手输参数 |

### 1.2 输出形态

| 形态 | 含义 | 可被谁消费 |
|---|---|---|
| `Text` | 纯文本 / 代码 | 所有 `Text` 输入工具、剪贴板、保存 |
| `Svg` | SVG 源码 | SVG 预览、SVG→PNG、保存 |
| `Image` | 位图 | 图片工具、OCR、保存 |
| `FileSet` | 一组文件 | 文件工具、打开所在位置 |
| `Table` | 二维表格 | 导出 CSV、复制为 TSV |

### 1.3 矩阵（谁接谁）

行 = 输出，列 = 输入。`✅` = 可直接接力。

| 输出 ↓ \ 输入 → | Text | RichText | Image | Files | Selection |
|---|:--:|:--:|:--:|:--:|:--:|
| **Text** | ✅ | | | | |
| **Svg** | ✅ | | | | |
| **Image** | | | | | |
| **FileSet** | ✅ | | | | |
| **Table** | ✅ | | | | |

读法：`Svg` 输出可以喂给任何吃 `Text` 的工具（因为 SVG 源码就是文本），但不能直接喂给吃 `Image` 的工具——必须先经 `svg → png` 转换。**这条约束让接力链不会出现隐式转换。**

### 1.4 每个工具 = 一个插件

本表里的每一行，**在工程上都是一个独立的插件目录**：

```text
工具 ID   sparrow.json.format
插件 ID   sparrow.plugin.json-format        ← 由工具 ID 机械推导
目录       plugins/sparrow.plugin.json-format/
```

推导规则：`sparrow.<分类>.<动作>` → `sparrow.plugin.<分类>-<动作>`（点换横线，节点头加 `plugin`）。

因此本表的每一行都自动获得：

```text
可以单独禁用      settings.json 的 disabledPlugins
可以单独删除      删目录即可，宿主零改动
可以单独升级      各自的依赖互不影响
```

**例外的只有一种**：一个插件声明多个工具（`plugin.json` 的 `tools` 数组有多项）。目前每个插件都只声明一个工具；OCR 的单张 / 多张已经合并成同一个 `sparrow.ocr.image`。

**不进本表的一类**：**会话型采集**（目前只有屏幕录制）。它没有「一次调用」的输入/输出签名，
属于宿主运行时，与截图、滚动拼接同级，既不出现在工具矩阵里，也不作为插件分发。
判定依据见 [`plugin-model.md`](plugin-model.md#为什么屏幕录制不是插件2026-11-25-结论)；
录制产物的后处理（转 GIF / 压缩 / 裁剪 / 抽帧）仍然是插件。

插件机制细节见 [`plugin-model.md`](plugin-model.md)。

---

## 二、状态图例

| 标记 | 含义 |
|---|---|
| `P0` | 本期必做，进入 M0–M1 |
| `P1` | 下期，M2–M3 |
| `P2` | 候选池，未排期 |
| `✂` | 已评审砍掉，保留记录防止重复讨论 |
| `✅` | 已实现 |
| `🚧` | 实现中 |

---

## 三、工具总表

### 3.1 剪贴板 · Clipboard

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 | 备注 |
|---|---|---|:--:|:--:|---|---|
| `sparrow.clipboard.snippet` | 固定片段 | Nothing | Text | P1 | ⬜ | 长期保留的常用文本 |
| `sparrow.clipboard.merge` | 合并多段 | Nothing | Text | P2 | ⬜ | 多选历史按序拼接 |
| `sparrow.clipboard.sync` | 跨设备同步 | — | — | ✂ | — | 违反本地优先 |

> **剪贴板历史已升级为工作区独立页**（`工具 / 剪贴板`；最近使用保留为工具墙顶部 chips），不再是一个工具：
> 收藏、标签、自动分类、缩略图、删除都需要对宿主数据的读写与富 UI，
> 做成插件只能得到一个纯文本列表。旧的 `sparrow.clipboard.history` 工具与插件目录已删除。

### 3.2 文本 · Text

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 | 备注 |
|---|---|---|:--:|:--:|---|---|
| `sparrow.text.transform` | 文本变形 | Text | Text | P1 | ⬜ | 大小写 / 去空行 / 去重 / 排序 / 反转 |
| `sparrow.text.replace` | 批量替换 | Text | Text | P1 | ⬜ | 支持正则、支持多组规则 |
| `sparrow.text.extract` | 正则提取 | Text | Text / Table | P1 | ⬜ | 提取分组为行 |
| `sparrow.text.count` | 字数统计 | Text | Table | P2 | ⬜ | 字符 / 词 / 行 / 中文字数 |
| `sparrow.text.script` | 文本脚本 | — | — | ✂ | — | 要沙箱，成本远超收益 |

### 3.3 JSON · Json

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 | 备注 |
|---|---|---|:--:|:--:|---|---|
| `sparrow.json.format` | JSON 格式化 | Text | Text | **P0** | ⬜ | mode: 格式化 / 压缩 / 校验；错误定位到行列 |
| `sparrow.json.toCode` | 转 C# 类 | Text | Text | P1 | ⬜ | 生成 record / class |
| `sparrow.json.query` | JSONPath 查询 | Text | Text | P1 | ⬜ | 路径输入 + 结果高亮 |
| `sparrow.json.diff` | JSON 对比 | Text | Table | P2 | ⬜ | 需要三栏 UI，成本高 |
| `sparrow.json.yaml` | JSON ↔ YAML | Text | Text | P2 | ⬜ | 先看 M1 后是否有真实需求 |

### 3.4 文件 · Files

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 | 备注 |
|---|---|---|:--:|:--:|---|---|
| `sparrow.files.rename` | 批量重命名 | Files | FileSet | P1 | ⬜ | 预览 + 冲突检测 + 撤销 |
| `sparrow.files.hash` | 文件哈希 | Files | Table | P1 | ✅ 插件 `Files Hash`：MD5 / SHA1 / SHA256 / SHA512，流式计算 | `sparrow.plugin.files-hash` |
| `sparrow.files.path` | 路径处理 | Text | Text | P1 | ⬜ | 转斜杠 / 提取文件名 / 拼接 |
| `sparrow.files.duplicate` | 重复文件查找 | Files | Table | P2 | ⬜ | 需要索引，收益不确定 |

### 3.5 图片 · Images

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 | 备注 |
|---|---|---|:--:|:--:|---|---|
| `sparrow.images.convert` | 格式转换 | Image | Image | P1 | ✅ M2 完成：PNG / JPEG / WebP，落盘由宿主「保存」完成 | 输出 ImagePayload（编码后字节），不是 FileSet——插件不写盘（契约） |
| `sparrow.images.resize` | 缩放 | Image | Image | P1 | ✅ M2 完成：按最长边 / 按百分比，输出 PNG | 矩阵缺口已补：Image 输出有工具消费了 |
| `sparrow.images.pickColor` | 取色 | Image | Text | P1 | ⬜ | 拾色器 + HEX / RGB |
| `sparrow.images.qr` | 二维码 | Text | Image | P2 | ⬜ | 生成 + 识别 |
| `sparrow.images.batch` | 批量处理 | — | — | ✂ | — | 是另一个产品 |

### 3.6 文字识别 · OCR

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 | 备注 |
|---|---|---|:--:|:--:|---|---|
| `sparrow.ocr.region` | 区域识别 | Nothing | Text | **P0** | ⬜ | 圈选 → 识别 → 可接力 |
| `sparrow.ocr.image` | 图片文字识别 | Images | Text | **P0** | ✅ PP-OCRv5；单张 / 多张同一工具 | 剪贴板、拖入、选图都走图片集；多张按文件名分节 |
| `sparrow.ocr.formula` | 公式识别 | Images | Text | P1 | ✅ Pix2Text MFR 1.5（本地 ONNX，按需下载约 120 MB） | 一张图 → LaTeX + 置信度；低于 0.9 提示核对；可复制为 LaTeX / Markdown / Word(MathML)，截图窗口与工具台结果区用同一套格式规则 |
| `sparrow.ocr.formulaModel` | 公式识别模型 | Nothing | Text | P1 | ✅ 按需下载约 120 MB | 在工具台运行一次；缺模型时截图会提示先装 |
| `sparrow.ocr.table` | 表格识别 | Image | Table | P2 | 🚧 由 `sparrow.ocr.image` 的「表格」整理模式先垫上（Tab 分隔文本） | 独立工具 + TablePayload 渲染器等 M2 |

> **多语言**：OCR 插件按 `language` 参数切换 PP-OCRv5 的 12 组识别模型
> （`ch`/`en`/`ja`、`ru`/`uk`/`be`、`ko`、`ar`/`fa`/`ur`、`th`、`el`、`hi`、`ta`、`te`、`fr`/`de`/`es` 等），
> 检测与方向分类模型共用。
>
> **整理模式（`layout` 参数）**：`按行`（默认，聚行 + 行内按 X，块间空格）、
> `原文`（worker 原始全文）、`按位置`（空格近似还原水平排版）、
> `表格`（行阈值收紧一半，Tab 分隔列，可直接粘贴进 Excel）。
> 算法移植自 OmniSeeker 的 `OcrTextSorter`；行框（截图叠加层的点行复制）在所有模式下共用同一套聚类。

> **一张卡，1..N 张图**：输入形态是 `Images`（图片集），剪贴板单图、拖入多图、
> 「添加图片…」多选都归一到这里；单张输出纯文本，多张按 `## 文件名` 分节。
> 工具页用缩略图条展示已选图片，点缩略图看大图。
>
> **OCR 是唯一进独立进程的工具**（Paddle 原生约 78MB + OpenCV 38MB）。主进程不加载它，首次使用时启动子进程，用完退出。见 [`architecture.md`](architecture.md#ocr-为什么独立进程)。
>
> **多张复用同一个 worker 进程**：worker 协议是「多帧 stdin、每帧一行 stdout」，
> 单张调用方只写一帧再关 stdin，行为与旧协议一致；多张则在一个会话里连续识别，
> 模型只初始化一次（每张图重启会多花 1–3 秒）。

> **已知限制（M1）**：PP-OCRv5 对**文本块内部**的空格识别不稳定，
> 实测 `HELLO OCR 麻雀 123` 可能输出 `HELLOOCR麻雀123`。
> 插件已经按坐标重排多块/多行（`OcrTextComposer`），但单块内部的空格无法恢复；
> 彻底解决需要换 PaddleOCR-VL（输出 Markdown，保留空格），代价是需要 GPU。

### 3.7 SVG

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 | 备注 |
|---|---|---|:--:|:--:|---|---|
| `sparrow.svg.trace` | 图片描摹 | Image | Svg | P1 | ⬜ | 千万色 → 调色板量化 → 路径拟合 |
| `sparrow.svg.preview` | SVG 预览 | Svg | Image | M1.3 | ✅ | 宿主内置 Svg.Skia 5.1.1，不是插件 |
| `sparrow.svg.optimize` | SVG 优化 | Svg | Svg | P2 | ⬜ | 去冗余属性 / 合并路径 |
| `sparrow.svg.prompt` | 提示词生成 SVG | Text | Svg | M1.3 | ✅ | 走宿主 `IAiClient`，宿主清洗后预览 |

### 3.8 开发 · Dev

低成本工具，用来验证「加工具不改壳」。除 P0 外全部 M1。

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 |
|---|---|---|:--:|:--:|---|
| `sparrow.dev.base64` | Base64 编解码 | Text | Text | P1 | ✅ |
| `sparrow.dev.url` | URL 编解码 | Text | Text | P1 | ⬜ |
| `sparrow.dev.timestamp` | 时间戳转换 | Text | Text | P1 | ⬜ |
| `sparrow.dev.guid` | GUID 生成/解析 | Nothing | Text | P1 | ⬜ |
| `sparrow.dev.jwt` | JWT 解析 | Text | Text | P1 | ⬜ |
| `sparrow.dev.hash` | 文本哈希 | Text | Text | P1 | ⬜ |

### 3.9 AI（可选基础设施）

**翻译已落地（M1.3）；其余 P2。不配置任何模型时，执行会提示「先配置模型」，不影响其他工具。**

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 |
|---|---|---|:--:|:--:|---|
| `sparrow.text.translate` | 翻译 | Text | Text | M1.3 | ✅ |
| `sparrow.ai.explain` | 解释代码/报错 | Text | Text | P2 | ⬜ |
| `sparrow.ai.summarize` | 总结 | Text | Text | P2 | ⬜ |
| `sparrow.ai.redraw` | 视觉重绘 | Image | Svg | P2 | ⬜ |

### 3.10 窗口 · Window

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 | 备注 |
|---|---|---|---|:--:|:--:|---|
| `sparrow.window.pin` | 窗口置顶 | Nothing | Text | M2 | ✅ 完成 | DeskPins 式：全屏拾取（图钉光标、右键/Esc 取消、穿透宿主面板）+ 标题栏图钉（点击取消，退出恢复）；拾取与图钉走宿主通用 `IWindowOverlay` |

### 3.11 会话型采集（宿主能力，不是工具）

> **本节不进工具矩阵。** 它没有「一次调用」的签名，属于宿主运行时；
> 与截图、滚动拼接同级，不推导插件 ID、不出现插件目录。
> 判定依据见 [`plugin-model.md`](plugin-model.md#为什么屏幕录制不是插件2026-11-25-结论)。

| 能力 | 入口 | 产物 | 阶段 | 状态 | 备注 |
|---|---|---|---|:--:|---|
| 屏幕录制 | `Ctrl+Alt+Shift+R`（设置页可改）/ 托盘 → 设置面板 | MP4（H.264+AAC）/ MKV / MOV / GIF / APNG | P2 | 🚧 MVP | 启动面板（区域/窗口/全屏、MP4/MKV/MOV/GIF/APNG、6 档画质、编码级别、GOP、帧率 30/60/90/120/144（按分辨率自动上限：720p 144 / 1080p 120 / 1440p 60 / 4K 30）、延时开始、录制时长、保存目录/文件名、光标半径/颜色/透明度/阴影、系统声音/麦克风、图文水印）+ 区域录制 = 截图工具条保持原样 + 录制中在其下方多一条紧凑录制条（停止/暂停/计时/麦克风/系统声/复制/更多，开始仍用截图条上的红点）+ **全屏/窗口的独立录制条与截图条共用同一套视觉规格**（32px 按钮 / 20px 线性图标 / 40px 高 / 圆角 10 / 六点拖拽把手 / 时钟图标 + 等宽计时）+ 红框画在录制区域外侧（截图可见、视频不可见）+ 工具条可拖动、自动移到选区外 + 录制中画笔/箭头/文字实时标注（会进视频）+ OCR/翻译在录制中隐藏 + 停止后可一键把录屏文件复制到剪贴板（对齐 Snow-shot 的 Copy recording）+ 自动硬件编码（按显卡选 NVENC/AMF/QSV，逐个试编；失败回退 MF → libx264），录制面板可手动指定并记住（settings.json 的 RecordEncoder）+ 录制中用 `SetWindowRgn` 把截图窗口裁成「工具条 + 选中标注工具时的选区」，其余区域从窗口区域层面让开鼠标（`WM_NCHITTEST → HTTRANSPARENT` 只对同线程窗口生效，跨进程点击会被吃掉），录制中可正常操作电脑+ 全屏/窗口底部控制条（同样支持停止并复制）+ WASAPI 音频 + ffmpeg 编码/合并 + GIF；录制中打开的命令面板/工作区/剪贴板/图钉/截图遮罩都会进入视频（对齐 Snow-shot），只有 toast、倒计时、水印编辑、窗口拾取排除；摄像头画中画需设备 |

### 3.12 视频后处理（插件）

> 录制结束后产物以 `FileSetInput` 进入这些工具：一次调用、纯计算、可并发、可卸载，符合插件契约。
> 它们与录制本身解耦——没有录制功能也能对本地视频文件使用（拖入文件即可）。

| ID | 名称 | 输入 | 输出 | 阶段 | 状态 | 备注 |
|---|---|---|---|:--:|:--:|---|
| `sparrow.video.toGif` | 视频转 GIF | Files | Files | P2 | ✅ | palettegen/paletteuse，帧率/最长边可选 |
| `sparrow.video.compress` | 视频压缩 | Files | Files | P2 | ✅ | 质量（低/均衡/高）+ 分辨率（原尺寸/1080p/720p），ffmpeg 重编码 |
| `sparrow.video.trim` | 视频裁剪 | Files | Files | P2 | ✅ | 起止时间点；`-c copy` 快速裁剪，多文件 |
| `sparrow.video.frames` | 抽帧 | Files | Files | P2 | ✅ | 按固定间隔导出 PNG |

---

## 四、集合的缺口分析

矩阵不是装饰，它直接告诉你下一步该补什么。

| 观察 | 结论 |
|---|---|
| ~~`Image` 输出没有工具消费~~ | **已补**（M2）：`convert` / `resize` 接收 Image；截图 → 缩放 → 转格式 → 复制走成立 |
| `RichText` 输入无人使用 | 剪贴板历史只存纯文本，是有意的简化；RichText 等真实需求出现再做 |
| `Table` 只有输出没有输入 | 「表格」整理模式先以 Tab 分隔文本垫上；等 Table 输入工具达到 2 个再抽象 |
| `Files` 输入侧工具偏少 | 文件域是 P1 洼地，但优先级低于 SVG（SVG 是产品起源） |
| 视频没有输入/输出形态 | 录制本身不做工具（宿主会话）；录制产物走 `Files`，所以视频后处理插件不需要新形态，正好补 `Files` 域 |
| `Selection` 平台差异大 | 只有 Windows 能稳定拿前台选区；macOS 需要辅助功能授权 |

### 4.1 接力链（已验证会成立的组合）

```text
截图 → OCR → 文本 → JSON 格式化 → 复制
截图 → OCR → 文本 → 翻译(AI 开) → 复制
图片 → SVG 描摹 → SVG 预览 → 导出 PNG
文件 → 文件哈希 → 表格
```

每条链都满足矩阵约束：**相邻两步的输出形态 ⊆ 下一步的输入形态**，无需隐式转换。

### 4.2 接力环路的防护

理论上可以构造 `OCR → 翻译 → OCR`（因为都是 Text）。为防止无限套娃：

```text
每个 ToolContext 带 TraceId + Depth
Depth > 3 时禁止「发送到其他工具」，只保留复制/保存
```

细节见 [`context-model.md`](context-model.md#流转与环路保护)。

---

## 五、维护规则

1. **新增工具先加到这里**（哪怕还没写代码），标记 `P2`。表里有记录，才不会重复讨论。
2. **ID 一旦进入 P0 就不能改**。它会出现在设置、历史库、配置里。
3. **ID 格式固定**：`sparrow.<分类>.<动作>`，全小写，动作用单个词，不加版本后缀。
4. **每个工具必须有唯一的输入形态和输出形态**。写不出这两列，说明它还没想清楚。
5. **砍掉的工具不删除，标 `✂`**，附一句原因。防止半年后又有人提。
