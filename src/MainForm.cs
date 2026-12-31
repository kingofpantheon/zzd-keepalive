using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZzdKeepAlive
{
    internal sealed class MainForm : Form
    {
        public const string WindowTitle = "浙政钉状态保活";
        public const string AppVersion = "1.8.8";
        public static string WindowCaption { get { return WindowTitle + " v" + AppVersion; } }

        private readonly StateEngine _engine;
        private readonly Timer _uiTimer = new Timer();
        private readonly ToolTip _tip = new ToolTip();
        private bool _updatingUi;

        private Panel _titleBar;
        private TitleBarButton _btnMin;
        private TitleBarButton _btnClose;
        private RoundedPanel _cardDetect;
        private RoundedPanel _cardKeep;
        private StatusDot _dotDetect;
        private StatusDot _dotKeep;
        private Label _lblCard1;
        private Label _lblCard2;
        private Label _lblDetect;
        private Label _lblDetectSub;
        private Label _lblDetectHint;
        private Label _lblKeepTitle;
        private Label _lblKeepHint;
        private Label _lblPolicyDesc;
        private Label _lblKeepStatus;
        private Label _lblFooter;
        private RoundedButton _btnUpdate;
        private ToggleSwitch _toggle;
        private ToggleSwitch _toggleAutoStart;
        private Label _lblAutoStart;
        private Label _lblAutoStartHint;
        private volatile bool _autoStartEnabled = true;
        private ToggleSwitch _toggleAutoUpdate;
        private Label _lblAutoUpdate;
        private Label _lblAutoUpdateHint;
        private volatile bool _autoUpdateEnabled = true;
        private AutoUpdateManager _autoUpdater;
        private ModeOptionButton _optWork;
        private ModeOptionButton _optCap;
        private Label _lblCapHours;
        private Label _lblCapHint;
        private ComboBox _cboCapHours;
        private LinkLabel _lnkLog;
        private LinkLabel _lnkHelp;

        private NotifyIcon _tray;
        private ContextMenuStrip _menu;
        private ToolStripMenuItem _miShow;
        private ToolStripMenuItem _miHelp;
        private ToolStripMenuItem _miToggle;
        private ToolStripMenuItem _miExit;
        private bool _exiting;
        private bool _balloonShown;
        private bool _promptingClose;
        private Bitmap _appIconBitmap;

        public MainForm(bool startHidden = false)
        {
            Text = WindowCaption;
            ClientSize = new Size(560, 650);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            BackColor = UiTheme.Bg;
            Font = UiTheme.FontBody;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            try { if (Icon != null) _appIconBitmap = Icon.ToBitmap(); } catch { }

            BuildUi();
            BuildTray();

            AppSettings cfg = Settings.Load();
            if (startHidden && cfg.Mode == "cap")
            {
                cfg.Mode = "workhours";
                Settings.Save(cfg);
            }
            _autoStartEnabled = cfg.AutoStart;
            _autoUpdateEnabled = cfg.AutoUpdate;
            AutoStartManager.SetEnabled(_autoStartEnabled);
            _engine = new StateEngine(cfg.Enabled, cfg.Mode, cfg.CapHours, 60, _autoStartEnabled, _autoUpdateEnabled);
            _engine.Start();
            UpdateUiFromEngine();
            _autoUpdater = new AutoUpdateManager(AppVersion,
                delegate { return _autoStartEnabled && _autoUpdateEnabled; },
                delegate { return !ClientDetector.IsClientForeground(); },
                delegate
                {
                    try { BeginInvoke(new MethodInvoker(delegate { ExitApp(); })); }
                    catch { }
                });
            _autoUpdater.Start();
            if (startHidden)
            {
                Shown += delegate
                {
                    BeginInvoke(new MethodInvoker(delegate { Hide(); }));
                };
            }

            _uiTimer.Interval = 300;
            _uiTimer.Tick += delegate { UpdateUiFromEngine(); };
            _uiTimer.Start();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(UiTheme.CardBorder, 1f))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        private Label MakeLabel(string text, Point location, Size size, Font font, Color color)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = location;
            l.Size = size;
            l.Font = font;
            l.ForeColor = color;
            l.BackColor = UiTheme.Card;
            l.AutoSize = false;
            l.UseMnemonic = false;
            return l;
        }

        private void BuildUi()
        {
            SuspendLayout();

            _titleBar = new Panel();
            _titleBar.Location = new Point(0, 0);
            _titleBar.Size = new Size(560, 52);
            _titleBar.BackColor = UiTheme.BgTop;
            _titleBar.Paint += TitleBarOnPaint;
            _titleBar.MouseDown += TitleBarMouseDown;

            _btnMin = new TitleBarButton();
            _btnMin.Location = new Point(456, 8);
            _btnMin.Size = new Size(42, 34);
            _btnMin.Click += delegate { HideToTray(); };
            _btnClose = new TitleBarButton();
            _btnClose.IsClose = true;
            _btnClose.Location = new Point(504, 8);
            _btnClose.Size = new Size(42, 34);
            _btnClose.Click += delegate { PromptCloseAction(); };
            _titleBar.Controls.Add(_btnMin);
            _titleBar.Controls.Add(_btnClose);
            Controls.Add(_titleBar);
            _tip.SetToolTip(_btnMin, "最小化到系统托盘");
            _tip.SetToolTip(_btnClose, "关闭窗口或退出程序（会先询问）");

            // ---------------- Client monitor card ----------------
            _cardDetect = new RoundedPanel();
            _cardDetect.Location = new Point(24, 66);
            _cardDetect.Size = new Size(512, 122);
            _cardDetect.BackColor = UiTheme.Card;
            _lblCard1 = MakeLabel("客户端监测", new Point(20, 14), new Size(220, 20), UiTheme.FontSmall, UiTheme.Muted);
            _dotDetect = new StatusDot();
            _dotDetect.Location = new Point(20, 53);
            _dotDetect.Size = new Size(12, 12);
            _dotDetect.BackColor = UiTheme.Card;
            _dotDetect.DotColor = UiTheme.Amber;
            _lblDetect = MakeLabel("正在监测…", new Point(40, 40), new Size(460, 32), UiTheme.FontBig, UiTheme.Text);
            _lblDetectSub = MakeLabel("", new Point(40, 75), new Size(460, 22), UiTheme.FontBody, UiTheme.Muted);
            _lblDetectSub.AutoEllipsis = true;
            _lblDetectHint = MakeLabel("自动监测中：启动或退出浙政钉后，状态会自动更新。", new Point(20, 100), new Size(476, 18), UiTheme.FontTiny, UiTheme.Faint);
            _cardDetect.Controls.Add(_lblCard1);
            _cardDetect.Controls.Add(_dotDetect);
            _cardDetect.Controls.Add(_lblDetect);
            _cardDetect.Controls.Add(_lblDetectSub);
            _cardDetect.Controls.Add(_lblDetectHint);
            Controls.Add(_cardDetect);

            // ---------------- Keepalive card ----------------
            _cardKeep = new RoundedPanel();
            _cardKeep.Location = new Point(24, 200);
            _cardKeep.Size = new Size(512, 402);
            _cardKeep.BackColor = UiTheme.Card;
            _lblCard2 = MakeLabel("保活模式（二选一）", new Point(20, 14), new Size(300, 20), UiTheme.FontSmall, UiTheme.Muted);
            _lblKeepTitle = MakeLabel("启用保活", new Point(20, 40), new Size(280, 26), UiTheme.FontHeader, UiTheme.Text);
            _toggle = new ToggleSwitch();
            _toggle.Location = new Point(440, 38);
            _toggle.Size = new Size(50, 28);
            _toggle.BackColor = UiTheme.Card;
            _toggle.CheckedChanged += OnToggleChanged;
            _tip.SetToolTip(_toggle, "开启或暂停保活");
            _lblKeepHint = MakeLabel("按所选时段或时长保持外网机浙政钉在线；时段外/到点恢复原生锁定。详见「详细说明」。", new Point(20, 68), new Size(500, 18), UiTheme.FontTiny, UiTheme.Muted);

            _optWork = new ModeOptionButton();
            _optWork.Location = new Point(20, 94);
            _optWork.Size = new Size(232, 54);
            _optWork.BackColor = UiTheme.Card;
            _optWork.TitleText = "工作日模式";
            _optWork.SubtitleText = "08:00–18:00 保持在线";
            _optWork.Click += delegate { OnModeSelected("workhours"); };
            _tip.SetToolTip(_optWork, "北京时间 08:00–18:00 保持在线，离开工位不用回来扫码；时段外恢复原生计时");

            _optCap = new ModeOptionButton();
            _optCap.Location = new Point(262, 94);
            _optCap.Size = new Size(230, 54);
            _optCap.BackColor = UiTheme.Card;
            _optCap.TitleText = "固定时长";
            _optCap.SubtitleText = "1–12 小时保持在线";
            _optCap.Click += delegate { OnModeSelected("cap"); };
            _tip.SetToolTip(_optCap, "所选 1–12 小时内保持在线，离开工位不用回来扫码；到点停止并关闭主开关");

            _lblPolicyDesc = MakeLabel(
                "北京时间 08:00–18:00 直接保活，离开工位也不用回来扫码。\r\n" +
                "时段外自动恢复原生 30 分钟空闲计时，\r\n" +
                "次日 08:00 自动恢复（每日窗口 10 小时）。",
                new Point(20, 156), new Size(476, 54), UiTheme.FontSmall, UiTheme.Muted);

            _lblCapHours = MakeLabel("单次时长", new Point(20, 214), new Size(72, 24), UiTheme.FontBody, UiTheme.Muted);
            _cboCapHours = new ComboBox();
            _cboCapHours.Location = new Point(98, 211);
            _cboCapHours.Size = new Size(88, 26);
            _cboCapHours.DropDownStyle = ComboBoxStyle.DropDownList;
            _cboCapHours.FlatStyle = FlatStyle.Flat;
            _cboCapHours.Font = UiTheme.FontBody;
            _cboCapHours.BackColor = Color.FromArgb(18, 30, 46);
            _cboCapHours.ForeColor = UiTheme.Text;
            _cboCapHours.IntegralHeight = false;
            _cboCapHours.DropDownHeight = 220;
            for (int i = 1; i <= 12; i++) _cboCapHours.Items.Add(i + " 小时");
            _cboCapHours.SelectedIndex = 7;
            _cboCapHours.SelectedIndexChanged += OnCapHoursChanged;
            _cboCapHours.DropDownClosed += OnCapHoursDropDownClosed;
            _tip.SetToolTip(_cboCapHours, "固定时长模式的单次保活时长；修改后重新计时");
            _lblCapHint = MakeLabel("修改后重新计时，到点自动停止并关闭开关", new Point(200, 214), new Size(296, 22), UiTheme.FontSmall, UiTheme.Muted);

            _dotKeep = new StatusDot();
            _dotKeep.Location = new Point(20, 263);
            _dotKeep.Size = new Size(10, 10);
            _dotKeep.BackColor = UiTheme.Card;
            _dotKeep.DotColor = UiTheme.Muted;
            _lblKeepStatus = MakeLabel("保活未开启", new Point(38, 255), new Size(454, 24), UiTheme.FontBody, UiTheme.Muted);
            _lblKeepStatus.AutoEllipsis = true;

            _lblAutoStart = MakeLabel("开机自动启动", new Point(20, 292), new Size(280, 24), UiTheme.FontBody, UiTheme.Text);
            _toggleAutoStart = new ToggleSwitch();
            _toggleAutoStart.Location = new Point(440, 288);
            _toggleAutoStart.Size = new Size(50, 28);
            _toggleAutoStart.BackColor = UiTheme.Card;
            _toggleAutoStart.Checked = true;
            _toggleAutoStart.CheckedChanged += OnAutoStartChanged;
            _tip.SetToolTip(_toggleAutoStart, "登录 Windows 后自动在托盘启动本程序（默认开启）");
            _lblAutoStartHint = MakeLabel("登录 Windows 后自动在托盘启动", new Point(20, 318), new Size(420, 16), UiTheme.FontTiny, UiTheme.Muted);

            _lblAutoUpdate = MakeLabel("自动更新（每天 08:00 检查）", new Point(20, 350), new Size(390, 24), UiTheme.FontBody, UiTheme.Text);
            _toggleAutoUpdate = new ToggleSwitch();
            _toggleAutoUpdate.Location = new Point(440, 346);
            _toggleAutoUpdate.Size = new Size(50, 28);
            _toggleAutoUpdate.BackColor = UiTheme.Card;
            _toggleAutoUpdate.Checked = true;
            _toggleAutoUpdate.CheckedChanged += OnAutoUpdateChanged;
            _tip.SetToolTip(_toggleAutoUpdate, "每天 08:00 后、浙政钉空闲时检查 GitHub 仓库，有新版自动替换并托盘启动");
            _lblAutoUpdateHint = MakeLabel("每天 08:00 后、浙政钉空闲时检查仓库；有新版自动替换并托盘启动", new Point(20, 376), new Size(476, 16), UiTheme.FontTiny, UiTheme.Muted);

            _cardKeep.Controls.Add(_lblCard2);
            _cardKeep.Controls.Add(_lblKeepTitle);
            _cardKeep.Controls.Add(_toggle);
            _cardKeep.Controls.Add(_lblKeepHint);
            _cardKeep.Controls.Add(_optWork);
            _cardKeep.Controls.Add(_optCap);
            _cardKeep.Controls.Add(_lblPolicyDesc);
            _cardKeep.Controls.Add(_lblCapHours);
            _cardKeep.Controls.Add(_cboCapHours);
            _cardKeep.Controls.Add(_lblCapHint);
            _cardKeep.Controls.Add(_dotKeep);
            _cardKeep.Controls.Add(_lblKeepStatus);
            _cardKeep.Controls.Add(_lblAutoStart);
            _cardKeep.Controls.Add(_toggleAutoStart);
            _cardKeep.Controls.Add(_lblAutoStartHint);
            _cardKeep.Controls.Add(_lblAutoUpdate);
            _cardKeep.Controls.Add(_toggleAutoUpdate);
            _cardKeep.Controls.Add(_lblAutoUpdateHint);
            Controls.Add(_cardKeep);

            // ---------------- Footer ----------------
            _lblFooter = new Label();
            _lblFooter.Text = "Windows 自动锁屏不受影响";
            _lblFooter.Location = new Point(24, 614);
            _lblFooter.Size = new Size(210, 22);
            _lblFooter.Font = UiTheme.FontTiny;
            _lblFooter.ForeColor = UiTheme.Faint;
            _lblFooter.BackColor = UiTheme.Bg;
            _lblFooter.AutoSize = false;
            Controls.Add(_lblFooter);

            _lnkHelp = new LinkLabel();
            _lnkHelp.Text = "详细说明";
            _lnkHelp.Location = new Point(248, 614);
            _lnkHelp.Size = new Size(66, 22);
            _lnkHelp.Font = new Font(UiTheme.FontTiny.FontFamily, 8f, FontStyle.Bold, GraphicsUnit.Point);
            _lnkHelp.LinkColor = Color.FromArgb(140, 176, 240);
            _lnkHelp.ActiveLinkColor = Color.White;
            _lnkHelp.VisitedLinkColor = Color.FromArgb(140, 176, 240);
            _lnkHelp.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkHelp.BackColor = UiTheme.Bg;
            _lnkHelp.TabStop = true;
            _lnkHelp.LinkClicked += delegate { ShowHelp(); };
            _tip.SetToolTip(_lnkHelp, "查看完整使用说明");
            Controls.Add(_lnkHelp);

            _lnkLog = new LinkLabel();
            _lnkLog.Text = "查看日志";
            _lnkLog.Location = new Point(340, 614);
            _lnkLog.Size = new Size(62, 22);
            _lnkLog.Font = UiTheme.FontTiny;
            _lnkLog.LinkColor = UiTheme.Muted;
            _lnkLog.ActiveLinkColor = UiTheme.Accent;
            _lnkLog.VisitedLinkColor = UiTheme.Muted;
            _lnkLog.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkLog.BackColor = UiTheme.Bg;
            _lnkLog.TabStop = false;
            _lnkLog.LinkClicked += delegate
            {
                try { Process.Start(new ProcessStartInfo(AppPaths.LogFile) { UseShellExecute = true }); } catch { }
            };
            _tip.SetToolTip(_lnkLog, AppPaths.LogFile);
            Controls.Add(_lnkLog);

            _btnUpdate = new RoundedButton();
            _btnUpdate.Text = "手动更新";
            _btnUpdate.Location = new Point(420, 608);
            _btnUpdate.Size = new Size(96, 28);
            _btnUpdate.Font = new Font(UiTheme.FontTiny.FontFamily, 8f, FontStyle.Bold, GraphicsUnit.Point);
            _btnUpdate.BackColor = UiTheme.Bg;
            _btnUpdate.NormalBack = Color.FromArgb(24, 40, 64);
            _btnUpdate.HoverBack = Color.FromArgb(34, 56, 88);
            _btnUpdate.PressedBack = Color.FromArgb(18, 30, 50);
            _btnUpdate.BorderColor = Color.FromArgb(62, 94, 138);
            _btnUpdate.TextColor = Color.FromArgb(190, 212, 246);
            _btnUpdate.Click += delegate { ShowManualUpdateDialog(); };
            _tip.SetToolTip(_btnUpdate, "手动更新：打开 GitHub 仓库页面（可能需要代理）");
            Controls.Add(_btnUpdate);

            ResumeLayout(false);
        }

        private void TitleBarOnPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle badge = new Rectangle(18, 10, 32, 32);
            if (_appIconBitmap != null)
            {
                InterpolationMode oldInterp = g.InterpolationMode;
                PixelOffsetMode oldPixel = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(_appIconBitmap, badge);
                g.InterpolationMode = oldInterp;
                g.PixelOffsetMode = oldPixel;
            }
            else
            {
                using (GraphicsPath p = UiTheme.RoundRect(badge, 7))
                using (SolidBrush br = new SolidBrush(UiTheme.Accent))
                    g.FillPath(br, p);
            }
            TextRenderer.DrawText(g, WindowTitle, UiTheme.FontTitle, new Point(58, 9), UiTheme.Text, TextFormatFlags.NoPadding);
            Size titleSize = TextRenderer.MeasureText(g, WindowTitle, UiTheme.FontTitle, new Size(320, 40), TextFormatFlags.NoPadding);
            Rectangle pill = new Rectangle(58 + titleSize.Width + 8, 10, 58, 20);
            using (GraphicsPath pillPath = UiTheme.RoundRect(pill, 10))
            using (SolidBrush pillFill = new SolidBrush(Color.FromArgb(26, 46, 82)))
            using (Pen pillPen = new Pen(Color.FromArgb(52, 96, 170), 1f))
            {
                g.FillPath(pillFill, pillPath);
                g.DrawPath(pillPen, pillPath);
            }
            using (Font pillFont = new Font(UiTheme.FontTitle.FontFamily, 8f, FontStyle.Bold, GraphicsUnit.Point))
            {
                TextRenderer.DrawText(g, "v" + AppVersion, pillFont, pill, Color.FromArgb(158, 200, 255),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            TextRenderer.DrawText(g, "客户端活动状态守护", UiTheme.FontTiny, new Point(59, 29), UiTheme.Muted, TextFormatFlags.NoPadding);
            using (Pen pen = new Pen(UiTheme.CardBorder, 1f))
                g.DrawLine(pen, 0, _titleBar.Height - 1, _titleBar.Width, _titleBar.Height - 1);
        }

        private void TitleBarMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, new IntPtr(NativeMethods.HTCAPTION), IntPtr.Zero);
            }
        }

        private void BuildTray()
        {
            _menu = new ContextMenuStrip();
            _miShow = new ToolStripMenuItem("显示主界面");
            _miShow.Font = new Font(_miShow.Font, FontStyle.Bold);
            _miShow.Click += delegate { ShowMain(); };
            _miHelp = new ToolStripMenuItem("详细说明（使用场景与规则）");
            _miHelp.Click += delegate { ShowMain(); ShowHelp(); };
            _miToggle = new ToolStripMenuItem("开启保活");
            _miToggle.Click += delegate
            {
                bool newState = !_toggle.Checked;
                _toggle.Checked = newState;
                _engine.SetDesired(newState);
                UpdateUiFromEngine();
            };
            _miExit = new ToolStripMenuItem("退出");
            _miExit.Click += delegate { ExitApp(); };
            _menu.Items.Add(_miShow);
            _menu.Items.Add(_miHelp);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miToggle);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miExit);

            _tray = new NotifyIcon();
            _tray.Icon = Icon ?? SystemIcons.Application;
            _tray.Text = "浙政钉状态保活";
            _tray.ContextMenuStrip = _menu;
            _tray.Visible = true;
            _tray.DoubleClick += delegate { ShowMain(); };
        }

        private void OnToggleChanged(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            _engine.SetDesired(_toggle.Checked);
            UpdateUiFromEngine();
        }

        private void OnModeSelected(string mode)
        {
            if (_updatingUi) return;
            _engine.SetMode(mode);
            UpdateUiFromEngine();
        }

        private void OnCapHoursChanged(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            // While the drop-down is open, some Windows themes temporarily change the
            // highlighted index as the mouse moves. Do not commit or fight that selection
            // until the drop-down closes.
            if (_cboCapHours.DroppedDown) return;
            if (_cboCapHours.SelectedIndex < 0) return;
            _engine.SetCapHours(_cboCapHours.SelectedIndex + 1);
            UpdateUiFromEngine();
        }

        private void OnCapHoursDropDownClosed(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            if (_cboCapHours.SelectedIndex < 0) return;
            _engine.SetCapHours(_cboCapHours.SelectedIndex + 1);
            UpdateUiFromEngine();
        }

        private void OnAutoStartChanged(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            bool desired = _toggleAutoStart.Checked;
            if (!AutoStartManager.SetEnabled(desired))
            {
                _updatingUi = true;
                _toggleAutoStart.Checked = _autoStartEnabled;
                _updatingUi = false;
                _lblAutoStartHint.Text = "设置开机自启失败，请检查注册表权限";
                return;
            }
            _autoStartEnabled = desired;
            _engine.SetAutoStart(desired);
            _lblAutoStartHint.Text = desired ? "登录 Windows 后自动在托盘启动" : "未开启：需要时手动启动";
            ApplyAutoUpdateVisibility();
            UpdateUiFromEngine();
        }

        private void ApplyAutoUpdateVisibility()
        {
            bool show = _autoStartEnabled;
            _lblAutoUpdate.Visible = show;
            _toggleAutoUpdate.Visible = show;
            _lblAutoUpdateHint.Visible = show;
            int cardH = show ? 402 : 344;
            int footerY = show ? 614 : 556;
            int clientH = show ? 650 : 592;
            if (_cardKeep.Height != cardH) _cardKeep.Height = cardH;
            if (ClientSize.Height != clientH) ClientSize = new Size(560, clientH);
            if (_lblFooter.Top != footerY)
            {
                _lblFooter.Location = new Point(24, footerY);
                _lnkHelp.Location = new Point(248, footerY);
                _lnkLog.Location = new Point(340, footerY);
                _btnUpdate.Location = new Point(420, footerY - 6);
            }
        }

        private void OnAutoUpdateChanged(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            bool desired = _toggleAutoUpdate.Checked;
            _autoUpdateEnabled = desired;
            _engine.SetAutoUpdate(desired);
        }

        private static string RemainingText(DateTime endUtc)
        {
            double seconds = Math.Max(0, (endUtc - DateTime.UtcNow).TotalSeconds);
            int minutes = (int)Math.Ceiling(seconds / 60.0);
            if (minutes >= 60)
            {
                int h = minutes / 60;
                int m = minutes % 60;
                return m > 0 ? h + " 小时 " + m + " 分" : h + " 小时";
            }
            return Math.Max(1, minutes) + " 分钟";
        }

        private void UpdateUiFromEngine()
        {
            if (_exiting || IsDisposed) return;
            EngineSnapshot s = _engine.GetSnapshot();

            _updatingUi = true;
            _toggle.Checked = s.DesiredOn;
            _toggleAutoUpdate.Checked = _autoUpdateEnabled;
            _toggleAutoStart.Checked = _autoStartEnabled;
            ApplyAutoUpdateVisibility();
            _lblAutoStartHint.Text = _autoStartEnabled ? "登录 Windows 后自动在托盘启动" : "未开启：需要时手动启动";
            _optWork.Selected = s.Mode != "cap";
            _optCap.Selected = s.Mode == "cap";
            bool capMode = s.Mode == "cap";
            _lblCapHours.Visible = capMode;
            _cboCapHours.Visible = capMode;
            _lblCapHint.Visible = capMode;
            int idx = Math.Max(0, Math.Min(11, s.CapHours - 1));
            if (!_cboCapHours.DroppedDown && _cboCapHours.SelectedIndex != idx)
                _cboCapHours.SelectedIndex = idx;
            _updatingUi = false;

            if (s.Mode == "cap")
            {
                _lblKeepHint.Text = "所选时长内保持在线，离开工位不用回来扫码；到点停止并恢复原生锁定。详见「详细说明」。";
                _lblPolicyDesc.Text =
                    "开启后在所选时长内直接保活，离开工位也不用回来扫码。\r\n" +
                    "到点自动停止并关闭主开关，恢复原生 30 分钟空闲计时；\r\n" +
                    "需手动重新开启。";
            }
            else
            {
                _lblKeepHint.Text = "08:00–18:00 保持在线，离开工位不用回来扫码；时段外恢复原生锁定。详见「详细说明」。";
                _lblPolicyDesc.Text =
                    "北京时间 08:00–18:00 直接保活，离开工位也不用回来扫码。\r\n" +
                    "时段外自动恢复原生 30 分钟空闲计时，\r\n" +
                    "次日 08:00 自动恢复（每日窗口 10 小时）。";
            }

            if (s.Detected)
            {
                _dotDetect.DotColor = UiTheme.Green;
                _lblDetect.Text = "已检测到浙政钉客户端";
                _lblDetect.ForeColor = UiTheme.Text;
                string sub = "DingTalkGov.exe · PID " + s.Pid;
                if (!string.IsNullOrEmpty(s.Version)) sub += " · v" + s.Version;
                _lblDetectSub.Text = sub;
            }
            else
            {
                _dotDetect.DotColor = UiTheme.Amber;
                _lblDetect.Text = "未检测到浙政钉客户端";
                _lblDetect.ForeColor = UiTheme.Amber;
                _lblDetectSub.Text = "正在自动监控，启动浙政钉后会自动识别";
            }

            Color dot = UiTheme.Muted;
            Color textColor = UiTheme.Muted;
            string status = "保活未开启";
            string modeLabel = s.Mode == "cap" ? "固定时长" : "工作日模式";
            switch (s.Phase)
            {
                case KeepPhase.Off:
                    status = "保活未开启";
                    break;
                case KeepPhase.WaitingForClient:
                    dot = UiTheme.Amber; textColor = UiTheme.Amber;
                    status = "等待浙政钉客户端上线（自动监测中）";
                    break;
                case KeepPhase.WaitingForProcess:
                    dot = UiTheme.Amber; textColor = UiTheme.Amber;
                    status = "正在读取客户端状态…";
                    break;
                case KeepPhase.Running:
                    dot = UiTheme.Green; textColor = UiTheme.Green;
                    if (s.Mode == "cap" && s.SessionEndUtc != DateTime.MinValue)
                    {
                        status = modeLabel + " · 保活中 · 剩余 " + RemainingText(s.SessionEndUtc);
                    }
                    else
                    {
                        string when = s.LastReportUtc == DateTime.MinValue ? "--:--:--" : s.LastReportUtc.ToLocalTime().ToString("HH:mm:ss");
                        status = modeLabel + " · 保活中 · 最近上报 " + when;
                    }
                    break;
                case KeepPhase.PausedOffHours:
                    dot = UiTheme.Amber; textColor = UiTheme.Amber;
                    status = string.IsNullOrEmpty(s.Detail) ? "非工作时段（08:00–18:00 外）：已暂停并恢复原生空闲计时，08:00 自动恢复" : s.Detail;
                    break;
                case KeepPhase.Expired:
                    dot = UiTheme.Amber; textColor = UiTheme.Amber;
                    status = string.IsNullOrEmpty(s.Detail) ? "保活已停止，需手动重新开启" : s.Detail;
                    break;
                case KeepPhase.Unsupported:
                    dot = UiTheme.Red; textColor = UiTheme.Red;
                    status = "暂无法保活：" + (s.Detail ?? "当前客户端版本未适配");
                    break;
                case KeepPhase.Error:
                    dot = UiTheme.Red; textColor = UiTheme.Red;
                    status = "保活异常：" + (s.Detail ?? "未知错误");
                    break;
            }
            _dotKeep.DotColor = dot;
            _lblKeepStatus.ForeColor = textColor;
            _lblKeepStatus.Text = status;
            _tip.SetToolTip(_lblKeepStatus, status);
            _miToggle.Text = s.DesiredOn ? "暂停保活" : "开启保活";
        }

        private void HideToTray()
        {
            if (_exiting) return;
            Hide();
            if (!_balloonShown)
            {
                _balloonShown = true;
                try
                {
                    _tray.ShowBalloonTip(2500, "浙政钉状态保活",
                        "程序已最小化到系统托盘，双击托盘图标可重新打开。", ToolTipIcon.Info);
                }
                catch { }
            }
        }

        private void PromptCloseAction()
        {
            if (_exiting || IsDisposed) return;
            CloseChoice choice = CloseChoice.Cancel;
            using (CloseChoiceDialog dlg = new CloseChoiceDialog())
            {
                dlg.ShowDialog(this);
                choice = dlg.Result;
            }
            if (choice == CloseChoice.MinimizeToTray)
            {
                HideToTray();
            }
            else if (choice == CloseChoice.Exit)
            {
                ExitApp();
            }
        }

        private void ShowManualUpdateDialog()
        {
            if (_exiting || IsDisposed) return;
            ManualUpdateAction action = ManualUpdateAction.None;
            using (ManualUpdateDialog dlg = new ManualUpdateDialog())
            {
                if (Visible) dlg.ShowDialog(this);
                else dlg.ShowDialog();
                action = dlg.Result;
            }
            if (action == ManualUpdateAction.EnableAuto)
            {
                EnableAutoStartAndUpdate();
            }
            else if (action == ManualUpdateAction.OpenRepo)
            {
                OpenRepositoryPage();
            }
        }

        private void EnableAutoStartAndUpdate()
        {
            if (!AutoStartManager.SetEnabled(true))
            {
                MessageBox.Show(this, "设置开机自动启动失败，请检查注册表权限。", "手动更新",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _autoStartEnabled = true;
            _autoUpdateEnabled = true;
            _updatingUi = true;
            _toggleAutoStart.Checked = true;
            _toggleAutoUpdate.Checked = true;
            _updatingUi = false;
            _lblAutoStartHint.Text = "登录 Windows 后自动在托盘启动";
            _engine.SetAutoStart(true);
            _engine.SetAutoUpdate(true);
            ApplyAutoUpdateVisibility();
            UpdateUiFromEngine();
        }

        private void OpenRepositoryPage()
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://github.com/kingofpantheon/zzd-keepalive")
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "无法打开浏览器：" + ex.Message +
                    "\r\n请自行在浏览器打开 https://github.com/kingofpantheon/zzd-keepalive（可能需要配置代理）。",
                    "手动更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ShowHelp()
        {
            if (_exiting || IsDisposed) return;
            using (HelpDialog dlg = new HelpDialog())
            {
                if (Visible) dlg.ShowDialog(this);
                else dlg.ShowDialog();
            }
            UpdateUiFromEngine();
        }

        private void ShowMain()
        {
            if (_exiting || IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new MethodInvoker(ShowMain)); return; }
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            NativeMethods.SetForegroundWindow(Handle);
            UpdateUiFromEngine();
        }

        private void ExitApp()
        {
            if (_exiting) return;
            _exiting = true;
            try { _uiTimer.Stop(); } catch { }
            try { if (_autoUpdater != null) _autoUpdater.Stop(); } catch { }
            try { _engine.Shutdown(); } catch { }
            try { if (_tray != null) _tray.Visible = false; } catch { }
            Close();
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                if (!_promptingClose)
                {
                    _promptingClose = true;
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        try { PromptCloseAction(); }
                        finally { _promptingClose = false; }
                    }));
                }
                return;
            }
            _exiting = true;
            try { _engine.Shutdown(); } catch { }
            try { if (_tray != null) _tray.Visible = false; } catch { }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _uiTimer.Stop(); _uiTimer.Dispose(); } catch { }
            try { if (_autoUpdater != null) _autoUpdater.Stop(); } catch { }
            try { if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
            try { _tip.Dispose(); } catch { }
            try { if (_appIconBitmap != null) _appIconBitmap.Dispose(); } catch { }
            base.OnFormClosed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_SHOW_MAIN)
            {
                ShowMain();
                return;
            }
            base.WndProc(ref m);
        }
    }
}
