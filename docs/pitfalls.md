# Sparrow 开发踩坑与避雷指南

本页是**跨子系统的通用红线**，按领域路由到 `pitfalls/` 下的专题。
动某个模块之前先看对应专题；踩到新坑就直接合进专题。

只维护**现行**状态：条目过期就直接改写或删除，不按日期往上堆排障日记，
也不留一次性排查过程——历史在 git 里。

## 通用红线

1. **不要碰用户正在运行的实例。** 应用有 `AppMutex=Sparrow.SingleInstance`，
   第二个实例直接退出；正式安装包会尝试关闭正在运行的应用。
   验证安装器用 `tools/verify-installer.ps1`（`/DTestInstall` 编到临时目录）。
2. **不碰用户数据。** `%LOCALAPPDATA%\Sparrow`（设置、剪贴板库、模型、录制）与
   `%ProgramData%\Sparrow`（索引）不属于安装目录，安装/卸载/更新/测试都不得删除或改写。
3. **插件不能依赖宿主内部类型。** 插件产物里出现 `Sparrow.Plugin.Sdk.dll`
   会让 ALC 加载后 `ITool` 类型不匹配——只允许 `ProjectReference` 到 SDK 项目。
4. **打包不做单文件 / trimming / AOT。** 会破坏插件 ALC 与动态加载。
5. **编码**：文本一律 UTF-8；含中文的 `.ps1` 和 `.iss` 必须带 UTF-8 BOM。
   Windows PowerShell 5.1 没有 BOM 时会把中文注释读成乱码，甚至报语法错误。
6. **递归删除**只针对自己创建、核对过绝对路径的目录；删前确认它不在用户目录、
   盘根或数据目录下。目录联接（junction）会被递归删除穿透，删到它指向的真实内容。
7. **索引服务会锁住安装目录。** 它从 `{app}\index-service` 运行，升级前必须
   `Stop-Service SparrowIndexService`；构建 Release 时也一样。
8. **原生资源要显式释放。** `Bitmap` / `SKBitmap` / `Mat` 占的是 native 内存，
   GC 只能等 finalizer，长生命周期的缓存要 `Dispose`，否则任务管理器里持续上涨。
9. **界面要看真实渲染。** 编译通过不代表画对了：多屏 DPI、主题色、控件裁剪
   都只能在真实窗口里看出来。
10. **静默安装参数必须成套**：`/SILENT /SUPPRESSMSGBOXES /NORESTART /SP- /CURRENTUSER /LOG=…`。
    少一个 `SUPPRESSMSGBOXES`，无人值守的更新会卡在一个没人点的对话框上。

## 领域专题

| 改动领域 | 专题文档 | 典型关键词 |
|---|---|---|
| 构建、测试、脚本、编码 | [build-and-testing.md](pitfalls/build-and-testing.md) | 0 warning、按需测试、PowerShell stderr、BOM、探针 |
| 插件、ALC、程序集边界 | [plugins-and-alc.md](pitfalls/plugins-and-alc.md) | AssemblyLoadContext、isCollectible、SDK 泄漏、卸载 |
| 安装包、更新、发版 | [installer-and-update.md](pitfalls/installer-and-update.md) | Inno 7、向导素材、静默安装、update.json、Pre-release |
| Avalonia 界面、DPI、主题 | [ui-and-avalonia.md](pitfalls/ui-and-avalonia.md) | RenderTargetBitmap、缩放、位图内存、主题资源 |
| 存储、索引、搜索 | [storage-and-index.md](pitfalls/storage-and-index.md) | SQLite WAL、FTS5、MFT 快照、索引服务 |
| 截图、录屏、FFmpeg | [capture-and-recording.md](pitfalls/capture-and-recording.md) | 冻结帧、WGC、硬件编码、大缓冲 |
