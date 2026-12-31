using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

namespace ZzdKeepAlive
{
    internal sealed class AutoUpdateManager
    {
        private const string LatestReleaseUrl = "https://api.github.com/repos/kingofpantheon/zzd-keepalive/releases/latest";
        private const string CheckFileName = "update_check.txt";
        private readonly string _currentVersion;
        private readonly Func<bool> _isEnabled;
        private readonly Func<bool> _canApply;
        private readonly Action _requestExit;
        private Thread _thread;
        private volatile bool _stop;
        private bool _checking;
        private DateTime _lastFailureUtc = DateTime.MinValue;

        public AutoUpdateManager(string currentVersion, Func<bool> isEnabled, Func<bool> canApply, Action requestExit)
        {
            _currentVersion = currentVersion;
            _isEnabled = isEnabled;
            _canApply = canApply;
            _requestExit = requestExit;
        }

        public void Start()
        {
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "ZzdKeepAlive.AutoUpdate";
            _thread.Start();
        }

        public void Stop()
        {
            _stop = true;
        }

        private void Loop()
        {
            while (!_stop)
            {
                try { Tick(); }
                catch (Exception ex) { Logger.Error("auto-update loop error: " + ex.Message); }
                for (int i = 0; i < 30 && !_stop; i++) Thread.Sleep(1000);
            }
        }

        private void Tick()
        {
            if (_checking || _stop) return;
            if (!_isEnabled()) return;
            DateTime bj = DateTime.UtcNow.AddHours(8);
            if (bj.TimeOfDay < TimeSpan.FromHours(8)) return;
            string today = bj.ToString("yyyy-MM-dd");
            if (ReadLastCheckDate() == today) return;
            if (_lastFailureUtc != DateTime.MinValue && (DateTime.UtcNow - _lastFailureUtc).TotalMinutes < 10) return;
            if (!_canApply()) return;

            _checking = true;
            try { RunCheck(today); }
            finally { _checking = false; }
        }

        private static string CheckFilePath()
        {
            return Path.Combine(AppPaths.DataDir, CheckFileName);
        }

        private static string ReadLastCheckDate()
        {
            try
            {
                string p = CheckFilePath();
                if (File.Exists(p)) return File.ReadAllText(p).Trim();
            }
            catch { }
            return "";
        }

        private static void SaveLastCheckDate(string date)
        {
            try
            {
                AppPaths.EnsureDataDir();
                File.WriteAllText(CheckFilePath(), date);
            }
            catch { }
        }

        private void RunCheck(string today)
        {
            Logger.Info("auto-update: checking latest release");
            EnsureTls();
            string json;
            if (!TryGetString(LatestReleaseUrl, out json))
            {
                _lastFailureUtc = DateTime.UtcNow;
                Logger.Info("auto-update: check failed (network/HTTP); will retry later");
                return;
            }
            string tag = ExtractJsonString(json, "tag_name");
            Version latest = ParseVersion(tag);
            Version current = ParseVersion(_currentVersion);
            if (latest == null || current == null)
            {
                Logger.Info("auto-update: cannot parse version (tag=" + (tag ?? "") + ", current=" + _currentVersion + ")");
                SaveLastCheckDate(today);
                return;
            }
            if (latest <= current)
            {
                Logger.Info("auto-update: already latest v" + _currentVersion);
                SaveLastCheckDate(today);
                return;
            }
            Logger.Info("auto-update: new version v" + FormatVersion(latest) + " found (current v" + _currentVersion + ")");
            string assetUrl = FindExeAssetUrl(json);
            if (string.IsNullOrEmpty(assetUrl))
            {
                Logger.Info("auto-update: latest release has no .exe asset");
                SaveLastCheckDate(today);
                return;
            }
            if (!_canApply())
            {
                Logger.Info("auto-update: client is in use; deferred");
                return;
            }

            string currentExe = Process.GetCurrentProcess().MainModule.FileName;
            string dir = Path.GetDirectoryName(currentExe);
            string newName = "浙政钉状态保活 v" + FormatVersion(latest) + ".exe";
            string newPath = Path.Combine(dir, newName);
            string dlPath = newPath + ".download";
            try
            {
                if (File.Exists(dlPath)) File.Delete(dlPath);
                Logger.Info("auto-update: downloading " + assetUrl);
                if (!DownloadFile(assetUrl, dlPath))
                {
                    _lastFailureUtc = DateTime.UtcNow;
                    Logger.Info("auto-update: download failed; will retry later");
                    return;
                }
                if (!VerifyExe(dlPath, latest))
                {
                    Logger.Info("auto-update: downloaded file failed version/PE verification; discarded");
                    try { File.Delete(dlPath); } catch { }
                    SaveLastCheckDate(today);
                    return;
                }
                if (!_canApply())
                {
                    Logger.Info("auto-update: client became active before apply; deferred");
                    try { File.Delete(dlPath); } catch { }
                    return;
                }
                if (File.Exists(newPath)) File.Delete(newPath);
                File.Move(dlPath, newPath);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = newPath;
                psi.Arguments = "--apply-update " + Process.GetCurrentProcess().Id + " \"" + currentExe + "\"";
                psi.UseShellExecute = false;
                psi.WorkingDirectory = dir;
                Process.Start(psi);
                SaveLastCheckDate(today);
                Logger.Info("auto-update: spawned apply helper for v" + FormatVersion(latest) + "; exiting current instance");
                _stop = true;
                _requestExit();
            }
            catch (Exception ex)
            {
                _lastFailureUtc = DateTime.UtcNow;
                Logger.Error("auto-update apply failed: " + ex.Message);
                try { if (File.Exists(dlPath)) File.Delete(dlPath); } catch { }
            }
        }

