namespace Sparrow.App.Services.Memory;

/// <summary>
/// 空闲裁剪的判断条件。
///
/// 纯函数，方便测试：什么时候值得把工作集还给系统，和「怎么还」分开。
/// 三条原则来自实测（见 docs/performance.md）：
///   1. 有窗口可见就不裁——用户正在看，裁了下次交互要重新读盘；
///   2. 系统内存不紧张就不裁——还回去的页马上会被别的程序占走，
///      下次搜索要从硬盘一点点读回来，反而更慢；
///   3. 工作集本来就不大就不裁——收益抵不上一次 GC 的停顿。
/// </summary>
internal static class IdleTrimPolicy
{
    /// <summary>工作集高于这个值才值得裁（32 MB）。</summary>
    public const long TrimAboveBytes = 32L * 1024 * 1024;

    /// <summary>系统内存占用达到这个百分比就不裁。读不到占用率时按「不紧张」处理（传负数）。</summary>
    public const int MaxMemoryLoadPercent = 70;

    public static bool ShouldTrim(bool enabled, bool anyWindowVisible, int memoryLoadPercent, long workingSetBytes)
    {
        if (!enabled || anyWindowVisible)
            return false;

        if (memoryLoadPercent >= MaxMemoryLoadPercent)
            return false;

        return workingSetBytes > TrimAboveBytes;
    }
}
