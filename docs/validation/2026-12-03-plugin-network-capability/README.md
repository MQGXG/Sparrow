# 插件网络能力：公式识别模型可以下载了

2026-12-03，Windows 11 专业工作站版 10.0.28000，Release 构建（.NET 10 / Avalonia 12）。
机器：i5-13400 / 32 GB / 2560×1440。

## 改之前

设置页能点到「公式模型 → 下载」，点下去只显示「当前环境不支持：网络访问（宿主未启用）」。
每次启动都有一条日志：

```
[09:02:03.057] WARN 工具 sparrow.ocr.formulaModel 当前不可用：当前环境不支持：网络访问（宿主未启用）
```

下载实现本身是完整的（hf-mirror → huggingface，逐文件核对大小与 SHA-256，临时目录原子替换），
但它声明的 `Requires = PlatformCapability.Network` 永远无法满足：

- `HostPlatformCapabilityProbe` 在 `ToolCatalog` 里只拿到 `ai`，`http` 是 null，`Network` 永不授予；
- `ToolHost.Http` 写死 `DisabledHttpAccess.Instance`，`IsAvailable` 恒为 false。

宿主的 `IHttpClientAccess` 在整个仓库里只有这一个空实现，而行设置里也没有对应的开关——
「插件自己实现下载」这条分工在缺了宿主能力之后走不通。

## 改之后

新增 `HostHttpAccess`，把网络能力真正交给插件，开关是 **设置 › 模型 › 允许插件联网**（默认关）。

| 检查项 | 结果 |
|---|---|
| 开关关闭（默认） | 工具仍标记不可用，下载按钮禁用，状态文案提示先打开开关 |
| 开关打开后重启 | 启动日志里 `sparrow.ocr.formulaModel` 的警告消失（同轮只剩 `svg.prompt` 的 AI 未配置） |
| 三个下载地址 | HTTP 200；encoder 87,510,770 B、decoder 32,026,253 B 与代码常量一致 |
| 三个文件真下 120 MB | 大小全对，SHA-256 全对（耗时 97.7 s） |
| UI 开关 | 点击一次 `settings.json` 的 `AllowPluginNetwork` 由 True 变 False，再点回 True |

日志对照（同一天、同一个日志文件）：

```
[14:13:42.802] WARN 工具 sparrow.svg.prompt 当前不可用：当前环境不支持：AI 模型（未配置）
（formulaModel 那条已消失）
```

## 怎么测的

1. 设置里打开开关后重启 Release 构建，检查 `%LOCALAPPDATA%\Sparrow\logs\sparrow-20261203.log`
   最新一轮启动是否还有 `formulaModel` 的 WARN。
2. 用 `Invoke-WebRequest -Method Head` 核对三个 URL 的 `Content-Length`。
3. 用 `Invoke-WebRequest -OutFile` 真下三个文件到临时目录，`Get-FileHash -Algorithm SHA256`
   与 `FormulaModelInstaller.Files` 里的常量逐条比对，完成后删除临时目录。
4. 用 UI Automation 打开 工作区 → 设置 → 模型，按「允许插件联网」标签的矩形定位开关，
   `mouse_event` 点击后读 `settings.json`，再点一次复原。
5. 单元测试：`HostHttpAccessTests`（4 组：默认跟随设置 / 关闭时报错 / 拒绝非 HTTPS / 透传请求）、
   `PlatformCapabilityProbeTests.网络启用后_满足网络能力`、
   `SettingsViewModelTests.未开启插件联网时不能下载公式模型`。

## 没验证什么

- **没有在应用里点完整的 120 MB 下载**：验证的是「能力接通 + 地址与哈希正确」，
  应用内的进度回调、取消、断网重试没有真机跑过。
- 没有测下载完成后 `FormulaModelTool` 的「已安装」判定与截图里实际识别公式的效果。
- 没有测多个联网插件并发请求时的连接池行为。
- 开关只放行 HTTPS，但没有做域名白名单；恶意插件本身就在进程内运行，
  这里的边界是「用户同意」而不是沙箱。
- 只在这台机器、单个网络环境（hf-mirror 可达）下验证；huggingface 直连分支没触发。
