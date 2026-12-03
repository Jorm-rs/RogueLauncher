using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace RogueSquadronDirectLauncher
{
    // Writes a standard Windows minidump containing the game's full user-mode
    // memory, thread context, module list, and memory map.
    internal static class ProcessMemoryDump
    {
        private const uint ProcessVmRead = 0x0010;
        private const uint ProcessDuplicateHandle = 0x0040;
        private const uint ProcessQueryInformation = 0x0400;

        private const uint MiniDumpWithFullMemory = 0x00000002;
        private const uint MiniDumpWithHandleData = 0x00000004;
        private const uint MiniDumpWithUnloadedModules = 0x00000020;
        private const uint MiniDumpWithFullMemoryInfo = 0x00000800;
        private const uint MiniDumpWithThreadInfo = 0x00001000;

        private static readonly object DbgHelpLock = new object();

        public static long Write(Process process, string path)
        {
            if (process == null) throw new ArgumentNullException("process");
            if (String.IsNullOrEmpty(path)) throw new ArgumentException("A dump path is required.", "path");
            if (Environment.Is64BitProcess) throw new InvalidOperationException("The launcher and game must have matching 32-bit process layouts.");

            process.Refresh();
            if (process.HasExited) throw new IOException("The game closed before the memory dump started.");

            IntPtr processHandle = OpenProcess(
                ProcessVmRead | ProcessDuplicateHandle | ProcessQueryInformation,
                false,
                process.Id);
            if (processHandle == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not read the game process.");

            try
            {
                lock (DbgHelpLock)
                {
                    using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                    {
                        uint dumpType = MiniDumpWithFullMemory |
                            MiniDumpWithHandleData |
                            MiniDumpWithUnloadedModules |
                            MiniDumpWithFullMemoryInfo |
                            MiniDumpWithThreadInfo;
                        bool written = MiniDumpWriteDump(
                            processHandle,
                            (uint)process.Id,
                            output.SafeFileHandle.DangerousGetHandle(),
                            dumpType,
                            IntPtr.Zero,
                            IntPtr.Zero,
                            IntPtr.Zero);
                        if (!written)
                            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not write the game's full memory dump.");
                        output.Flush(true);
                        return output.Length;
                    }
                }
            }
            finally { CloseHandle(processHandle); }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("dbghelp.dll", SetLastError = true)]
        private static extern bool MiniDumpWriteDump(
            IntPtr process,
            uint processId,
            IntPtr file,
            uint dumpType,
            IntPtr exceptionInformation,
            IntPtr userStreamInformation,
            IntPtr callbackInformation);
    }
}
