# Sparrow 项目约定

Sparrow 是 Windows 桌面工具集合：截图标注、录屏、OCR 翻译、剪贴板历史、本机文件搜索、
局域网互传，以及一个插件工具台。C# 14 / .NET 10 / Avalonia 12，安装包用 Inno Setup 7。

这份文件是给「改这个仓库的人（和 AI）」看的现行规则，不是教程。
细节按下面的路由表去读，不要通读 `docs/`。

## 文档路由（按需阅读）

| 要做的事 | 先读 |
|---|---|
| 找某份文档 | [docs/README.md](docs/README.md)（总索引 + 按任务路由） |
| 改整体结构、加子系统 | [docs/architecture.md](docs/architecture.md) |
| 改插件加载 / 写插件 | [docs/plugin-model.md](docs/plugin-model.md)、[docs/tool-development.md](docs/tool-development.md) |
| 改安装包 / 更新器 / 发版 | [docs/packaging.md](docs/packaging.md) |
| 改界面前先看规范 | [docs/ui-spec.md](docs/ui-spec.md) |
| 改性能敏感路径 | [docs/performance.md](docs/performance.md) |
| 踩到坑、或想避开已知坑 | [docs/pitfalls.md](docs/pitfalls.md) |
| 留下一次改动的验证证据 | [docs/validation/README.md](docs/validation/README.md)（四段格式） |
| 发版前逐条核对 | [docs/release-checklist.md](docs/release-checklist.md) |

## 高频红线

1. **不要碰用户正在运行的 Sparrow。** 应用有 `AppMutex=Sparrow.SingleInstance`，
   第二个实例会直接退出；正式安装包会尝试关闭正在运行的应用。
   验证安装器一律用 `tools/verify-installer.ps1`（同一份 `.iss` 用 `/DTestInstall`
   编到临时目录），不要双击 `artifacts/installer/` 里的正式包。
2. **不碰用户数据。** `%LOCALAPPDATA%\Sparrow`（设置、剪贴板库、模型、录制）
   和 `%ProgramData%\Sparrow`（索引）不属于安装目录。安装、卸载、更新、
   跑测试都不得删除或改写它们。
3. **插件优先。** 新能力先判断能不能做成插件（`plugins/<id>/` + `plugin.json`）；
   只有「所有工具都要用、且必须由宿主提供」的能力才进宿主（见 ADR-001/002）。
4. **不要把模型、二进制塞进仓库。** 运行时依赖按需下载，仓库只放清单和脚本：
   清单在 `components.json`，下载/校验由各自的消费方实现
   （见 `docs/packaging.md` 的「运行时组件」）。
5. **打包不做单文件 / trimming / AOT。** 会破坏插件 ALC 与动态加载。
6. **递归删除要小心。** 测试和脚本里的路径必须是自己创建、核对过绝对路径的目录；
   删之前先确认它不在用户目录、盘根或数据目录下。

## 构建与测试

```powershell
dotnet build Sparrow.slnx                 # 全量构建（0 warning 是硬要求）
dotnet test tests/Sparrow.Tests/Sparrow.Tests.csproj
.\build\run.ps1                           # 构建并启动开发态（默认 Debug）
```

- **只跑受影响的测试**：`dotnet test ... --filter "FullyQualifiedName~关键词"`。
  全量套件约 1 分钟，发版前才跑。
- 修 bug 先写能复现的失败用例，再改实现；同类入口一并检查，不在症状处加特判。
- 界面改动要看真实渲染结果，不能只看编译通过。

## 安装包与发版

```powershell
.\build\pack.ps1 -Version 0.2.0 -SkipOcr        # 发布 + 安装包 + update.json + SHA256SUMS
.\build\pack.ps1 -Version 0.2.0 -Motion C       # 备选外观（产物带 -c 后缀）
.\tools\verify-installer.ps1 -WorkDir build\verify-installer   # 真装真升级
.\tools\check-release.ps1 -Version 0.2.0        # 产物一致性门禁
```

- 安装向导素材（静态图、动效帧）是产物，不进仓库；`inno.ps1` 发现缺失会自动生成，
  补不上就退回静态外观，不阻塞打包。
- 发版必须做：更新 `docs/packaging.md` / `docs/release-checklist.md` 中受影响的说明，
  更新 README 截图，跑 `verify-installer.ps1` 与 `check-release.ps1`，CI 全绿。
- GitHub Release 的 label 必须是 **None**，不能勾 Pre-release：
  `update.json` 走 `releases/latest/download`，勾了就断更新。
- `update.json` 与安装包必须放在**同一个** release，文件名不能改。

## 编码

- 文本文件一律 UTF-8；含中文的 `.ps1` 必须带 UTF-8 BOM（Windows PowerShell 5.1
  否则会把中文注释解析成乱码甚至语法错误）。
- `.iss` 含中文时同样存 UTF-8 with BOM。
- 控制台输出乱码时先按正确代码页重读，别据此判断文件内容。

## 工作区与提交

- `artifacts/` 是构建产物（已忽略）；任务级构建放 `build/<任务名>/`。
- 临时文件、探针、截图放临时目录并自己清理，收尾检查 `git status --short`。
- 提交信息：`type(scope): 中文说明`，一次提交一件事；正文说清为什么、
  验证了什么、没验证什么。
- 只提交本次改动涉及的文件；不要顺手格式化无关文件。

## 说「做完了」之前

构建通过、跑过受影响的测试、界面改动看过实际渲染、安装相关改动跑过
`verify-installer.ps1`。汇报时写清验证了什么、没验证什么。
有量化结果的改动（性能、准确率、体积、资源占用），在 `docs/validation/`
按四段格式留一份记录，不要只写在提交信息里。
