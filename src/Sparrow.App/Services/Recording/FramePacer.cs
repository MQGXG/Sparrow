using System.Runtime.InteropServices;

namespace Sparrow.App.Services.Recording;

/// <summary>
/// 录制线程的帧节拍器。
///
/// 原来的做法是 <c>timeBeginPeriod(1)</c> 把**全系统**定时器精度提到 1ms，
/// 再 <c>Thread.Sleep(1)</c> 自旋等待下一帧：录制期间每秒唤醒上千次，
/// 整机功耗和 CPU 都会被抬高。
///
/// 这里改用 <c>CreateWaitableTimerExW(CREATE_WAITABLE_TIMER_HIGH_RESOLUTION)</c>
/// （Windows 10 1803+）：精度约 0.5ms，只影响这一次等待，不动全局定时器。
/// 创建失败（老系统或受限环境）时回退到 <c>timeBeginPeriod(1)</c> + <c>Sleep</c>，
/// 行为与之前一致。
/// </summary>
internal sealed class FramePacer : IDisposable
{
    /// <summary>CREATE_WAITABLE_TIMER_HIGH_RESOLUTION</summary>
    private const uint HighResolution = 0x00000002;

    /// <summary>TIMER_ALL_ACCESS</summary>
    private const uint TimerAllAccess = 0x1F0003;

    private const uint Infinite = 0xFFFFFFFF;

    private readonly nint _handle;
    private readonly bool _precise;
    private bool _timerResolutionRaised;
    private bool _disposed;

    public FramePacer()
    {
        _handle = CreateWaitableTimerExW(0, null, HighResolution, TimerAllAccess);
        _precise = _handle != 0;
    }

    /// <summary>是否用上了高精度可等待定时器（probe/日志用）。</summary>
    public bool IsPrecise => _precise;

    /// <summary>阻塞到相对时间 <paramref name="delay"/> 之后；非正值立即返回。</summary>
    public void Wait(TimeSpan delay)
    {
        if (_disposed || delay <= TimeSpan.Zero)
            return;

        if (_precise)
        {
            // 负数表示相对时间，单位 100ns。
            var due = -Math.Max(1, (long)(delay.TotalMilliseconds * 10_000));

            if (SetWaitableTimer(_handle, ref due, 0, 0, 0, false))
            {
                WaitForSingleObject(_handle, Infinite);
                return;
            }
        }

        // 回退：没有高精度定时器（或 SetWaitableTimer 失败）时，
        // 仍然靠全局 1ms 精度保证 Sleep 不粗化成 15ms。
        if (!_timerResolutionRaised)
        {
            timeBeginPeriod(1);
            _timerResolutionRaised = true;
        }

        Thread.Sleep(Math.Max(1, (int)Math.Ceiling(delay.TotalMilliseconds)));
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_precise)
            CloseHandle(_handle);

        if (_timerResolutionRaised)
            timeEndPeriod(1);
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWaitableTimerExW(
        nint timerAttributes,
        string? timerName,
        uint flags,
        uint desiredAccess);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWaitableTimer(
        nint timer,
        ref long dueTime,
        int period,
        nint completionRoutine,
        nint argumentToCompletionRoutine,
        [MarshalAs(UnmanagedType.Bool)] bool resume);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(nint handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint period);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint period);
}
