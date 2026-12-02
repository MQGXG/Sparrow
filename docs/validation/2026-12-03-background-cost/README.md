# 后台空闲与录制节拍的开销削减

2026-12-03，Windows 11 专业工作站版 10.0.28000（28000），
AMD Ryzen 7 7735H / 31.2 GB，Debug 构建。

## 改之前

**没有基线。** 本轮没有在改动前抓同一台机器的内存/CPU 曲线，所以下面不给前后对比数字。

代码里可核对的三处固定开销：

1. `IdleMemoryTrimmer` 固定 5 秒醒一次（12 次/分钟），不管当下有没有事可做。
2. OCR worker 空闲保活固定 60 秒，不看系统内存是否已经紧张。
3. 录制线程用 `timeBeginPeriod(1)` 把**全系统**定时器精度提到 1ms，
   再 `Thread.Sleep(1)` 自旋等下一帧——约 1000 次唤醒/秒。

## 改之后

| 项 | 改动 | 结果 |
|---|---|---|
| 空闲裁剪 | 有窗口可见时 5 秒；安静未满 20 秒时最多 5 秒、临近时精确到剩余时间；冷却期睡到冷却结束（上限 30 秒）；无事可做 30 秒 | 空闲稳态 **12 次/分钟 → 2 次/分钟**（按代码推算） |
| OCR 保活 | 内存 < 70% 保持 60 秒；70–84% 15 秒；≥ 85% 5 秒（只会缩短，不会延长） | 内存紧张时最多提前 55 秒释放 worker |
| OCR 优先级 | worker 进程设为 `BelowNormal` | 识别结果不变；忙时先让前台拿 CPU |
| 录制节拍 | `CreateWaitableTimerExW(CREATE_WAITABLE_TIMER_HIGH_RESOLUTION)`，单片等待 ≤ 50ms；不再改全局定时器精度 | 唤醒从约 1000 次/秒降到 ≤ 20 次/秒（30fps 时约 30 次），帧间隔按剩余时间重算，不累积漂移 |

录制自检实测：3 秒 / 30fps / 640×480，写入 **91 帧**（理论 90），状态 `Completed`，
输出 35,647 字节，进程退出码 0。

## 怎么测的

```powershell
dotnet build Sparrow.slnx
dotnet test tests/Sparrow.Tests/Sparrow.Tests.csproj --filter "FullyQualifiedName~IdleMemoryTrimmer|FullyQualifiedName~FramePacer"
dotnet test tests/Sparrow.Tests/Sparrow.Tests.csproj --filter "FullyQualifiedName~Ocr|FullyQualifiedName~Recording"

$env:SPARROW_RECORD_PROBE='3:640x480'
src\Sparrow.App\bin\Debug\net10.0-windows10.0.19041.0\Sparrow.App.exe
```

- 构建：0 warning / 0 error。
- 裁剪 + 节拍器：19 passed。
- OCR + 录制：148 passed。
- probe 日志：`[record-probe] 状态=Completed，帧数=91，文件=…probe-20261203-011954.mp4，耗时=3.1s`。

## 没验证什么

- **没有改前/改后的内存、CPU 对照曲线**；上表的「次/分钟」是按代码推算的理论值，不是实测。
- OCR 的 70% / 85% 两档没有在真实内存压力下触发过，只跑了单元与集成测试。
- 录制只验证了 640×480 / 30fps / 静态画面；**未验证** 60/120fps、4K、长时间录制、
  暂停恢复、音频同步、摄像头画中画。
- 未在 Windows 10（高精度可等待定时器不可用）上验证回退路径；本机走的是高精度分支。
- 未对比 OCR worker 降低优先级前后的识别耗时（系统高负载场景）。
- 空闲裁剪只断言了「下一次等待间隔」，没有用真实定时器跑满一轮 20 秒 + 60 秒冷却。
