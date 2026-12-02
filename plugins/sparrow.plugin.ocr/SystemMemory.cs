using System.Runtime.InteropServices;

namespace Sparrow.Plugin.Ocr;

/// <summary>
/// 读系统内存占用。
///
/// 只用来决定 OCR worker 的保活时长：worker 常驻时带着几百 MB 模型，
/// 系统已经紧张就没必要为了省一次初始化而继续占着。
/// 读不到时返回 -1，调用方按「不紧张」处理，行为退回固定超时。
/// </summary>
internal static class SystemMemory
{
    /// <summary>系统内存占用百分比；读不到返回 -1。</summary>
    public static int LoadPercent()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? (int)status.MemoryLoad : -1;
    }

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
}
