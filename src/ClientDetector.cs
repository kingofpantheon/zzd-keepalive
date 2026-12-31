using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace ZzdKeepAlive
{
    internal sealed class ClientInfo
    {
        public int Pid;
        public string ProcessName = "";
        public string FilePath = "";
        public string Version = "";
        public bool HasMainFrame;
        public bool HasMainWindowTitle;
        public int ThreadCount;
        public int HandleCount;
    }

    internal static class ClientDetector
    {
        private static string _displayVersion;
        private static bool _displayVersionTried;

        private static string GetDisplayVersion()
        {
            if (_displayVersionTried) return _displayVersion;
            _displayVersionTried = true;
            try
            {
                RegistryHive[] hives = new RegistryHive[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser };
                RegistryView[] views = IntPtr.Size == 8
                    ? new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 }
                    : new RegistryView[] { RegistryView.Registry32 };
                string[] paths = new string[]
                {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
                };
                foreach (RegistryHive hive in hives)
                {
                    foreach (RegistryView view in views)
                    {
                        try
                        {
                            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                            {
                                foreach (string path in paths)
                                {
                                    using (RegistryKey uninstall = baseKey.OpenSubKey(path))
                                    {
                                        if (uninstall == null) continue;
                                        foreach (string sub in uninstall.GetSubKeyNames())
                                        {
                                            try
                                            {
                                                using (RegistryKey k = uninstall.OpenSubKey(sub))
                                                {
                                                    if (k == null) continue;
                                                    string dn = k.GetValue("DisplayName") as string;
                                                    if (dn == null || dn.IndexOf("浙政钉", StringComparison.Ordinal) < 0) continue;
                                                    string dv = k.GetValue("DisplayVersion") as string;
                                                    if (!string.IsNullOrEmpty(dv))
                                                    {
                                                        _displayVersion = dv.Trim();
                                                        return _displayVersion;
                                                    }
                                                }
                                            }
                                            catch { }
                                        }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return _displayVersion;
        }

        public static List<ClientInfo> FindClients()
        {
            List<ClientInfo> result = new List<ClientInfo>();
            Process[] all;
            try { all = Process.GetProcesses(); }
            catch { return result; }
            foreach (Process p in all)
            {
                try
                {
                    string name = p.ProcessName ?? "";
                    bool byName = name.StartsWith("DingTalkGov", StringComparison.OrdinalIgnoreCase);
                    if (!byName) continue;
                    ClientInfo ci = new ClientInfo();
                    ci.Pid = p.Id;
                    ci.ProcessName = name;
                    try { ci.HasMainWindowTitle = (p.MainWindowTitle ?? "").IndexOf("浙政钉", StringComparison.Ordinal) >= 0; } catch { }
                    try { ci.ThreadCount = p.Threads.Count; } catch { }
                    try { ci.HandleCount = p.HandleCount; } catch { }
                    IntPtr h = NativeMethods.OpenProcess(
                        NativeMethods.PROCESS_VM_READ | NativeMethods.PROCESS_QUERY_INFORMATION, false, p.Id);
                    if (h != IntPtr.Zero)
                    {
                        try
                        {
                            ci.HasMainFrame = NativeMethods.FindModuleBase(h, "MainFrame.dll") != 0;
                            IntPtr mod = IntPtr.Zero;
                            // GetModuleFileNameEx with NULL module returns the main executable path.
                            string path = NativeMethods.GetModulePath(h, mod);
                            if (!string.IsNullOrEmpty(path))
                            {
                                ci.FilePath = path;
                            }
                        }
                        finally { NativeMethods.CloseHandle(h); }
                    }
                    if (string.IsNullOrEmpty(ci.FilePath))
                    {
                        try { ci.FilePath = p.MainModule.FileName; } catch { }
                    }
                    ci.Version = GetDisplayVersion() ?? "";
                    if (ci.Version.Length == 0 && !string.IsNullOrEmpty(ci.FilePath))
                    {
                        try
                        {
                            string fv = FileVersionInfo.GetVersionInfo(ci.FilePath).FileVersion;
                            if (!string.IsNullOrEmpty(fv) && fv != "1.0.0.0") ci.Version = fv;
                        }
                        catch { }
                    }
                    result.Add(ci);
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            if (result.Count == 0)
            {
                // Fallback for builds whose executable name differs: look for a window titled 浙政钉.
                try
                {
                    foreach (Process p in Process.GetProcesses())
                    {
                        try
                        {
                            if (p.Id == Process.GetCurrentProcess().Id) continue;
                            string title = p.MainWindowTitle ?? "";
                            if (title.IndexOf("浙政钉", StringComparison.Ordinal) < 0) continue;
                            ClientInfo ci = new ClientInfo();
                            ci.Pid = p.Id;
                            ci.ProcessName = p.ProcessName;
                            ci.HasMainWindowTitle = true;
                            try { ci.FilePath = p.MainModule.FileName; } catch { }
                            ci.Version = GetDisplayVersion() ?? "";
                            if (ci.Version.Length == 0)
                            {
                                try
                                {
                                    string fv = p.MainModule.FileVersionInfo.FileVersion;
                                    if (!string.IsNullOrEmpty(fv) && fv != "1.0.0.0") ci.Version = fv;
                                }
                                catch { }
                            }
                            result.Add(ci);
                        }
                        catch { }
                        finally { try { p.Dispose(); } catch { } }
                    }
                }
                catch { }
            }
            result.Sort(delegate(ClientInfo a, ClientInfo b)
            {
                // Electron/CEF child processes (e.g. gpu-process) can also load MainFrame.dll.
                // Prefer a process with MainFrame first, then a titled window, then the
                // main process's much larger thread/handle counts over GPU/utility children.
                if (a.HasMainFrame != b.HasMainFrame) return b.HasMainFrame ? 1 : -1;
                if (a.HasMainWindowTitle != b.HasMainWindowTitle) return b.HasMainWindowTitle ? 1 : -1;
                if (a.ThreadCount != b.ThreadCount) return b.ThreadCount.CompareTo(a.ThreadCount);
                if (a.HandleCount != b.HandleCount) return b.HandleCount.CompareTo(a.HandleCount);
                return a.Pid.CompareTo(b.Pid);
            });
            return result;
        }

        public static ClientInfo PickPrimary()
        {
            List<ClientInfo> list = FindClients();
            return list.Count > 0 ? list[0] : null;
        }

        public static bool IsAlive(int pid)
        {
            try
            {
                Process p = Process.GetProcessById(pid);
                bool alive = !p.HasExited;
                p.Dispose();
                return alive;
            }
            catch { return false; }
        }

        public static bool IsClientForeground()
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                uint pid;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);
                if (pid == 0) return false;
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return (p.ProcessName ?? "").StartsWith("DingTalkGov", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

    }
}
