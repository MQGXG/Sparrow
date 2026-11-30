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
/// 每 <see cref="TickInterval"/> 检查一次，只读两个数字，开销可以忽略。
/// </summary>
internal sealed class IdleMemoryTrimmer : IDisposable
{
    /// <summary>最后一个可见窗口消失后，等这么久才裁。</summary>
    public static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(20);

    /// <summary>两次裁剪之间至少隔这么久：工作集降不下来时（比如大量 native 分配）不会反复 GC。</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    /// <summary>检查间隔。5 秒足够贴近 20 秒的延迟，又不至于每秒醒一次。</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(5);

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
        _timer.Tick += (_, _) => Step();
        _timer.Start();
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
        var load = _memoryLoadPercent();

        if (!IdleTrimPolicy.ShouldTrim(enabled: true, anyWindowVisible: false, load, workingSet))
            return false;

        _trim();
        _lastTrimAt = now;

        _log.Info(
            $"空闲裁剪：WorkingSet {MemoryProbe.ToMegabytes(workingSet):F0}MB → " +
            $"{MemoryProbe.ToMegabytes(_workingSetBytes()):F0}MB，系统内存 {load}%");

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
