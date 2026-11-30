# 插件、ALC 与程序集边界

## 依赖边界

- 插件项目**只允许** `ProjectReference` 到 `Sparrow.Plugin.Sdk`。插件产物目录里
  一旦出现 `Sparrow.Plugin.Sdk.dll`，ALC 会把这个副本当成另一个程序集加载，
  `ITool` 类型和宿主里的不是同一个——表现为「插件加载了但工具不出现」。

  检查：

  ```powershell
  dir plugins/*/bin/Release/net10.0-windows*/Sparrow.Plugin.Sdk.dll   # 必须无输出
  ```

- 插件 csproj 不引用 `Avalonia.*`。插件要界面时用宿主提供的 UI SDK 组合控件，
  不直接拿任意 Avalonia `Control`。
- 宿主源码里不出现具体工具 ID，也不散落插件参数键（由边界测试守着）。

## 项目引用与并行构建

- **App 对插件的 `ProjectReference` 不能写 `plugins\**\*.csproj`。**
  `**` 会把插件私有的子项目（例如 OCR 的 worker）也当成 App 的直接依赖，
  同一个项目在并行构建里被编两次，`obj` 下的 dll 被另一条链路锁住，报
  「文件正被另一进程使用」。正确写法是只引用入口项目：

  ```xml
  <ProjectReference Include="..\..\plugins\*\*.csproj" ReferenceOutputAssembly="false" Private="false" />
  ```

## 卸载与回收

- ALC 是 `isCollectible: true`，但**只有引用计数归零才会回收**。
  插件注册的 Timer、事件订阅、静态回调都要在 `OnDispose` 里断开，
  否则 ALC 被事件源留住，「禁用」只是隐藏，内存还在。
- 卸载顺序：先执行工具自己登记的清理，再 `PluginLoadContext.Unload()`。
- 插件目录被删掉时宿主必须照常启动：扫描阶段就要容忍缺目录、坏 `plugin.json`、
  缺依赖。

## 进程内 vs 进程外

- 纯计算、无原生依赖的小工具走进程内 ALC，省进程省内存。
- 吃内存或带原生库的（OCR、本地模型、媒体编码）走独立 worker 进程：
  崩了不拖垮宿主，也能单独限制内存和超时。
- 进程内插件**不要**长期持有大对象（位图、模型句柄）；宿主没有隔离它的手段。
