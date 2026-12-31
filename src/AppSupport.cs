using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ZzdKeepAlive
{
    internal static class AppPaths
    {
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZzdKeepAlive");
        public static readonly string LogFile = Path.Combine(DataDir, "keepalive.log");
        public static readonly string SettingsFile = Path.Combine(DataDir, "settings.ini");

        public static void EnsureDataDir()
        {
            try { Directory.CreateDirectory(DataDir); } catch { }
        }
    }

    internal static class Logger
    {
        private static readonly object Sync = new object();

        public static void Info(string text)
        {
            Write("INFO", text);
        }

        public static void Error(string text)
        {
            Write("ERROR", text);
        }

        private static void Write(string level, string text)
        {
            try
            {
                lock (Sync)
                {
                    AppPaths.EnsureDataDir();
                    FileInfo fi = new FileInfo(AppPaths.LogFile);
                    if (fi.Exists && fi.Length > 262144)
                    {
                        string old = AppPaths.LogFile + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(AppPaths.LogFile, old);
                    }
                    string line = string.Format("{0:yyyy-MM-dd HH:mm:ss} {1} {2}", DateTime.Now, level, text);
                    File.AppendAllText(AppPaths.LogFile, line + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }

    internal sealed class AppSettings
    {
        public bool Enabled;
        public bool AutoStart = true;
        public bool AutoUpdate = true;
        public string Mode = "workhours"; // workhours | cap
        public int CapHours = 8;       // 1..12, fixed-duration mode
    }

    internal static class Settings
    {
        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(AppPaths.SettingsFile)) return s;
                foreach (string raw in File.ReadAllLines(AppPaths.SettingsFile))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("enabled=", StringComparison.OrdinalIgnoreCase))
                    {
                        s.Enabled = line.Substring(8).Trim() == "1";
                    }
                    else if (line.StartsWith("auto_start=", StringComparison.OrdinalIgnoreCase))
                    {
                        s.AutoStart = line.Substring(11).Trim() != "0";
                    }
                    else if (line.StartsWith("auto_update=", StringComparison.OrdinalIgnoreCase))
                    {
                        s.AutoUpdate = line.Substring(12).Trim() != "0";
                    }
                    else if (line.StartsWith("mode=", StringComparison.OrdinalIgnoreCase))
                    {
                        string m = line.Substring(5).Trim().ToLowerInvariant();
                        if (m == "cap") s.Mode = "cap";
                        else s.Mode = "workhours"; // workhours / legacy normal -> workhours
                    }
                    else if (line.StartsWith("cap_hours=", StringComparison.OrdinalIgnoreCase))
                    {
                        int h;
                        if (int.TryParse(line.Substring(10).Trim(), out h))
                        {
                            if (h < 1) h = 1;
                            if (h > 12) h = 12;
                            s.CapHours = h;
                        }
                    }
                }
            }
            catch { }
            return s;
        }

        public static void Save(AppSettings s)
        {
            try
            {
                AppPaths.EnsureDataDir();
                File.WriteAllText(AppPaths.SettingsFile,
                    "enabled=" + (s.Enabled ? "1" : "0") + Environment.NewLine +
                    "auto_start=" + (s.AutoStart ? "1" : "0") + Environment.NewLine +
                    "auto_update=" + (s.AutoUpdate ? "1" : "0") + Environment.NewLine +
                    "mode=" + s.Mode + Environment.NewLine +
                    "cap_hours=" + s.CapHours + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
        }
    }

    internal static class AutoStartManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "ZzdKeepAlive";

        public static bool SetEnabled(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) return false;
                    if (enabled)
                    {
                        string exe = Application.ExecutablePath;
                        key.SetValue(ValueName, "\"" + exe + "\" --autostart", RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                }
                Logger.Info("auto-start " + (enabled ? "enabled" : "disabled"));
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error("auto-start registry update failed: " + ex.Message);
                return false;
            }
        }
    }
}