        private static void EnsureTls()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; }
            catch
            {
                try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
                catch { }
            }
        }

        private static bool TryGetString(string url, out string text)
        {
            text = null;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "ZzdKeepAliveUpdater";
                req.Accept = "application/vnd.github+json";
                req.Timeout = 15000;
                req.ReadWriteTimeout = 20000;
                using (WebResponse resp = req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                {
                    text = sr.ReadToEnd();
                }
                return !string.IsNullOrEmpty(text);
            }
            catch { return false; }
        }

        private static bool DownloadFile(string url, string path)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "ZzdKeepAliveUpdater";
                req.Timeout = 30000;
                req.ReadWriteTimeout = 60000;
                req.AllowAutoRedirect = true;
                using (WebResponse resp = req.GetResponse())
                using (Stream input = resp.GetResponseStream())
                using (FileStream output = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    byte[] buf = new byte[81920];
                    long total = 0;
                    int n;
                    while ((n = input.Read(buf, 0, buf.Length)) > 0)
                    {
                        total += n;
                        if (total > 32L * 1024 * 1024) return false;
                        output.Write(buf, 0, n);
                    }
                    output.Flush();
                    return total > 0;
                }
            }
            catch { return false; }
        }

        private static string ExtractJsonString(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return "";
            return m.Groups[1].Value.Replace("\\/", "/");
        }

        private static string FindExeAssetUrl(string json)
        {
            int idx = json.IndexOf("\"assets\"", StringComparison.Ordinal);
            string part = idx >= 0 ? json.Substring(idx) : json;
            MatchCollection ms = Regex.Matches(part, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"");
            foreach (Match m in ms)
            {
                string url = m.Groups[1].Value.Replace("\\/", "/");
                if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                    url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return url;
            }
            return "";
        }

        private static Version ParseVersion(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string s = text.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int cut = s.IndexOfAny(new char[] { '-', '+', ' ' });
            if (cut >= 0) s = s.Substring(0, cut);
            string[] parts = s.Split('.');
            if (parts.Length < 2) return null;
            int major, minor, build = 0;
            if (!int.TryParse(parts[0], out major)) return null;
            if (!int.TryParse(parts[1], out minor)) return null;
            if (parts.Length >= 3 && !int.TryParse(parts[2], out build)) return null;
            return new Version(major, minor, build);
        }

        private static string FormatVersion(Version v)
        {
            return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
        }

        private static bool VerifyExe(string path, Version expected)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    int b0 = fs.ReadByte();
                    int b1 = fs.ReadByte();
                    if (b0 != 'M' || b1 != 'Z') return false;
                }
                FileVersionInfo vi = FileVersionInfo.GetVersionInfo(path);
                Version got = ParseVersion(vi.FileVersion);
                if (got == null) return false;
                return got.Major == expected.Major && got.Minor == expected.Minor && got.Build == expected.Build;
            }
            catch { return false; }
        }
    }
}
