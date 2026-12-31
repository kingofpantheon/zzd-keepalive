using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace ZzdKeepAlive
{
    public enum KeepPhase
    {
        Off,
        WaitingForClient,
        WaitingForProcess,
        Running,
        PausedAway,
        PausedOffHours,
        Expired,
        Unsupported,
        Error
    }

    public sealed class EngineSnapshot
    {
        public bool Detected;
        public int Pid;
        public string ProcessName;
        public string Version;
        public string FilePath;
        public bool DesiredOn;
        public string Mode;
        public int CapHours;
        public DateTime SessionEndUtc;
        public KeepPhase Phase;
        public DateTime LastReportUtc;
        public long RefreshCount;
        public string Detail;
    }

    internal sealed class PatchResult
    {
        public bool Running;
        public bool Unsupported;
        public bool Refreshed;
        public DateTime LastRefreshUtc;
        public string Message;
    }

    internal sealed class StateEngine
    {
        public const int TargetTimeoutMinutes = 32767;
        private const int MinSaneTimeout = 1;
        private const int MaxSaneTimeout = 10080;
        // A live AppLockManager timestamp is refreshed by input and never exceeds the
        // native 30-minute idle timeout while unlocked. 35 minutes keeps room for clock
        // skew while rejecting stale lookalike objects.
        private const long TimeWindowMicroseconds = 35L * 60 * 1000000L;

        private sealed class ProcState
        {
            public int Pid;
            public long ModuleBase;
            public bool Scanned;
            public bool Supported;
            public long GlobalAddr;
            public int TimeoutOffset = -1;
            public int TimeOffset = -1;
            public int PointerSize = 4;
            public int OriginalTimeout;
            public int KnownNativeTimeoutMinutes;
            public bool Patched;
            public DateTime LastScanAttemptUtc = DateTime.MinValue;
            public int ScanAttempts;
            public string LastLoggedScanMessage = "";
            public DateTime LastRefreshUtc = DateTime.MinValue;
            public string Message = "";
        }

        private readonly object _sync = new object();
        private readonly Dictionary<int, ProcState> _states = new Dictionary<int, ProcState>();
        private readonly int _refreshSeconds;
        private Thread _thread;
        private volatile bool _stop;

        private bool _desiredOn;
        private bool _autoStart = true;
        private bool _autoUpdate = true;
        private string _mode = "workhours"; // workhours | cap
        private int _capHours = 8;
        private bool _offHoursLogged;
        private DateTime _enabledSinceUtc = DateTime.MinValue;

        private ClientInfo _target;
        private bool _detected;
        private KeepPhase _phase = KeepPhase.Off;
        private string _detail;
        private DateTime _lastReportUtc = DateTime.MinValue;
        private DateTime _lastClientScanUtc = DateTime.MinValue;
        private long _refreshCount;

        public StateEngine(bool desiredOn, string mode, int capHours, int refreshSeconds, bool autoStart = true, bool autoUpdate = true)
        {
            _desiredOn = desiredOn;
            _autoStart = autoStart;
            _autoUpdate = autoUpdate;
            _mode = NormalizeMode(mode);
            _capHours = Math.Max(1, Math.Min(12, capHours));
            _refreshSeconds = Math.Max(10, Math.Min(1500, refreshSeconds));
        }

        public void Start()
        {
            lock (_sync)
            {
                ClientInfo c = ClientDetector.PickPrimary();
                _lastClientScanUtc = DateTime.UtcNow;
                if (c != null)
                {
                    _target = c;
                    _detected = true;
                    Logger.Info(string.Format("startup detection: client online pid={0} name={1} version={2} mainframe={3}",
                        c.Pid, c.ProcessName, c.Version, c.HasMainFrame));
                }
                else
                {
                    _target = null;
                    _detected = false;
                    Logger.Info("startup detection: client offline; auto-monitor started");
                }
                if (_desiredOn && _mode != "workhours" && _enabledSinceUtc == DateTime.MinValue) _enabledSinceUtc = DateTime.UtcNow;
                if (!_desiredOn || _mode == "workhours") _enabledSinceUtc = DateTime.MinValue;
                UpdateWaitingPhaseLocked();
                Logger.Info(string.Format("settings: enabled={0} mode={1} capHours={2}", _desiredOn, _mode, _capHours));
            }
            _thread = new Thread(WorkerLoop);
            _thread.IsBackground = true;
            _thread.Name = "ZzdKeepAlive.Worker";
            _thread.Start();
        }

        public void SetDesired(bool on)
        {
            lock (_sync)
            {
                if (_desiredOn == on) return;
                _desiredOn = on;
                if (on)
                {
                    _detail = null;
                    _offHoursLogged = false;
                    _enabledSinceUtc = (_mode == "workhours") ? DateTime.MinValue : DateTime.UtcNow;
                    UpdateWaitingPhaseLocked();
                    Logger.Info("keepalive enabled by user; mode=" + _mode +
                        (_mode == "cap" ? " capHours=" + _capHours : ""));
                }
                else
                {
                    RestoreAllLocked();
                    _enabledSinceUtc = DateTime.MinValue;
                    _offHoursLogged = false;
                    _phase = KeepPhase.Off;
                    _detail = null;
                    Logger.Info("keepalive disabled by user");
                }
                SaveSettingsLocked();
            }
        }

        public void SetMode(string mode)
        {
            lock (_sync)
            {
                string normalized = NormalizeMode(mode);
                if (_mode == normalized) return;
                _mode = normalized;
                _detail = null;
                _offHoursLogged = false;
                if (_desiredOn)
                {
                    _enabledSinceUtc = (_mode == "workhours") ? DateTime.MinValue : DateTime.UtcNow;
                    UpdateWaitingPhaseLocked();
                }
                else if (_phase == KeepPhase.Expired)
                {
                    _phase = KeepPhase.Off;
                }
                SaveSettingsLocked();
                Logger.Info("keepalive mode changed: " + _mode +
                    (_mode == "cap" ? " capHours=" + _capHours : "") +
                    (_desiredOn && _mode != "workhours" ? " (session timer restarted)" : ""));
            }
        }

        public void SetCapHours(int hours)
        {
            lock (_sync)
            {
                hours = Math.Max(1, Math.Min(12, hours));
                if (_capHours == hours) return;
                _capHours = hours;
                if (_desiredOn && _mode == "cap")
                {
                    _enabledSinceUtc = DateTime.UtcNow;
                        _detail = null;
                    UpdateWaitingPhaseLocked();
                    Logger.Info("fixed-duration countdown restarted: capHours=" + _capHours);
                }
                else if (!_desiredOn && _phase == KeepPhase.Expired)
                {
                    _phase = KeepPhase.Off;
                    _detail = null;
                }
                SaveSettingsLocked();
            }
        }

        private static string NormalizeMode(string mode)
        {
            if (mode == "cap") return "cap";
            return "workhours";
        }

        private static bool IsBeijingWorkHours(DateTime utcNow)
        {
            // Beijing is UTC+8 all year round (no DST).
            DateTime bj = utcNow.AddHours(8);
            return bj.TimeOfDay >= TimeSpan.FromHours(8) && bj.TimeOfDay < TimeSpan.FromHours(18);
        }




        private void SaveSettingsLocked()
        {
            AppSettings s = new AppSettings();
            s.Enabled = _desiredOn;
            s.AutoStart = _autoStart;
            s.AutoUpdate = _autoUpdate;
            s.Mode = _mode;
            s.CapHours = _capHours;
            Settings.Save(s);
        }

        public void SetAutoStart(bool enabled)
        {
            lock (_sync)
            {
                if (_autoStart == enabled) return;
                _autoStart = enabled;
                SaveSettingsLocked();
                Logger.Info("auto-start setting saved: " + (enabled ? "enabled" : "disabled"));
            }
        }

        public void SetAutoUpdate(bool enabled)
        {
            lock (_sync)
            {
                if (_autoUpdate == enabled) return;
                _autoUpdate = enabled;
                SaveSettingsLocked();
                Logger.Info("auto-update setting saved: " + (enabled ? "enabled" : "disabled"));
            }
        }

        public void Shutdown()
        {
            _stop = true;
            try
            {
                if (_thread != null) _thread.Join(2000);
            }
            catch { }
            lock (_sync)
            {
                RestoreAllLocked();
                _phase = KeepPhase.Off;
                _detail = null;
            }
        }

        public static string ProbeReadOnly(ClientInfo client)
        {
            if (client == null) return "NO CLIENT";
            IntPtr h = NativeMethods.OpenProcess(
                NativeMethods.PROCESS_VM_READ | NativeMethods.PROCESS_QUERY_INFORMATION, false, client.Pid);
            if (h == IntPtr.Zero) return "OPEN FAILED err=" + Marshal.GetLastWin32Error();
            try
            {
                long moduleBase = NativeMethods.FindModuleBase(h, "MainFrame.dll");
                if (moduleBase == 0) return "MAINFRAME NOT LOADED";
                ProcState st = new ProcState();
                st.Pid = client.Pid;
                st.ModuleBase = moduleBase;
                st.PointerSize = NativeMethods.Is32BitProcess(h) ? 4 : 8;
                string msg;
                if (!Scan(h, moduleBase, st, out msg)) return "NOT ADAPTED: " + msg;
                long ptr;
                int timeout;
                if (!ValidateExisting(h, st, out ptr, out timeout)) return "ADAPTED BUT VALIDATION FAILED";
                long tv = 0;
                byte[] tb = ReadBytes(h, ptr + st.TimeOffset, 8);
                if (tb != null) tv = BitConverter.ToInt64(tb, 0);
                long nowUs = DateTime.UtcNow.ToFileTimeUtc() / 10;
                return string.Format(
                    "OK pid={0} global=0x{1:X} timeoutOffset=0x{2:X} timeOffset=0x{3:X} ptrSize={4} timeout={5} timeAgeSec={6:F1}",
                    client.Pid, st.GlobalAddr, st.TimeoutOffset, st.TimeOffset, st.PointerSize, timeout,
                    (nowUs - tv) / 1000000.0);
            }
            finally { NativeMethods.CloseHandle(h); }
        }

        public EngineSnapshot GetSnapshot()
        {
            lock (_sync)
            {
                EngineSnapshot s = new EngineSnapshot();
                s.Detected = _detected && _target != null;
                if (_target != null)
                {
                    s.Pid = _target.Pid;
                    s.ProcessName = _target.ProcessName;
                    s.Version = _target.Version ?? "";
                    s.FilePath = _target.FilePath ?? "";
                }
                s.DesiredOn = _desiredOn;
                s.Mode = _mode;
                s.CapHours = _capHours;
                if (_desiredOn && _enabledSinceUtc != DateTime.MinValue && _mode == "cap")
                {
                    s.SessionEndUtc = _enabledSinceUtc.AddHours(_capHours);
                }
                s.Phase = _phase;
                s.LastReportUtc = _lastReportUtc;
                s.RefreshCount = _refreshCount;
                s.Detail = _detail;
                return s;
            }
        }

        private void UpdateWaitingPhaseLocked()
        {
            if (!_desiredOn)
            {
                if (_phase != KeepPhase.Expired) _phase = KeepPhase.Off;
                _detail = null;
                return;
            }
            _phase = (_target == null) ? KeepPhase.WaitingForClient : KeepPhase.WaitingForProcess;
            _detail = null;
        }

        private void WorkerLoop()
        {
            while (!_stop)
            {
                try { Thread.Sleep(400); } catch { break; }
                if (_stop) break;
                lock (_sync)
                {
                    try { TickLocked(); }
                    catch (Exception ex)
                    {
                        Logger.Error("worker exception: " + ex.Message);
                        _phase = KeepPhase.Error;
                        _detail = ex.Message;
                    }
                }
            }
        }

        private ClientInfo TryAutoDetectLocked()
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastClientScanUtc).TotalSeconds < 2.0) return null;
            _lastClientScanUtc = now;
            return ClientDetector.PickPrimary();
        }


        private void TickLocked()
        {
            // Monitor the client process online at all times.
            if (_target != null && !ClientDetector.IsAlive(_target.Pid))
            {
                Logger.Info(string.Format("client offline: pid={0} exited", _target.Pid));
                _states.Remove(_target.Pid);
                _target = null;
                _detected = false;
            }
            if (_target == null)
            {
                ClientInfo c = TryAutoDetectLocked();
                if (c != null)
                {
                    _target = c;
                    _detected = true;
                    Logger.Info(string.Format("client online: pid={0} name={1} version={2}", c.Pid, c.ProcessName, c.Version));
                }
                else
                {
                    _detected = false;
                }
            }

            if (!_desiredOn)
            {
                RestoreAllLocked();
                if (_phase != KeepPhase.Expired)
                {
                    _phase = KeepPhase.Off;
                    _detail = null;
                }
                return;
            }

            // Workday mode: 08:00-18:00 Beijing time, direct keepalive.
            if (_mode == "workhours")
            {
                if (!IsBeijingWorkHours(DateTime.UtcNow))
                {
                    string wErr;
                    if (!PauseNativeLocked(out wErr))
                    {
                        _phase = KeepPhase.Error;
                        _detail = "非工作时段，但恢复客户端原生超时失败，正在重试：" + wErr;
                        return;
                    }
                    if (!_offHoursLogged)
                    {
                        _offHoursLogged = true;
                        Logger.Info("work hours window ended (Beijing 08:00-18:00 outside): keepalive paused, native idle timeout restored");
                    }
                    _phase = KeepPhase.PausedOffHours;
                    _detail = "非工作时段（08:00–18:00 外）：已暂停保活并恢复原生 30 分钟空闲计时，08:00 自动恢复";
                    return;
                }
                if (_offHoursLogged)
                {
                    _offHoursLogged = false;
                    Logger.Info("work hours window started (Beijing 08:00-18:00): keepalive active");
                }
                if (_target == null)
                {
                    _phase = KeepPhase.WaitingForClient;
                    _detail = null;
                    return;
                }
                ApplyTargetLocked();
                return;
            }

            // Fixed-duration mode: keepalive for the selected 1-12 hours.
            double limitSeconds = _capHours * 3600.0;
            if (_enabledSinceUtc != DateTime.MinValue &&
                (DateTime.UtcNow - _enabledSinceUtc).TotalSeconds >= limitSeconds)
            {
                string err;
                if (!PauseNativeLocked(out err))
                {
                    _phase = KeepPhase.Error;
                    _detail = "已达到固定时长 " + _capHours + " 小时，但恢复客户端原生超时失败，正在重试：" + err;
                    return;
                }
                _desiredOn = false;
                _enabledSinceUtc = DateTime.MinValue;
                _offHoursLogged = false;
                SaveSettingsLocked();
                Logger.Info("fixed-duration limit reached (" + _capHours + "h): stopped, restored native timeout, main switch turned off (manual re-enable required)");
                _phase = KeepPhase.Expired;
                _detail = string.Format("固定时长 {0} 小时已到：已停止保活并恢复原生 30 分钟空闲计时，需手动重新开启", _capHours);
                return;
            }
            if (_target == null)
            {
                _phase = KeepPhase.WaitingForClient;
                _detail = null;
                return;
            }
            ApplyTargetLocked();
        }

        // Restore the client's native idle timeout; last activity time is left as last
        // refreshed so the client will lock after its native 30-minute countdown.
        private bool PauseNativeLocked(out string error)
        {
            error = "";
            ProcState st = null;
            if (_target != null) _states.TryGetValue(_target.Pid, out st);
            if (st == null || !st.Patched) return true;
            if (!ClientDetector.IsAlive(st.Pid))
            {
                st.Patched = false;
                st.OriginalTimeout = 0;
                return true;
            }
            IntPtr h = NativeMethods.OpenProcess(
                NativeMethods.PROCESS_VM_READ | NativeMethods.PROCESS_VM_WRITE |
                NativeMethods.PROCESS_VM_OPERATION | NativeMethods.PROCESS_QUERY_INFORMATION,
                false, st.Pid);
            if (h == IntPtr.Zero)
            {
                error = "OpenProcess failed err=" + Marshal.GetLastWin32Error();
                return false;
            }
            try
            {
                long ptr;
                int timeout;
                if (!ValidateExisting(h, st, out ptr, out timeout))
                {
                    error = "客户端状态不可用";
                    return false;
                }
                int restoreValue = st.OriginalTimeout > 0 ? st.OriginalTimeout : 30;
                if (timeout != restoreValue)
                {
                    if (!WriteInt32(h, ptr + st.TimeoutOffset, restoreValue))
                    {
                        error = "写入超时失败 err=" + Marshal.GetLastWin32Error();
                        return false;
                    }
                    int check;
                    if (!ReadInt32(h, ptr + st.TimeoutOffset, out check) || check != restoreValue)
                    {
                        error = "写入超时后校验失败";
                        return false;
                    }
                }
                st.Patched = false;
                st.OriginalTimeout = 0;
                st.KnownNativeTimeoutMinutes = restoreValue;
                st.LastRefreshUtc = DateTime.MinValue;
                Logger.Info(string.Format("keepalive pause: restored native timeout {0} min", restoreValue));
                return true;
            }
            finally { NativeMethods.CloseHandle(h); }
        }

        private void ApplyTargetLocked()
        {
            PatchResult r = Apply(_target);
            if (r.Running)
            {
                _phase = KeepPhase.Running;
                _detail = null;
                _lastReportUtc = r.LastRefreshUtc;
                if (r.Refreshed) _refreshCount++;
            }
            else if (r.Unsupported)
            {
                _phase = KeepPhase.Unsupported;
                _detail = r.Message;
            }
            else
            {
                _phase = KeepPhase.Error;
                _detail = r.Message;
            }
        }

        // Called exactly once when a keep-alive window ends (18:00 Beijing or cap reached).
        // If someone is operating the client, restore the app's native timeout and let it
        // lock naturally after the idle timeout. If nobody is operating it, restore the
        // native timeout and backdate LastActiveTime so the app's own lock fires immediately.

        private void RestoreAllLocked()
        {
            foreach (KeyValuePair<int, ProcState> kv in _states)
            {
                ProcState st = kv.Value;
                if (!st.Patched) continue;
                string msg;
                bool ok = RestoreStateLocked(st, out msg);
                if (ok) Logger.Info(string.Format("restored pid={0}: {1}", st.Pid, msg));
            }
        }

        private bool RestoreStateLocked(ProcState st, out string msg)
        {
            msg = "";
            if (!st.Patched) { msg = "already native"; return true; }
            if (!ClientDetector.IsAlive(st.Pid))
            {
                st.Patched = false;
                st.OriginalTimeout = 0;
                msg = "process exited";
                return true;
            }
            IntPtr h = NativeMethods.OpenProcess(
                NativeMethods.PROCESS_VM_READ | NativeMethods.PROCESS_VM_WRITE |
                NativeMethods.PROCESS_VM_OPERATION | NativeMethods.PROCESS_QUERY_INFORMATION,
                false, st.Pid);
            if (h == IntPtr.Zero) { msg = "OpenProcess failed err=" + Marshal.GetLastWin32Error(); return false; }
            try
            {
                long ptr;
                int timeout;
                if (!ValidateExisting(h, st, out ptr, out timeout))
                {
                    msg = "client state not available";
                    return false;
                }
                if (timeout != TargetTimeoutMinutes)
                {
                    st.Patched = false;
                    st.OriginalTimeout = 0;
                    st.KnownNativeTimeoutMinutes = timeout;
                    st.LastRefreshUtc = DateTime.MinValue;
                    msg = "timeout already native (" + timeout + ")";
                    return true;
                }
                int restoreValue = st.OriginalTimeout > 0 ? st.OriginalTimeout : 30;
                if (!WriteInt32(h, ptr + st.TimeoutOffset, restoreValue))
                {
                    msg = "WriteProcessMemory(timeout) failed err=" + Marshal.GetLastWin32Error();
                    return false;
                }
                int check;
                if (!ReadInt32(h, ptr + st.TimeoutOffset, out check) || check != restoreValue)
                {
                    msg = "timeout restore verify failed";
                    return false;
                }
                st.Patched = false;
                st.OriginalTimeout = 0;
                st.KnownNativeTimeoutMinutes = restoreValue;
                st.LastRefreshUtc = DateTime.MinValue;
                msg = string.Format("lock_timeout {0} -> {1}", TargetTimeoutMinutes, check);
                return true;
            }
            finally { NativeMethods.CloseHandle(h); }
        }


        private PatchResult Apply(ClientInfo client)
        {
            PatchResult result = new PatchResult();
            result.Message = "";
            IntPtr h = NativeMethods.OpenProcess(
                NativeMethods.PROCESS_VM_READ | NativeMethods.PROCESS_VM_WRITE |
                NativeMethods.PROCESS_VM_OPERATION | NativeMethods.PROCESS_QUERY_INFORMATION,
                false, client.Pid);
            if (h == IntPtr.Zero)
            {
                result.Message = "无法访问客户端进程（错误 " + Marshal.GetLastWin32Error() + "）；若客户端以管理员身份运行，请同样以管理员身份运行本程序";
                return result;
            }
            try
            {
                long moduleBase = NativeMethods.FindModuleBase(h, "MainFrame.dll");
                if (moduleBase == 0)
                {
                    result.Unsupported = true;
                    result.Message = "客户端主模块尚未就绪（MainFrame.dll 未加载）";
                    return result;
                }

                ProcState st;
                if (!_states.TryGetValue(client.Pid, out st) || st.ModuleBase != moduleBase)
                {
                    st = new ProcState();
                    st.Pid = client.Pid;
                    st.ModuleBase = moduleBase;
                    st.PointerSize = NativeMethods.Is32BitProcess(h) ? 4 : 8;
                    _states[client.Pid] = st;
                }
                DateTime now = DateTime.UtcNow;
                double retryDelaySeconds = Math.Min(15.0, 1.0 + st.ScanAttempts * 1.5);
                bool scanDue = !st.Scanned ||
                    (!st.Supported && (now - st.LastScanAttemptUtc).TotalSeconds >= retryDelaySeconds);
                if (scanDue)
                {
                    st.Scanned = true;
                    st.LastScanAttemptUtc = now;
                    st.ScanAttempts++;
                    bool supported = Scan(h, moduleBase, st, out st.Message);
                    st.Supported = supported;
                    if (supported)
                    {
                        st.LastLoggedScanMessage = "";
                        Logger.Info(string.Format("adapted pid={0} global=0x{1:X} timeoutOffset=0x{2:X} timeOffset=0x{3:X} ptrSize={4} attempts={5}",
                            client.Pid, st.GlobalAddr, st.TimeoutOffset, st.TimeOffset, st.PointerSize, st.ScanAttempts));
                    }
                    else if (st.ScanAttempts == 1 || st.Message != st.LastLoggedScanMessage)
                    {
                        st.LastLoggedScanMessage = st.Message;
                        Logger.Info(string.Format("adapt failed pid={0}: {1} (will retry automatically)", client.Pid, st.Message));
                    }
                }
                if (!st.Supported)
                {
                    result.Unsupported = true;
                    result.Message = st.Message;
                    return result;
                }

                long ptr;
                int timeout;
                if (!ValidateExisting(h, st, out ptr, out timeout))
                {
                    // Do not cache the failure forever. Mark unsupported and let the
                    // retry schedule above rescan after a short delay.
                    st.Scanned = true;
                    st.Supported = false;
                    st.LastScanAttemptUtc = now;
                    st.ScanAttempts = 0;
                    st.Message = "客户端状态结构暂不可用";
                    result.Unsupported = true;
                    result.Message = st.Message;
                    return result;
                }

                bool refreshed = false;
                bool patchedNow = false;
                now = DateTime.UtcNow;
                if (timeout != TargetTimeoutMinutes)
                {
                    bool wasPatched = st.Patched;
                    st.OriginalTimeout = timeout;
                    st.KnownNativeTimeoutMinutes = timeout;
                    if (!WriteInt32(h, ptr + st.TimeoutOffset, TargetTimeoutMinutes))
                    {
                        result.Message = "写入客户端超时字段失败（错误 " + Marshal.GetLastWin32Error() + "）";
                        return result;
                    }
                    int check;
                    if (!ReadInt32(h, ptr + st.TimeoutOffset, out check) || check != TargetTimeoutMinutes)
                    {
                        result.Message = "写入客户端超时字段后校验失败";
                        return result;
                    }
                    st.Patched = true;
                    patchedNow = true;
                    refreshed = true;
                    st.LastRefreshUtc = now;
                    // The desktop client re-applies its server-pushed timeout every ~30s while
                    // unlocked, so this branch also runs as a continuous re-patch. Log only the
                    // first transition to avoid flooding the log.
                    if (!wasPatched)
                        Logger.Info(string.Format("patched pid={0} lock_timeout {1} -> {2}", client.Pid, timeout, TargetTimeoutMinutes));
                }
                else if (!st.Patched)
                {
                    st.Patched = true;
                    if (st.OriginalTimeout <= 0) st.OriginalTimeout = 30;
                    if (st.KnownNativeTimeoutMinutes <= 0) st.KnownNativeTimeoutMinutes = st.OriginalTimeout;
                    Logger.Info(string.Format("already protected pid={0} lock_timeout={1}", client.Pid, TargetTimeoutMinutes));
                }

                if (patchedNow || st.LastRefreshUtc == DateTime.MinValue ||
                    (now - st.LastRefreshUtc).TotalSeconds >= _refreshSeconds)
                {
                    ulong us = (ulong)(DateTime.UtcNow.ToFileTimeUtc() / 10);
                    if (!WriteUInt64(h, ptr + st.TimeOffset, us))
                    {
                        result.Message = "写入客户端活动时间戳失败（错误 " + Marshal.GetLastWin32Error() + "）";
                        return result;
                    }
                    st.LastRefreshUtc = DateTime.UtcNow;
                    refreshed = true;
                    if (!patchedNow)
                    {
                        Logger.Info(string.Format("heartbeat pid={0} lock_timeout={1} LastActiveTime refreshed", client.Pid, TargetTimeoutMinutes));
                    }
                }

                result.Running = true;
                result.Refreshed = refreshed;
                result.LastRefreshUtc = st.LastRefreshUtc;
                return result;
            }
            catch (Exception ex)
            {
                result.Message = ex.Message;
                return result;
            }
            finally { NativeMethods.CloseHandle(h); }
        }

        // ------------------------------------------------------------------
        // Discovery of the AppLockManager singleton and its field offsets.
        // ------------------------------------------------------------------
        private static bool Scan(IntPtr h, long moduleBase, ProcState st, out string message)
        {
            message = "";
            if (st.PointerSize != 4)
            {
                message = "当前仅适配 32 位客户端（64 位客户端尚未支持，拒绝写入）";
                return false;
            }
            byte[] dos = ReadBytes(h, moduleBase, 0x40);
            if (dos == null) { message = "无法读取客户端模块头"; return false; }
            if (dos[0] != (byte)'M' || dos[1] != (byte)'Z') { message = "客户端模块头不是 MZ"; return false; }
            int eLfanew = BitConverter.ToInt32(dos, 0x3C);
            if (eLfanew < 0x40 || eLfanew > 0x1000) { message = "客户端 PE 偏移异常"; return false; }
            byte[] pe = ReadBytes(h, moduleBase + eLfanew, 24);
            if (pe == null) { message = "无法读取客户端 PE 头"; return false; }
            if (pe[0] != (byte)'P' || pe[1] != (byte)'E' || pe[2] != 0 || pe[3] != 0) { message = "客户端 PE 签名异常"; return false; }
            int numSections = BitConverter.ToUInt16(pe, 6);
            int optSize = BitConverter.ToUInt16(pe, 20);
            if (numSections <= 0 || numSections > 96 || optSize < 0xE0 || optSize > 0x300) { message = "客户端 PE 节表异常"; return false; }
            byte[] optMagic = ReadBytes(h, moduleBase + eLfanew + 24, 2);
            if (optMagic == null || optMagic[0] != 0x0B || optMagic[1] != 0x01) { message = "客户端不是 PE32（32 位）模块，拒绝写入"; return false; }
            byte[] secs = ReadBytes(h, moduleBase + eLfanew + 24 + optSize, numSections * 40);
            if (secs == null) { message = "无法读取客户端节表"; return false; }
            long textRva = -1;
            int textSize = 0;
            for (int i = 0; i < numSections; i++)
            {
                int off = i * 40;
                string name = System.Text.Encoding.ASCII.GetString(secs, off, 8).TrimEnd('\0');
                if (name == ".text")
                {
                    textRva = BitConverter.ToUInt32(secs, off + 12);
                    textSize = (int)BitConverter.ToUInt32(secs, off + 8);
                    break;
                }
            }
            if (textRva < 0x1000 || textRva > 0x20000000 || textSize < 0x1000 || textSize > 0x8000000 ||
                textRva + textSize > 0x40000000)
            {
                message = "客户端代码段异常";
                return false;
            }
            byte[] code = ReadBytes(h, moduleBase + textRva, textSize);
            if (code == null) { message = "无法读取客户端代码段"; return false; }

            HashSet<int> timeoutOffsets = new HashSet<int>();
            for (int i = 0; i + 10 <= code.Length; i++)
            {
                if (code[i] != 0x69) continue; // imul r32, r/m32, imm32
                int modrm = code[i + 1];
                int mod = (modrm >> 6) & 3;
                if ((modrm & 7) == 4) continue; // SIB follows, displacement layout differs
                int disp;
                int immAt;
                if (mod == 1)
                {
                    disp = (sbyte)code[i + 2];
                    immAt = i + 3;
                }
                else if (mod == 2)
                {
                    disp = BitConverter.ToInt32(code, i + 2);
                    immAt = i + 6;
                }
                else continue;
                if (disp < 0 || disp > 0x100) continue;
                if (immAt + 4 > code.Length) continue;
                if (code[immAt] != 0x60 || code[immAt + 1] != 0xEA || code[immAt + 2] != 0 || code[immAt + 3] != 0) continue;
                timeoutOffsets.Add(disp);
            }

            HashSet<long> globals = new HashSet<long>();
            for (int i = 0; i + 10 <= code.Length; i++)
            {
                if (code[i] != 0xB9 || code[i + 1] != 1 || code[i + 2] != 0 || code[i + 3] != 0 || code[i + 4] != 0 || code[i + 5] != 0xBA) continue;
                uint g = BitConverter.ToUInt32(code, i + 6);
                if (g >= 0x10000 && g < 0xFFFFF000u) globals.Add((long)g);
            }
            if (timeoutOffsets.Count == 0)
            {
                message = "未在 MainFrame.dll 中找到活动锁定结构（当前客户端版本可能未适配）";
                return false;
            }
            long bestGlobal = 0;
            int bestTimeoutOffset = -1;
            int bestTimeOffset = -1;
            long bestTimeDiff = long.MaxValue;
            int tested = 0;
            int valid = 0;
            foreach (long g in globals)
            {
                tested++;
                long ptr;
                int toff, tmoff, tval;
                long tdiff;
                if (!ValidateCandidate(h, g, st.PointerSize, timeoutOffsets, out ptr, out toff, out tmoff, out tval, out tdiff)) continue;
                valid++;
                if (tdiff < bestTimeDiff)
                {
                    bestTimeDiff = tdiff;
                    bestGlobal = g;
                    bestTimeoutOffset = toff;
                    bestTimeOffset = tmoff;
                }
            }
            if (valid != 1 || bestGlobal == 0)
            {
                message = valid > 1
                    ? "找到多个候选状态对象，为避免误写已拒绝（当前客户端版本未适配）"
                    : "未匹配到 AppLockManager 活动状态（当前客户端版本可能未适配）";
                return false;
            }
            Logger.Info(string.Format("scan pid={0} candidates={1} valid={2} chosenGlobal=0x{3:X} timeoutOffset=0x{4:X} timeOffset=0x{5:X}",
                st.Pid, tested, valid, bestGlobal, bestTimeoutOffset, bestTimeOffset));
            st.GlobalAddr = bestGlobal;
            st.TimeoutOffset = bestTimeoutOffset;
            st.TimeOffset = bestTimeOffset;
            return true;
        }

        private static bool ValidateCandidate(IntPtr h, long globalAddr, int ptrSize, HashSet<int> timeoutOffsets,
            out long ptrOut, out int timeoutOffsetOut, out int timeOffsetOut, out int timeoutValueOut, out long timeDiffOut)
        {
            ptrOut = 0; timeoutOffsetOut = -1; timeOffsetOut = -1; timeoutValueOut = 0; timeDiffOut = long.MaxValue;
            byte[] ptrBuf = ReadBytes(h, globalAddr, ptrSize);
            if (ptrBuf == null) return false;
            long ptr = ptrSize == 4 ? (long)BitConverter.ToUInt32(ptrBuf, 0) : BitConverter.ToInt64(ptrBuf, 0);
            long maxAddr = ptrSize == 4 ? 0x7FFF0000L : 0x00007FFFFFFF0000L;
            if (ptr < 0x10000 || ptr > maxAddr) return false;
            byte[] obj = ReadBytes(h, ptr, 0x60);
            if (obj == null) return false;

            bool foundTimeout = false;
            int timeoutVal = 0;
            int timeoutOff = -1;
            foreach (int off in timeoutOffsets)
            {
                if (off < 0 || off + 4 > obj.Length) continue;
                int v = BitConverter.ToInt32(obj, off);
                if (v == TargetTimeoutMinutes || (v >= MinSaneTimeout && v <= MaxSaneTimeout))
                {
                    foundTimeout = true;
                    timeoutVal = v;
                    timeoutOff = off;
                    break;
                }
            }
            if (!foundTimeout) return false;

            long nowUs = DateTime.UtcNow.ToFileTimeUtc() / 10;
            long bestDiff = long.MaxValue;
            int bestTimeOff = -1;
            for (int off = 0; off + 8 <= obj.Length; off += 4)
            {
                long tv = BitConverter.ToInt64(obj, off);
                if (tv <= 0) continue;
                long diff = Math.Abs(tv - nowUs);
                if (diff <= TimeWindowMicroseconds && diff < bestDiff)
                {
                    bestDiff = diff;
                    bestTimeOff = off;
                }
            }
            if (bestTimeOff < 0) return false;
            ptrOut = ptr;
            timeoutOffsetOut = timeoutOff;
            timeOffsetOut = bestTimeOff;
            timeoutValueOut = timeoutVal;
            timeDiffOut = bestDiff;
            return true;
        }

        private static bool ValidateExisting(IntPtr h, ProcState st, out long ptr, out int timeout)
        {
            ptr = 0; timeout = 0;
            if (st.GlobalAddr == 0 || st.TimeoutOffset < 0 || st.TimeOffset < 0) return false;
            byte[] ptrBuf = ReadBytes(h, st.GlobalAddr, st.PointerSize);
            if (ptrBuf == null) return false;
            long p = st.PointerSize == 4 ? (long)BitConverter.ToUInt32(ptrBuf, 0) : BitConverter.ToInt64(ptrBuf, 0);
            long maxAddr = st.PointerSize == 4 ? 0x7FFF0000L : 0x00007FFFFFFF0000L;
            if (p < 0x10000 || p > maxAddr) return false;
            byte[] obj = ReadBytes(h, p, 0x60);
            if (obj == null) return false;
            if (st.TimeoutOffset + 4 > obj.Length || st.TimeOffset + 8 > obj.Length) return false;
            int v = BitConverter.ToInt32(obj, st.TimeoutOffset);
            if (!(v == TargetTimeoutMinutes || (v >= MinSaneTimeout && v <= MaxSaneTimeout))) return false;
            long tv = BitConverter.ToInt64(obj, st.TimeOffset);
            long nowUs = DateTime.UtcNow.ToFileTimeUtc() / 10;
            if (Math.Abs(tv - nowUs) > TimeWindowMicroseconds) return false;
            ptr = p;
            timeout = v;
            return true;
        }

        private static byte[] ReadBytes(IntPtr h, long addr, int size)
        {
            if (addr <= 0 || size <= 0 || size > 0x4000000) return null;
            byte[] buf = new byte[size];
            IntPtr got;
            if (!NativeMethods.ReadProcessMemory(h, new IntPtr(addr), buf, new IntPtr(size), out got)) return null;
            if (got.ToInt64() != size) return null;
            return buf;
        }

        private static bool ReadInt32(IntPtr h, long addr, out int value)
        {
            value = 0;
            byte[] b = ReadBytes(h, addr, 4);
            if (b == null) return false;
            value = BitConverter.ToInt32(b, 0);
            return true;
        }

        private static bool WriteBytes(IntPtr h, long addr, byte[] data)
        {
            if (addr <= 0) return false;
            IntPtr written;
            return NativeMethods.WriteProcessMemory(h, new IntPtr(addr), data, new IntPtr(data.Length), out written) &&
                   written.ToInt64() == data.Length;
        }

        private static bool WriteInt32(IntPtr h, long addr, int value)
        {
            return WriteBytes(h, addr, BitConverter.GetBytes(value));
        }

        private static bool WriteUInt64(IntPtr h, long addr, ulong value)
        {
            return WriteBytes(h, addr, BitConverter.GetBytes(value));
        }
    }
}
