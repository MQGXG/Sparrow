using Sparrow.App;
using Sparrow.App.Services.Memory;
using Shouldly;
using Xunit;

namespace Sparrow.Tests;

/// <summary>空闲内存裁剪：什么条件下裁、什么时候不裁、裁过之后冷却多久。</summary>
public sealed class IdleMemoryTrimmerTests
{
    private const long BigWorkingSet = 120L * 1024 * 1024;
    private const long SmallWorkingSet = 10L * 1024 * 1024;

    [Theory]
    [InlineData(false, false, 40, BigWorkingSet, false)] // 开关关掉
    [InlineData(true, true, 40, BigWorkingSet, false)]   // 有窗口可见
    [InlineData(true, false, 85, BigWorkingSet, false)]  // 系统内存紧张
    [InlineData(true, false, 70, BigWorkingSet, false)]  // 正好到阈值也不裁
    [InlineData(true, false, 40, SmallWorkingSet, false)] // 工作集本来不大
    [InlineData(true, false, 40, BigWorkingSet, true)]    // 都满足
    [InlineData(true, false, -1, BigWorkingSet, true)]    // 读不到占用率按不紧张处理
    public void 判断条件(bool enabled, bool visible, int load, long workingSet, bool expected)
    {
        IdleTrimPolicy.ShouldTrim(enabled, visible, load, workingSet).ShouldBe(expected);
    }

    [Fact]
    public void 关窗后不足二十秒不裁()
    {
        var bench = new Bench();

        bench.Trimmer.Step().ShouldBeFalse(); // 开始计时
        bench.Now = bench.Now.AddSeconds(19);

        bench.Trimmer.Step().ShouldBeFalse();
        bench.Trims.ShouldBe(0);
    }

    [Fact]
    public void 安静满二十秒裁一次()
    {
        var bench = new Bench();

        bench.Trimmer.Step().ShouldBeFalse();
        bench.Now = bench.Now.AddSeconds(21);

        bench.Trimmer.Step().ShouldBeTrue();
        bench.Trims.ShouldBe(1);
    }

    [Fact]
    public void 裁过之后冷却期不重复裁()
    {
        var bench = new Bench();

        bench.Trimmer.Step();
        bench.Now = bench.Now.AddSeconds(21);
        bench.Trimmer.Step().ShouldBeTrue();

        bench.Now = bench.Now.AddSeconds(30);
        bench.Trimmer.Step().ShouldBeFalse();
        bench.Trims.ShouldBe(1);

        bench.Now = bench.Now.AddSeconds(31); // 距上次裁剪 61 秒
        bench.Trimmer.Step().ShouldBeTrue();
        bench.Trims.ShouldBe(2);
    }

    [Fact]
    public void 中途有窗口可见会重新计时()
    {
        var bench = new Bench();

        bench.Trimmer.Step();
        bench.Now = bench.Now.AddSeconds(15);

        bench.Visible = true;
        bench.Trimmer.Step().ShouldBeFalse();

        bench.Visible = false;
        bench.Now = bench.Now.AddSeconds(5);
        bench.Trimmer.Step().ShouldBeFalse(); // 重新开始计时，安静了 0 秒

        bench.Now = bench.Now.AddSeconds(21);
        bench.Trimmer.Step().ShouldBeTrue();
        bench.Trims.ShouldBe(1);
    }

    [Fact]
    public void 关掉开关后不再裁()
    {
        var bench = new Bench();

        bench.Trimmer.Step();
        bench.Now = bench.Now.AddSeconds(30);
        bench.Enabled = false;

        bench.Trimmer.Step().ShouldBeFalse();
        bench.Trims.ShouldBe(0);
    }

    [Fact]
    public void 有窗口可见时保持五秒轮询()
    {
        var bench = new Bench { Visible = true };

        bench.Trimmer.NextCheckDelay().ShouldBe(IdleMemoryTrimmer.TickInterval);
    }

    [Fact]
    public void 还没安静满二十秒时最多五秒()
    {
        var bench = new Bench();

        bench.Trimmer.Step(); // 开始计时
        bench.Now = bench.Now.AddSeconds(3);
        bench.Trimmer.NextCheckDelay().ShouldBe(IdleMemoryTrimmer.TickInterval);

        bench.Now = bench.Now.AddSeconds(16); // 距安静开始 19 秒
        bench.Trimmer.NextCheckDelay().ShouldBe(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void 裁过之后睡到冷却结束但不超过三十秒()
    {
        var bench = new Bench();

        bench.Trimmer.Step();
        bench.Now = bench.Now.AddSeconds(21);
        bench.Trimmer.Step().ShouldBeTrue();

        bench.Trimmer.NextCheckDelay().ShouldBe(IdleMemoryTrimmer.MaxTickInterval);
    }

    [Fact]
    public void 冷却结束后退到三十秒()
    {
        var bench = new Bench();

        bench.Trimmer.Step();
        bench.Now = bench.Now.AddSeconds(21);
        bench.Trimmer.Step().ShouldBeTrue();

        bench.Now = bench.Now.AddSeconds(61);
        bench.Trimmer.NextCheckDelay().ShouldBe(IdleMemoryTrimmer.MaxTickInterval);
    }

    /// <summary>可控的时钟与探测值，避免测试依赖真实时间和真实内存。</summary>
    private sealed class Bench
    {
        public Bench()
        {
            Trimmer = new IdleMemoryTrimmer(
                new NullLog(),
                () => Enabled,
                () => Visible,
                clock: () => Now,
                trim: () => Trims++,
                workingSetBytes: () => WorkingSet,
                memoryLoadPercent: () => MemoryLoad);
        }

        public IdleMemoryTrimmer Trimmer { get; }

        public DateTimeOffset Now { get; set; } = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

        public bool Enabled { get; set; } = true;

        public bool Visible { get; set; }

        public long WorkingSet { get; set; } = BigWorkingSet;

        public int MemoryLoad { get; set; } = 40;

        public int Trims { get; set; }
    }

    private sealed class NullLog : IAppLog
    {
        public void Info(string message)
        {
        }

        public void Warn(string message)
        {
        }

        public void Error(string message, Exception? exception = null)
        {
        }
    }
}
