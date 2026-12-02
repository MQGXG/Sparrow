using System.Diagnostics;
using Sparrow.App.Services.Recording;
using Shouldly;
using Xunit;

namespace Sparrow.Tests;

/// <summary>
/// 录制帧节拍器：等待必须真的阻塞，非正延迟必须立即返回。
/// 精度本身由系统计时器保证，这里不做毫秒级断言（CI 上会抖）。
/// </summary>
public sealed class FramePacerTests
{
    [Fact]
    public void 等待会阻塞到约定时间之后()
    {
        using var pacer = new FramePacer();
        var stopwatch = Stopwatch.StartNew();

        pacer.Wait(TimeSpan.FromMilliseconds(20));

        // 只验证「确实等了」，不卡上限：机器忙时允许更晚返回。
        stopwatch.Elapsed.TotalMilliseconds.ShouldBeGreaterThanOrEqualTo(10);
    }

    [Fact]
    public void 非正延迟立即返回()
    {
        using var pacer = new FramePacer();
        var stopwatch = Stopwatch.StartNew();

        pacer.Wait(TimeSpan.Zero);
        pacer.Wait(TimeSpan.FromMilliseconds(-5));

        stopwatch.Elapsed.TotalMilliseconds.ShouldBeLessThan(100);
    }

    [Fact]
    public void 释放后等待不再阻塞()
    {
        var pacer = new FramePacer();
        pacer.Dispose();

        var stopwatch = Stopwatch.StartNew();
        pacer.Wait(TimeSpan.FromMilliseconds(50));

        stopwatch.Elapsed.TotalMilliseconds.ShouldBeLessThan(100);
    }
}
