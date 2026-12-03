# 空闲内存裁剪

> 已被 [`2026-12-03-idle-trim-memory-pressure`](../2026-12-03-idle-trim-memory-pressure/README.md)
> 取代：本轮的「系统内存 < 70% 才裁」条件已移除，其余数据与结论仍然有效。

2026-11-30（测量），Windows 11 专业工作站版 10.0.28000，
Release 构建（.NET 10.0.402 / Avalonia 12.1.6），测量时系统内存占用 45%。

## 改之前

Sparrow 常驻托盘，没有可见窗口时工作集仍然停在 130 MB 上下：

| 时点 | Working Set | 提交内存 |
|---|---:|---:|
| 启动后 10 秒，无窗口 | 134.0 MB | 84.6 MB |

任务管理器「内存」列看到的正是这个量级。它是用户对托盘程序的第一印象，
而且没有任何机制在空闲时把页还给系统。

## 改之后

关掉所有窗口后，安静 20 秒自动裁剪一次：

| 时点 | Working Set | 提交内存 |
|---|---:|---:|
| 启动后 10 秒 | 134.0 MB | 84.6 MB |
| 40 秒（裁剪后） | **15.6 MB** | 72.1 MB |
| 60 秒 | 16.2 MB | 72.0 MB |

同一次运行的日志（`%LOCALAPPDATA%\Sparrow\logs\sparrow-20261130.log`）：

```
[22:32:45.746] INFO 启动完成：1885 ms，托盘就绪
[22:33:10.796] INFO 空闲裁剪：WorkingSet 135MB → 4MB，系统内存 45%
```

裁剪瞬间降到 4 MB，随后回到 15–16 MB 是被访问过的页重新读回，属于预期。

裁剪条件（缺一不裁，实现在 `src/Sparrow.App/Services/Memory/IdleTrimPolicy.cs`）：

- 没有任何窗口可见；
- 最后一个可见窗口消失后已安静 20 秒；
- 距上次裁剪超过 60 秒；
- 系统内存占用低于 70%；
- 当前工作集大于 32 MB。

设置入口在 **设置 › 通用 › 空闲时降低内存占用**，默认开启。
`IdleTrimPolicy` 的 7 组条件组合与 `IdleMemoryTrimmer` 的时序逻辑共 12 个用例，
见 `tests/Sparrow.Tests/Memory/IdleMemoryTrimmerTests.cs`。

## 怎么测的

```powershell
# 1. Release 启动
.\build\run.ps1 -Configuration Release

# 2. 启动后不要打开任何窗口，等 10 秒开始采样
$p = Get-Process Sparrow.App
while ($true) {
    $p.Refresh()
    "{0:HH:mm:ss}  WS={1:N1}MB  Commit={2:N1}MB" -f (Get-Date),
        ($p.WorkingSet64 / 1MB), ($p.PrivateMemorySize64 / 1MB)
    Start-Sleep -Seconds 10
}
```

- 采样间隔 10 秒，持续 60 秒；
- 关闭 Sparrow 的所有窗口（工作台、截图、贴图）后才开始计时；
- 测量时系统内存占用 45%，低于 70% 的阈值；
- 与日志里的 `空闲裁剪：` 行对照确认裁剪确实发生。

## 没验证什么

- **裁剪后第一次打开工作台的耗时**没有测量。热状态下重复打开不受影响，
  但冷状态需要把页读回来，这一项需要手动点一次并用秒表/日志确认。
- 只在这一台机器、一次运行上测过；没有在 8 GB 内存或同时跑大型程序的机器上复测。
- 没有测多显示器、多个可见窗口轮流打开时的计时行为。
- 没有量化 `GC.Collect` + `SetProcessWorkingSetSize` 造成的交互停顿。
- **提交内存不会下降**：这一轮只影响工作集。截图/贴图用过的 native 缓冲
  仍会留在提交里（实测用过一轮后提交停在 250 MB 左右），本轮不涉及。
- 没有验证插件/OCR 模型占用的内存是否会被一并换出。
