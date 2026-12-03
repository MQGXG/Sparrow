using Avalonia.Threading;

namespace Sparrow.App.Services.Memory;

/// <summary>
/// 托盘常驻时的空闲内存裁剪。
///
/// 行为和 WinShun 的 IdleTrim 一致：**没有窗口可见**、并且已经安静了
/// <see cref="IdleDelay"/> 之后，压缩一次托管堆并把工作集还给系统。
/// 任务管理器里那一列会明显下降，但提交内存不变——下次打开窗口时要把页读回来，
/// 所以只在这几个前提下做（见 <see cref="IdleTrimPolicy"/>）。
///
/// 检查间隔是可变的：有窗口可见时 5 秒一次，安静下来后睡到「满 20 秒」或
/// 「冷却结束」那一刻，其余时候退到 30 秒——每次只读两个数字，开销可以忽略。
/// </summary>
internal sealed class IdleMemoryTrimmer : IDisposable
{
    /// <summary>最后一个可见窗口消失后，等这么久才裁。</summary>
    public static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(20);

    /// <summary>两次裁剪之间至少隔这么久：工作集降不下来时（比如大量 native 分配）不会反复 GC。</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    /// <summary>有窗口可见时的检查间隔：只用来发现「窗口都关了」。</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 已经安静下来、暂时无事可做时的最长间隔。
    /// 这时唯一会改变判断的是系统内存压力，30 秒足够，不必每 5 秒醒一次。
    /// </summary>
    public static readonly TimeSpan MaxTickInterval = TimeSpan.FromSeconds(30);

    /// <summary>单次等待的下限：剩余时间接近 0 时不要退化成忙循环。</summary>
    private static readonly TimeSpan MinTickInterval = TimeSpan.FromSeconds(1);

    private readonly IAppLog _log;
    private readonly Func<bool> _enabled;
    private readonly Func<bool> _anyWindowVisible;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Action _trim;
    private readonly Func<long> _workingSetBytes;
    private readonly Func<int> _memoryLoadPercent;

    private DispatcherTimer? _timer;
    private DateTimeOffset? _hiddenSince;
    private DateTimeOffset? _lastTrimAt;
    private bool _disposed;

    public IdleMemoryTrimmer(
        IAppLog log,
        Func<bool> enabled,
        Func<bool> anyWindowVisible,
        Func<DateTimeOffset>? clock = null,
        Action? trim = null,
        Func<long>? workingSetBytes = null,
        Func<int>? memoryLoadPercent = null)
    {
        _log = log;
        _enabled = enabled;
        _anyWindowVisible = anyWindowVisible;
        _clock = clock ?? (() => DateTimeOffset.Now);
        _trim = trim ?? MemoryProbe.Trim;
        _workingSetBytes = workingSetBytes ?? MemoryProbe.WorkingSetBytes;
        _memoryLoadPercent = memoryLoadPercent ?? MemoryProbe.MemoryLoadPercent;
    }

    /// <summary>启动定时检查。测试不调用这个，直接调 <see cref="Step"/>。</summary>
    public void Start()
    {
        if (_timer is not null || _disposed)
            return;

        _timer = new DispatcherTimer { Interval = TickInterval };
        _timer.Tick += (_, _) =>
        {
            Step();

            // 只在有意义的时间点醒来：等安静满 20 秒、等冷却结束，其余时候退到 30 秒。
            if (_timer is not null)
                _timer.Interval = NextCheckDelay();
        };
        _timer.Start();
    }

    /// <summary>
    /// 下一次检查的间隔。纯函数式读取状态，测试可以直接断言。
    /// </summary>
    internal TimeSpan NextCheckDelay()
    {
        if (_disposed)
            return TickInterval;

        var now = _clock();

        // 开关关闭 / 有窗口可见 / 还没开始计时：保持 5 秒轮询，
        // 用来发现「窗口都关了」以及中途又被用户打开的情况。
        if (!_enabled() || _anyWindowVisible() || _hiddenSince is null)
            return TickInterval;

        // 还没安静满 20 秒：最多每 5 秒看一次；
        // 快满时正好在满的那一刻醒，不再空转。
        var idleRemaining = IdleDelay - (now - _hiddenSince.Value);
        if (idleRemaining > TimeSpan.Zero)
        {
            if (idleRemaining < MinTickInterval)
                return MinTickInterval;

            return idleRemaining < TickInterval ? idleRemaining : TickInterval;
        }

        // 刚裁过：冷却结束前不会再裁，直接睡到冷却结束（上限 30 秒）。
        if (_lastTrimAt is { } last)
        {
            var cooldownRemaining = Cooldown - (now - last);
            if (cooldownRemaining > TimeSpan.Zero)
            {
                if (cooldownRemaining < MinTickInterval)
                    return MinTickInterval;

                return cooldownRemaining < MaxTickInterval ? cooldownRemaining : MaxTickInterval;
            }
        }

        // 已经安静、也没有冷却：唯一会改变判断的是系统内存压力，退到最长间隔。
        return MaxTickInterval;
    }

    /// <summary>跑一次判断，裁了返回 true。定时器和测试共用同一段逻辑。</summary>
    internal bool Step()
    {
        if (_disposed)
            return false;

        var now = _clock();

        // 开关关掉、或者用户正看着某个窗口：重新开始计时
        if (!_enabled() || _anyWindowVisible())
        {
            _hiddenSince = null;
            return false;
        }

        _hiddenSince ??= now;

        if (now - _hiddenSince.Value < IdleDelay)
            return false;

        if (_lastTrimAt is { } last && now - last < Cooldown)
            return false;

        var workingSet = _workingSetBytes();

        // 修改：系统内存负载不再参与判断（原「≥70% 不裁」让内存紧张的机器永远不裁），
        // 负载只留在日志里当证据。
        if (!IdleTrimPolicy.ShouldTrim(enabled: true, anyWindowVisible: false, workingSet))
            return false;

        _trim();
        _lastTrimAt = now;

        _log.Info(
            $"空闲裁剪：WorkingSet {MemoryProbe.ToMegabytes(workingSet):F0}MB → " +
            $"{MemoryProbe.ToMegabytes(_workingSetBytes()):F0}MB，系统内存 {_memoryLoadPercent()}%");

        return true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_timer is not null)
        {
            _timer.Stop();
            _timer = null;
        }
    }
}
