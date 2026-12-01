# tools/ — 开发探针与运行依赖

本目录**不是产品代码**，不参与 `Sparrow.slnx` 的构建、测试、CI 和发布。
这里的程序用于在真实机器上验证某项底层能力，结论沉淀到 `docs/` 对应文档。

## 探针

| 目录 | 用途 | 相关文档 |
|---|---|---|
| `LertaroIndexProbe/` | 索引结构与查询性能：复用 Lertaro 的 MFT 扫描、列式 Snapshot 与查询实现，验证百万级记录能否建得起来、查得快不快 | `docs/architecture.md`、`docs/performance.md` |
| `MftProbe/` | 极小 MFT 解析探针：以管理员权限顺序读取 `$MFT`，统计条目、类型和耗时，用于回答「后台服务扫描 MFT 有多快、能否独立运行」 | `docs/architecture.md` |
| `PipeProbe/` | Lertaro 命名管道 / 服务查询探针：验证提权索引服务与宿主之间的请求、状态、重建与删除流程 | `docs/architecture.md` |
| `RapidOcrProbe/` | RapidOcrNet 与 PaddleOCR 的运行时对比探针，验证 `Sparrow.Ocr.Worker` 的协议是否可行 | `docs/ocr-engine-comparison.md` |
| `SelectorProbe/` | UI 元素拾取探针：验证窗口候选、UIA / MSAA 元素树、路径选择与高亮 | `docs/capture.md`、`docs/performance.md` |
| `ShellMenuProbe/` | 原生 Shell 右键菜单探针：验证 `IContextMenu3` 与第三方菜单扩展（7-Zip / WPS 等）在当前环境是否可用 | `docs/ui-spec.md` |

## 约定

- **不加入解决方案**：探针不随 `dotnet build Sparrow.slnx` 构建，避免拖慢 CI 和产生额外运行库。
- **内部 API**：`LertaroIndexProbe`、`PipeProbe` 需要访问 `Lertaro.Core` 的 internal 类型，
  由 `src/third_party/Lertaro/Core/Core.csproj` 的 `InternalsVisibleTo` 显式放行，
  不再伪装成上游的 `Lertaro.Core.Tests`。
- **MftProbe 的副本**：`MftProbe/MftParser.cs`、`MftDataRunParser.cs` 是 vendor 解析器的
  **独立副本**，故意不引用 `src/third_party/Lertaro`，避免探针结论受宿主改动影响。
  升级 vendor 的 MFT 解析时需要手工同步这两份文件。

## 运行依赖

`tools/ffmpeg/` 是**运行时依赖**而非探针：录屏通过 `ffmpeg.exe` + GPL 动态库编码，
由 `scripts/fetch-ffmpeg.ps1` 下载，`Sparrow.App.csproj` 以 `None` 方式复制到输出目录。
该目录已被 `.gitignore` 忽略，不提交二进制。

`RapidOcrProbe/models/v5/` 需要 `ch_PP-OCRv5_rec_mobile.onnx`（约 15.9 MB）才能运行；
该文件被 `.gitignore` 的 `*.onnx` 规则忽略，不随仓库分发。首次运行前按
`docs/ocr-engine-comparison.md` 的说明从 ModelScope 下载到该目录即可
（`ppocrv5_dict.txt` 已入库，无需另外准备）。
