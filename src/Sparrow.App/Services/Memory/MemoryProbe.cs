using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Sparrow.App.Services.Memory;

/// <summary>
/// 读进程/系统内存，以及把工作集还出去。
///
/// 只有这一层碰 Win32：上面的 <see cref="IdleMemoryTrimmer"/> 只依赖委托，
/// 测试里可以换成假的。
/// </summary>
internal static class MemoryProbe
{
    private const int BytesPerMb = 1024 * 1024;

    /// <summary>当前进程的工作集。任务管理器的「内存」列是私有工作集，会比这个略小。</summary>
    public static long WorkingSetBytes()
    {
        using var process = Process.GetCurrentProcess();
        return process.WorkingSet64;
    }

    /// <summary>系统内存占用百分比；读不到返回 -1。</summary>
    public static int MemoryLoadPercent()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? (int)status.MemoryLoad : -1;
    }

    /// <summary>
    /// 先压缩托管堆（把不可达对象真正回收、LOH 合并），再把工作集还给系统。
    /// 只在没有窗口可见时调用：这两步加起来是几十到几百毫秒的停顿。
    /// </summary>
    public static void Trim()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        SetProcessWorkingSetSize(GetCurrentProcess(), -1, -1);
    }

    public static double ToMegabytes(long bytes) => (double)bytes / BytesPerMb;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimum, IntPtr maximum);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();
}
