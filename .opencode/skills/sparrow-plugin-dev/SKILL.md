---
name: Sparrow Plugin Dev
description: 给 Sparrow 写一个新工具插件时使用：目录结构、plugin.json、依赖边界、宿主 UI SDK、测试。Write a Sparrow tool plugin — layout, manifest, boundaries, testing.
---

# 写一个 Sparrow 插件

插件是**一个目录**：一份 `plugin.json` + 一个程序集。删掉目录宿主照常启动。

## 目录与清单

```text
plugins/
└─ sparrow.plugin.my-tool/
   ├─ plugin.json
   ├─ Sparrow.Plugin.MyTool.csproj
   └─ MyTool.cs
```

- 目录名、`plugin.json` 的 `id`、程序集名三者保持一致。
- `plugin.json` 里声明的工具 ID 必须和代码里 `ITool` 描述符的 ID 一致。
- 新增插件后 App 会自动构建它（`Sparrow.App.csproj` 里有 `plugins\*\*.csproj` 的引用），
  不需要手工登记。

## 依赖边界（最容易踩）

- 只允许 `ProjectReference` 到 `Sparrow.Plugin.Sdk`。**产物里不能出现
  `Sparrow.Plugin.Sdk.dll`**，否则 ALC 会把它当成另一个程序集，`ITool` 类型不匹配，
  表现为「插件加载了但工具不出现」。

  ```powershell
  dir plugins/*/bin/Debug/net10.0*/Sparrow.Plugin.Sdk.dll   # 必须无输出
  ```

- 不要引用 `Avalonia.*`。需要界面时用宿主提供的 UI SDK 组合控件
  （输入框、选择器、列表、进度），不要把任意 Avalonia 控件塞进插件。
- 吃内存或带原生库的依赖（OCR、模型、编码器）不要塞进插件进程，
  走独立 worker 或按需下载的组件（见 `docs/packaging.md` 的「运行时组件」）。

## 实现

- 入口实现 `ITool`：`Id`、`Title`、`Description`、参数定义、`ExecuteAsync`。
- 输入来自 `ToolContext`（剪贴板、文件、参数）；结果用 `ToolResult`。
  不要自己弹窗、不要自己读写宿主设置。
- 需要长期状态时放宿主给的数据目录，不要写 `%LOCALAPPDATA%` 的固定路径。
- 大结果（几十 MB 以上）走结果文件，不要整块塞进返回值。

## 测试

- 纯逻辑（解析、格式化、转换）写单元测试，放 `tests/Sparrow.Tests/`。
- 测试直接构造工具实例，不启动宿主、不依赖真实剪贴板。
- 插件被禁用 / 删除后宿主仍要能启动，这条由边界测试守着，别绕过。

## 完成前

`dotnet build Sparrow.slnx` 0 warning、相关测试通过，并且在宿主里实际点开跑一次。
