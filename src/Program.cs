using System;
using System.Diagnostics;
using System.IO;
using System.Security.Policy;
using System.Threading;
using System.Windows.Forms;

namespace ZzdKeepAlive
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            string[] allArgs = Environment.GetCommandLineArgs();
            int applyIdx = Array.IndexOf(allArgs, "--apply-update");
            if (applyIdx >= 0)
            {
                RunApplyUpdate(allArgs, applyIdx);
                return;
            }
            bool autoStartLaunch = false;
            foreach (string arg in allArgs)
            {
                if (string.Equals(arg, "--autostart", StringComparison.OrdinalIgnoreCase))
                {
                    autoStartLaunch = true;
                    break;
                }
            }
            string zone = GetZoneName();
            if (string.Equals(zone, "Internet", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(zone, "Untrusted", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(
                    "当前程序位于受限路径（工作区、网络位置或共享目录）。\r\n" +
                    "Windows 会限制这些位置里的可执行文件：只能看到极少数进程，也无法写日志，\r\n" +
                    "所以会出现“检测不到浙政钉”。\r\n\r\n" +
                    "请把本程序复制到本机普通目录（如桌面、D:\\Tools）后再双击运行。",
                    "浙政钉状态保活",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\ZzdKeepAliveApp.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    IntPtr existing = NativeMethods.FindWindow(null, MainForm.WindowCaption);
                    if (existing != IntPtr.Zero)
                    {
                        NativeMethods.PostMessage(existing, NativeMethods.WM_SHOW_MAIN, IntPtr.Zero, IntPtr.Zero);
                    }
                    return;
                }
                Application.SetCompatibleTextRenderingDefault(false);
                Application.EnableVisualStyles();
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    Logger.Error("ui exception: " + e.Exception.Message);
                };
                Application.Run(new MainForm(autoStartLaunch));
            }
        }

        private static string GetZoneName()
        {
            try
            {
                Zone zone = AppDomain.CurrentDomain.Evidence.GetHostEvidence<Zone>();
                if (zone != null) return zone.SecurityZone.ToString();
            }
            catch { }
            return "";
        }

        private static void RunApplyUpdate(string[] args, int idx)
        {
            if (idx + 2 >= args.Length) return;
            int oldPid;
            int.TryParse(args[idx + 1], out oldPid);
            string oldPath = args[idx + 2];
            if (oldPid > 0)
            {
                try
                {
                    Process old = Process.GetProcessById(oldPid);
                    if (!old.HasExited) old.WaitForExit(15000);
                }
                catch { }
            }
            string self = Application.ExecutablePath;
            if (!string.IsNullOrEmpty(oldPath) && !string.Equals(oldPath, self, StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 12; i++)
                {
                    try
                    {
                        if (!File.Exists(oldPath)) break;
                        File.Delete(oldPath);
                        break;
                    }
                    catch { Thread.Sleep(300); }
                }
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = self;
                psi.Arguments = "--autostart";
                psi.WorkingDirectory = Path.GetDirectoryName(self);
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch { }
        }
    }
}
