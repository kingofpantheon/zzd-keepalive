using System;
using System.Runtime.InteropServices;
using System.Text;

namespace ZzdKeepAlive
{
    internal static class NativeMethods
    {
        public const int PROCESS_VM_READ = 0x0010;
        public const int PROCESS_VM_WRITE = 0x0020;
        public const int PROCESS_VM_OPERATION = 0x0008;
        public const int PROCESS_QUERY_INFORMATION = 0x0400;
        public const uint LIST_MODULES_ALL = 0x03;

        public const int WM_APP = 0x8000;
        public const int WM_SHOW_MAIN = WM_APP + 101;
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int HTCAPTION = 2;

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(int dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, [Out] byte[] lpBuffer, IntPtr dwSize, out IntPtr lpNumberOfBytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, IntPtr dwSize, out IntPtr lpNumberOfBytesWritten);

        // Use the K32* exports from kernel32 (a KnownDLL) instead of loading psapi.dll
        // by name, so a writable application directory cannot hijack the module APIs.
        [DllImport("kernel32.dll", EntryPoint = "K32EnumProcessModulesEx", SetLastError = true)]
        public static extern bool EnumProcessModulesEx(IntPtr hProcess, [Out] IntPtr[] lphModule, int cb, out int lpcbNeeded, uint dwFilterFlag);

        [DllImport("kernel32.dll", EntryPoint = "K32GetModuleBaseNameW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern uint GetModuleBaseName(IntPtr hProcess, IntPtr hModule, StringBuilder lpBaseName, int nSize);

        [DllImport("kernel32.dll", EntryPoint = "K32GetModuleFileNameExW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern uint GetModuleFileNameEx(IntPtr hProcess, IntPtr hModule, StringBuilder lpFilename, int nSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool IsWow64Process(IntPtr hProcess, out bool wow64Process);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        public static long FindModuleBase(IntPtr hProcess, string moduleName)
        {
            IntPtr[] mods = new IntPtr[2048];
            int needed;
            if (!EnumProcessModulesEx(hProcess, mods, mods.Length * IntPtr.Size, out needed, LIST_MODULES_ALL))
            {
                return 0;
            }
            int count = needed / IntPtr.Size;
            if (count > mods.Length) count = mods.Length;
            StringBuilder sb = new StringBuilder(260);
            for (int i = 0; i < count; i++)
            {
                sb.Length = 0;
                if (GetModuleBaseName(hProcess, mods[i], sb, sb.Capacity) > 0 &&
                    string.Equals(sb.ToString(), moduleName, StringComparison.OrdinalIgnoreCase))
                {
                    return mods[i].ToInt64();
                }
            }
            return 0;
        }

        public static string GetModulePath(IntPtr hProcess, IntPtr module)
        {
            StringBuilder sb = new StringBuilder(1024);
            uint n = GetModuleFileNameEx(hProcess, module, sb, sb.Capacity);
            return n > 0 ? sb.ToString() : null;
        }

        public static bool Is32BitProcess(IntPtr hProcess)
        {
            if (IntPtr.Size == 4) return true;
            bool wow64 = false;
            if (!IsWow64Process(hProcess, out wow64)) return true;
            return wow64;
        }
    }
}
