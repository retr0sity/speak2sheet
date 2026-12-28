using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Speak2Sheet
{
    /// <summary>
    /// The number of physical cores this app may use. Speech recognition is fastest with one thread on each: a second
    /// one on the same core only gets in the way, and an older processor without them needs every core.
    /// </summary>
    public static class ProcessorCores
    {
        private static int count;

        public static int Count => count > 0 ? count : count = Find();

        private static int Find()
        {
            int logical = Math.Max(1, Environment.ProcessorCount);
            int cores = 0;
            try
            {
                cores = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? CountOnWindows() : CountOnLinux();
            }
            catch (Exception)
            {
                // Falls through to the guess
            }
            return cores > 0 && cores <= logical ? cores : Math.Max(1, logical / 2);
        }

        private static int CountOnWindows()
        {
            uint bytes = 0;
            GetLogicalProcessorInformation(IntPtr.Zero, ref bytes); // only asks for the size
            IntPtr buffer = Marshal.AllocHGlobal((int)bytes);
            try
            {
                if (!GetLogicalProcessorInformation(buffer, ref bytes)) return 0;
                if (!GetProcessAffinityMask(GetCurrentProcess(), out UIntPtr allowed, out _)) return 0;
                int size = IntPtr.Size == 8 ? 32 : 24; // a mask of its logical processors, then what it describes
                return Enumerable.Range(0, (int)bytes / size)
                    .Count(i => Marshal.ReadInt32(buffer, i * size + IntPtr.Size) == RelationProcessorCore
                        && ((ulong)Marshal.ReadIntPtr(buffer, i * size).ToInt64() & allowed.ToUInt64()) != 0);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        /// <summary>Threads of one core list the same siblings.</summary>
        private static int CountOnLinux()
            => Directory.GetDirectories("/sys/devices/system/cpu", "cpu*")
                .Select(folder => Path.Combine(folder, "topology/thread_siblings_list"))
                .Where(File.Exists)
                .Select(File.ReadAllText)
                .Distinct()
                .Count();

        private const int RelationProcessorCore = 0;

        [DllImport("kernel32", SetLastError = true)]
        private static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref uint length);
        [DllImport("kernel32")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32")]
        private static extern bool GetProcessAffinityMask(IntPtr process, out UIntPtr allowed, out UIntPtr system);
    }
}
