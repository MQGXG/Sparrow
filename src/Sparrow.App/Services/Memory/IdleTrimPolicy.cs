namespace Sparrow.App.Services.Memory;

/// <summary>
/// 空闲裁剪的判断条件。
///
/// 纯函数，方便测试：什么时候值得把工作集还给系统，和「怎么还」分开。
/// 两条原则来自实测（见 docs/performance.md）：
///   1. 有窗口可见就不裁——用户正在看，裁了下次交互要重新读盘；
///   2. 工作集本来就不大就不裁——收益抵不上一次 GC 的停顿。
///
/// 系统内存是否紧张**不参与**判断。早期版本加过「负载 ≥70% 不裁」，
/// 理由是「还回去的页马上被别的程序占走」；但它让内存紧张的机器永远不裁，
/// 而用户看的恰恰是任务管理器里这个程序占了多少（见 2026-12-03 验证记录）。
/// </summary>
internal static class IdleTrimPolicy
{
    /// <summary>工作集高于这个值才值得裁（32 MB）。</summary>
    public const long TrimAboveBytes = 32L * 1024 * 1024;

    public static bool ShouldTrim(bool enabled, bool anyWindowVisible, long workingSetBytes)
    {
        if (!enabled || anyWindowVisible)
            return false;

        return workingSetBytes > TrimAboveBytes;
    }
}
