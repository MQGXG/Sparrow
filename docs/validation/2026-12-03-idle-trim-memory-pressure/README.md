# 空闲裁剪：移除系统内存负载门

2026-12-03，Windows 11 专业工作站版 10.0.28000，Release 构建（.NET 10 / Avalonia 12）。
机器：i5-13400（16 线程）、32 GB 内存、Intel UHD 730、单屏 2560×1440。
测量时系统内存占用 **79–87%**（可用约 6.8 GB）。

## 改之前

用户反馈「闲置时占用 400 MB 以上」。实测 Release 构建，截图窗口关掉后：

| 状态 | 工作集 | 专用工作集 | 提交 | CPU | GPU |
|---|---:|---:|---:|---:|---:|
| 冷启动静置 90 秒 | 183 MB | 78 MB | 110 MB | 0.00% | 0% |
| 截图窗口打开 | 535–665 MB | 447–575 MB | 580–618 MB | 0–1.2% | 静止 0%，重绘瞬间 20% |
| 截图窗口关闭后静置 100 秒 | **473 MB** | **352 MB** | **387 MB** | 0.01% | 0% |

100 秒里一个字节都没回落。日志里搜 `空闲裁剪`：0 条。

原因在 `IdleTrimPolicy.ShouldTrim`：

```csharp
public const int MaxMemoryLoadPercent = 70;
if (memoryLoadPercent >= MaxMemoryLoadPercent)
    return false;   // 系统内存负载 ≥70% 就不裁
```

这台机器常年在 79–87%，于是裁剪一次都没跑过。而这个特性的初衷正是
「没人用的时候把工作集还给系统」（见 2026-11-30 那一轮）。

外部手工调 `SetProcessWorkingSetSize(-1, -1)` 验证过：473 MB → 14 MB，
说明这部分是可回收的常驻页，不是真的泄漏。

## 改之后

`ShouldTrim` 不再接收 `memoryLoadPercent`，负载只写进日志。

同一台机器、同一套操作，仍是在 87% 负载下：

| 状态 | 工作集 | 专用工作集 | 提交 |
|---|---:|---:|---:|
| 截图窗口关闭后 | 440 MB | 320 MB | 367 MB |
| 裁剪瞬间（日志） | **4 MB** | — | — |
| 裁剪后 90 秒 | 19–21 MB | 6–7 MB | 318 MB |

日志（`%LOCALAPPDATA%\Sparrow\logs\sparrow-20261203.log`）：

```
[09:43:43.128] INFO 空闲裁剪：WorkingSet 441MB → 4MB，系统内存 87%
```

裁剪后立刻重开截图窗口：2.0 秒回到 489 MB，功能正常；
关闭后再次静置，下一轮裁剪照常触发。

提交内存不降（367 MB → 318 MB → 再开一次 420 MB），与 2026-11-30 的记录一致：
裁剪只影响工作集。截图窗口那 470 MB 的提交峰值是独立问题，本轮不涉及。

## 怎么测的

```powershell
dotnet build Sparrow.slnx -c Release
src\Sparrow.App\bin\Release\net10.0-windows10.0.19041.0\Sparrow.App.exe
```

1. 启动后 8 秒记一次基线；
2. 用 `keybd_event` 投递 `Ctrl+Alt+C` 打开截图窗口，5 秒后 `Esc` 关闭
   （投递脚本与采样脚本是临时的，未入库）；
3. 用 PDH 计数器每秒采样：`WorkingSet64`、`\Process(*)\Working Set - Private`、
   `\GPU Engine(pid_*)\Utilization Percentage`，CPU 由 `TotalProcessorTime` 差分除以逻辑核数算整机占比；
4. 采样 90–100 秒，同时对照日志里的 `空闲裁剪：` 行。

单元测试：

```powershell
dotnet test tests/Sparrow.Tests/Sparrow.Tests.csproj --filter "FullyQualifiedName~IdleMemoryTrimmer"
```

18/18 通过，其中新增 `内存负载不影响裁剪` 四个用例（45 / 70 / 85 / -1）。

## 没验证什么

- **只在这一台机器上测过**，且测量时系统内存一直高于 70%。没有在 45% 负载下复测
  「宽裕时也照常裁」这条路径（代码路径相同，但没有真机数字）。
- **裁剪后第一次打开各窗口的耗时**没有量化。只测了截图窗口重开（2.0 秒），
  且 2.0 秒里包含了冻结帧抓取与 UI 初始化，无法单独拆出页读回的成本。
- 没有测多显示器、大量剪贴板历史、录制中同时关窗这些组合。
- 提交内存仍会随截图窗口反复开关缓慢爬升（318 → 420 MB），本轮未处理。
- 全量测试 1155/1156：`PresenterWindowTests.清空后没有墨迹` 在整包运行时
  报 test case cleanup 异常，单跑该类 27/27 全绿，属于既有的 UI 清理偶发问题，
  与本次改动无关。
