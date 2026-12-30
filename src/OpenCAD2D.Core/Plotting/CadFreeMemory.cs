using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace OpenCAD2D
{
    /// <summary>The memory this process may still take: what is free of the machine's, and of the runtime's limit where it has one.</summary>
    internal static class CadFreeMemory
    {
        // .NET 5 and on say the runtime's limit, a hard limit of the heap or the machine's memory; .NET Framework has none.
        private static readonly MethodInfo GcMemory = typeof(GC).GetMethod("GetGCMemoryInfo", Type.EmptyTypes);

        /// <summary>The bytes free now; nought where the system does not say.</summary>
        internal static long Bytes()
        {
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };

            if (!GlobalMemoryStatusEx(ref status))
            {
                return 0L;
            }

            long free = (long)Math.Min(status.AvailablePhysical, status.AvailableVirtual);
            object info = GcMemory?.Invoke(null, null);

            // Nought before the first collection.
            if (info?.GetType().GetProperty("TotalAvailableMemoryBytes")?.GetValue(info) is long limit && limit > 0L)
            {
                free = Math.Min(free, limit - GC.GetTotalMemory(false));
            }

            return Math.Max(0L, free);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            internal uint Length;
            internal uint Load;
            internal ulong TotalPhysical;
            internal ulong AvailablePhysical;
            internal ulong TotalPageFile;
            internal ulong AvailablePageFile;
            internal ulong TotalVirtual;
            internal ulong AvailableVirtual;
            internal ulong AvailableExtendedVirtual;
        }
    }
}
