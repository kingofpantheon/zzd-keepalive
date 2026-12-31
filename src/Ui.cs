using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZzdKeepAlive
{
    internal static class UiTheme
    {
        public static readonly Color Bg = Color.FromArgb(13, 18, 26);
        public static readonly Color BgTop = Color.FromArgb(17, 24, 36);
        public static readonly Color Card = Color.FromArgb(22, 30, 43);
        public static readonly Color CardHover = Color.FromArgb(28, 38, 53);
        public static readonly Color CardBorder = Color.FromArgb(38, 51, 68);
        public static readonly Color Control = Color.FromArgb(31, 43, 60);
        public static readonly Color ControlHover = Color.FromArgb(40, 55, 77);
        public static readonly Color ControlBorder = Color.FromArgb(52, 70, 94);
        public static readonly Color Text = Color.FromArgb(232, 239, 248);
        public static readonly Color Muted = Color.FromArgb(137, 152, 172);
        public static readonly Color Faint = Color.FromArgb(92, 107, 128);
        public static readonly Color Accent = Color.FromArgb(62, 132, 255);
        public static readonly Color Green = Color.FromArgb(52, 211, 153);
        public static readonly Color Amber = Color.FromArgb(245, 184, 75);
        public static readonly Color Red = Color.FromArgb(255, 112, 112);

        public static Font FontTitle;
        public static Font FontHeader;
        public static Font FontBig;
        public static Font FontBody;
        public static Font FontSmall;
        public static Font FontTiny;
        public static Font FontButton;

        static UiTheme()
        {
            string family = PickFamily(new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI", "Tahoma" });
            FontTitle = new Font(family, 10.5f, FontStyle.Bold, GraphicsUnit.Point);
            FontHeader = new Font(family, 10.5f, FontStyle.Bold, GraphicsUnit.Point);
            FontBig = new Font(family, 13.5f, FontStyle.Bold, GraphicsUnit.Point);
            FontBody = new Font(family, 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            FontSmall = new Font(family, 8.5f, FontStyle.Regular, GraphicsUnit.Point);
            FontTiny = new Font(family, 8.0f, FontStyle.Regular, GraphicsUnit.Point);
            FontButton = new Font(family, 9.0f, FontStyle.Regular, GraphicsUnit.Point);
        }

        private static string PickFamily(string[] candidates)
        {
            try
            {
                FontFamily[] fams = FontFamily.Families;
                foreach (string c in candidates)
                {
                    foreach (FontFamily f in fams)
                    {
                        if (string.Equals(f.Name, c, StringComparison.OrdinalIgnoreCase)) return c;
                    }
                }
            }
            catch { }
            return SystemFonts.DefaultFont.FontFamily.Name;
        }

        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    internal class RoundedPanel : Panel
    {
        public int Radius = 12;
        public Color BorderColor = UiTheme.CardBorder;

        public RoundedPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Card;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = UiTheme.RoundRect(r, Radius))
            using (SolidBrush b = new SolidBrush(BackColor))
            using (Pen pen = new Pen(BorderColor, 1f))
            {
                e.Graphics.FillPath(b, p);
                e.Graphics.DrawPath(pen, p);
            }
        }
    }

    internal class RoundedButton : Control
    {
        private bool _hover;
        private bool _down;
        public int Radius = 8;
        public Color NormalBack = UiTheme.Control;
        public Color HoverBack = UiTheme.ControlHover;
        public Color PressedBack = Color.FromArgb(47, 66, 92);
        public Color BorderColor = UiTheme.ControlBorder;
        public Color TextColor = UiTheme.Text;

        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Font = UiTheme.FontButton;
            BackColor = UiTheme.Card;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bg = !Enabled ? Color.FromArgb(26, 34, 46) : (_down ? PressedBack : (_hover ? HoverBack : NormalBack));
            Color fg = Enabled ? TextColor : UiTheme.Faint;
            Color border = Enabled ? BorderColor : Color.FromArgb(36, 46, 60);
            using (GraphicsPath p = UiTheme.RoundRect(r, Radius))
            using (SolidBrush b = new SolidBrush(bg))
            using (Pen pen = new Pen(Focused && Enabled ? UiTheme.Accent : border, 1f))
            {
                e.Graphics.FillPath(b, p);
                e.Graphics.DrawPath(pen, p);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    internal class ToggleSwitch : Control
    {
        private bool _checked;
        private bool _hover;
        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            Size = new Size(50, 28);
            BackColor = UiTheme.Card;
            AccessibleName = "客户端状态保活开关";
            AccessibleRole = AccessibleRole.CheckButton;
        }

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked != value) { _checked = value; Invalidate(); } }
        }

        protected override void OnClick(EventArgs e)
        {
            _checked = !_checked;
            Invalidate();
            EventHandler h = CheckedChanged;
            if (h != null) h(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int h = Height, w = Width;
            int trackH = Math.Min(h, 26);
            int y = (h - trackH) / 2;
            Rectangle track = new Rectangle(0, y, w - 1, trackH - 1);
            using (GraphicsPath p = UiTheme.RoundRect(track, trackH / 2))
            using (SolidBrush b = new SolidBrush(_checked ? UiTheme.Accent : (_hover ? Color.FromArgb(52, 68, 92) : Color.FromArgb(42, 56, 76))))
                g.FillPath(b, p);
            int knob = trackH - 8;
            int kx = _checked ? w - knob - 4 : 4;
            int ky = (h - knob) / 2;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                g.FillEllipse(shadow, kx, ky + 1, knob, knob);
            using (SolidBrush kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, kx, ky, knob, knob);
            if (Focused)
            {
                using (Pen pen = new Pen(Color.FromArgb(160, 255, 255, 255), 1f))
                    g.DrawEllipse(pen, kx - 2, ky - 2, knob + 4, knob + 4);
            }
        }
    }

    internal class StatusDot : Control
    {
        private Color _color = UiTheme.Muted;
        public StatusDot()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(12, 12);
            BackColor = UiTheme.Card;
            TabStop = false;
        }
        public Color DotColor
        {
            get { return _color; }
            set { if (_color != value) { _color = value; Invalidate(); } }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Math.Min(Width, Height) - 2;
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(55, _color)))
                e.Graphics.FillEllipse(glow, 0, 0, d + 2, d + 2);
            using (SolidBrush b = new SolidBrush(_color))
                e.Graphics.FillEllipse(b, 1, 1, d, d);
        }
    }

    internal class TitleBarButton : Control
    {
        private bool _hover;
        public bool IsClose;
        public TitleBarButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = false;
            BackColor = UiTheme.Bg;
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (_hover)
            {
                using (SolidBrush b = new SolidBrush(IsClose ? Color.FromArgb(196, 52, 64) : Color.FromArgb(31, 42, 58)))
                    g.FillRectangle(b, ClientRectangle);
            }
            using (Pen pen = new Pen(Color.FromArgb(210, 222, 238), 1.4f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                float cx = Width / 2f, cy = Height / 2f;
                if (IsClose)
                {
                    g.DrawLine(pen, cx - 4.5f, cy - 4.5f, cx + 4.5f, cy + 4.5f);
                    g.DrawLine(pen, cx + 4.5f, cy - 4.5f, cx - 4.5f, cy + 4.5f);
                }
                else
                {
                    g.DrawLine(pen, cx - 5f, cy + 0.5f, cx + 5f, cy + 0.5f);
                }
            }
        }
    }

    internal class ModeOptionButton : Control
    {
        private bool _selected;
        private bool _hover;
        public string TitleText = "";
        public string SubtitleText = "";

        public ModeOptionButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            BackColor = UiTheme.Card;
            AccessibleRole = AccessibleRole.RadioButton;
        }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Invalidate(); } }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bg = _selected ? Color.FromArgb(24, 42, 72) : (_hover ? UiTheme.ControlHover : UiTheme.Control);
            Color border = _selected ? UiTheme.Accent : (_hover ? Color.FromArgb(72, 98, 134) : UiTheme.ControlBorder);
            using (GraphicsPath p = UiTheme.RoundRect(r, 10))
            using (SolidBrush b = new SolidBrush(bg))
            using (Pen pen = new Pen(border, _selected ? 1.6f : 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            int cy = Height / 2;
            Rectangle radio = new Rectangle(14, cy - 8, 16, 16);
            using (Pen rp = new Pen(_selected ? UiTheme.Accent : UiTheme.Muted, 1.5f))
                g.DrawEllipse(rp, radio);
            if (_selected)
            {
                using (SolidBrush rb = new SolidBrush(UiTheme.Accent))
                    g.FillEllipse(rb, radio.X + 4, radio.Y + 4, 8, 8);
            }
            if (Focused)
            {
                using (Pen fp = new Pen(Color.FromArgb(120, 255, 255, 255), 1f))
                {
                    Rectangle fr = new Rectangle(2, 2, Width - 5, Height - 5);
                    using (GraphicsPath fpath = UiTheme.RoundRect(fr, 8)) g.DrawPath(fp, fpath);
                }
            }
            TextRenderer.DrawText(g, TitleText, UiTheme.FontHeader,
                new Rectangle(40, 8, Width - 48, 22),
                _selected ? Color.White : UiTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, SubtitleText, UiTheme.FontTiny,
                new Rectangle(40, 31, Width - 48, 18),
                _selected ? Color.FromArgb(170, 196, 232) : UiTheme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    internal enum CloseChoice
    {
        Cancel,
        MinimizeToTray,
        Exit
    }

    internal sealed class CloseChoiceDialog : Form
    {
        public CloseChoice Result = CloseChoice.Cancel;

        public CloseChoiceDialog()
        {
            Text = "关闭浙政钉状态保活";
            ClientSize = new Size(460, 238);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = UiTheme.Bg;
            Font = UiTheme.FontBody;
            KeyPreview = true;

            Label title = new Label();
            title.Text = "关闭浙政钉状态保活？";
            title.Location = new Point(24, 20);
            title.Size = new Size(412, 30);
            title.Font = new Font(UiTheme.FontTitle.FontFamily, 12.5f, FontStyle.Bold, GraphicsUnit.Point);
            title.ForeColor = UiTheme.Text;
            title.BackColor = UiTheme.Bg;
            title.AutoSize = false;
            Controls.Add(title);

            Label body = new Label();
            body.Text = "最小化到托盘：窗口收起，状态保活继续在后台运行。\r\n退出程序：结束程序，并把浙政钉的锁屏超时恢复为原值。";
            body.Location = new Point(24, 62);
            body.Size = new Size(414, 58);
            body.Font = UiTheme.FontBody;
            body.ForeColor = UiTheme.Muted;
            body.BackColor = UiTheme.Bg;
            body.AutoSize = false;
            body.UseMnemonic = false;
            Controls.Add(body);

            RoundedButton btnCancel = new RoundedButton();
            btnCancel.Text = "取消";
            btnCancel.Location = new Point(24, 164);
            btnCancel.Size = new Size(86, 40);
            btnCancel.BackColor = UiTheme.Bg;
            btnCancel.Click += delegate { Finish(CloseChoice.Cancel); };
            Controls.Add(btnCancel);

            RoundedButton btnExit = new RoundedButton();
            btnExit.Text = "退出程序";
            btnExit.Location = new Point(188, 164);
            btnExit.Size = new Size(112, 40);
            btnExit.BackColor = UiTheme.Bg;
            btnExit.TextColor = UiTheme.Red;
            btnExit.BorderColor = Color.FromArgb(92, 50, 58);
            btnExit.HoverBack = Color.FromArgb(62, 36, 44);
            btnExit.PressedBack = Color.FromArgb(80, 40, 50);
            btnExit.Click += delegate { Finish(CloseChoice.Exit); };
            Controls.Add(btnExit);

            RoundedButton btnMin = new RoundedButton();
            btnMin.Text = "最小化到托盘";
            btnMin.Location = new Point(310, 164);
            btnMin.Size = new Size(126, 40);
            btnMin.BackColor = UiTheme.Bg;
            btnMin.NormalBack = UiTheme.Accent;
            btnMin.HoverBack = Color.FromArgb(92, 150, 255);
            btnMin.PressedBack = Color.FromArgb(47, 111, 224);
            btnMin.BorderColor = Color.FromArgb(100, 156, 255);
            btnMin.TextColor = Color.White;
            btnMin.Click += delegate { Finish(CloseChoice.MinimizeToTray); };
            Controls.Add(btnMin);

            ActiveControl = btnMin;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(UiTheme.CardBorder, 1f))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Finish(CloseChoice.Cancel);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        private void Finish(CloseChoice choice)
        {
            Result = choice;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal enum ManualUpdateAction
    {
        None,
        EnableAuto,
        OpenRepo
    }

    internal sealed class ManualUpdateDialog : Form
    {
        public ManualUpdateAction Result = ManualUpdateAction.None;

        public ManualUpdateDialog()
        {
            Text = "手动更新 · 浙政钉状态保活";
            ClientSize = new Size(520, 330);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = UiTheme.Bg;
            Font = UiTheme.FontBody;
            KeyPreview = true;

            Label title = new Label();
            title.Text = "手动更新";
            title.Location = new Point(24, 20);
            title.Size = new Size(472, 30);
            title.Font = new Font(UiTheme.FontTitle.FontFamily, 12.5f, FontStyle.Bold, GraphicsUnit.Point);
            title.ForeColor = UiTheme.Text;
            title.BackColor = UiTheme.Bg;
            Controls.Add(title);

            Label body = new Label();
            body.Text =
                "手动更新会打开 GitHub 仓库页面。\r\n\r\n" +
                "如果浏览器打不开，可能是缺少代理而无法连通 GitHub；\r\n" +
                "请自行给浏览器/系统配置代理后再试，\r\n" +
                "或开启自动更新：让本程序每天 08:00 后自动尝试连接仓库\r\n" +
                "（自动 ping），什么时候能连通就什么时候检查更新。\r\n\r\n" +
                "左边按钮：立即开启开机自动启动和自动更新。\r\n" +
                "右边按钮：关闭弹窗并打开仓库页面。";
            body.Location = new Point(24, 58);
            body.Size = new Size(472, 168);
            body.Font = UiTheme.FontBody;
            body.ForeColor = UiTheme.Muted;
            body.BackColor = UiTheme.Bg;
            body.AutoSize = false;
            body.UseMnemonic = false;
            Controls.Add(body);

            RoundedButton btnAuto = new RoundedButton();
            btnAuto.Text = "开启自启并自动更新";
            btnAuto.Location = new Point(24, 266);
            btnAuto.Size = new Size(230, 42);
            btnAuto.BackColor = UiTheme.Bg;
            btnAuto.NormalBack = UiTheme.Accent;
            btnAuto.HoverBack = Color.FromArgb(92, 150, 255);
            btnAuto.PressedBack = Color.FromArgb(47, 111, 224);
            btnAuto.BorderColor = Color.FromArgb(100, 156, 255);
            btnAuto.TextColor = Color.White;
            btnAuto.Click += delegate { Finish(ManualUpdateAction.EnableAuto); };
            Controls.Add(btnAuto);

            RoundedButton btnOpen = new RoundedButton();
            btnOpen.Text = "关闭弹窗并打开仓库";
            btnOpen.Location = new Point(266, 266);
            btnOpen.Size = new Size(230, 42);
            btnOpen.BackColor = UiTheme.Bg;
            btnOpen.NormalBack = Color.FromArgb(26, 42, 66);
            btnOpen.HoverBack = Color.FromArgb(36, 58, 90);
            btnOpen.PressedBack = Color.FromArgb(20, 34, 56);
            btnOpen.BorderColor = Color.FromArgb(70, 104, 150);
            btnOpen.TextColor = Color.FromArgb(205, 221, 242);
            btnOpen.Click += delegate { Finish(ManualUpdateAction.OpenRepo); };
            Controls.Add(btnOpen);

            ActiveControl = btnOpen;
        }

        private void Finish(ManualUpdateAction action)
        {
            Result = action;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(UiTheme.CardBorder, 1f))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    internal sealed class HelpDialog : Form
    {
        public HelpDialog()
        {
            Text = "详细说明 · 论为什么我在使用内网电脑的时候希望外网电脑上的浙政钉不挂锁";
            ClientSize = new Size(620, 620);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = UiTheme.Bg;
            Font = UiTheme.FontBody;
            KeyPreview = true;

            Label title = new Label();
            title.Text = "论为什么我在使用内网电脑的时候希望外网电脑上的浙政钉不挂锁";
            title.Location = new Point(24, 16);
            title.Size = new Size(572, 30);
            title.Font = new Font(UiTheme.FontTitle.FontFamily, 12.5f, FontStyle.Bold, GraphicsUnit.Point);
            title.ForeColor = UiTheme.Text;
            title.BackColor = UiTheme.Bg;
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = "内网办公时，外网电脑上的浙政钉按设定时段/时长保持在线，回来不用反复扫码";
            sub.Location = new Point(24, 48);
            sub.Size = new Size(572, 22);
            sub.Font = UiTheme.FontSmall;
            sub.ForeColor = UiTheme.Muted;
            sub.BackColor = UiTheme.Bg;
            Controls.Add(sub);

            Panel scroll = new Panel();
            scroll.Location = new Point(24, 80);
            scroll.Size = new Size(572, 474);
            scroll.BackColor = UiTheme.Card;
            scroll.AutoScroll = true;
            scroll.Padding = new Padding(18, 14, 18, 14);
            Controls.Add(scroll);

            int y = 14;
            AddSection(scroll, "一、场景",
                "日常办公常见两台电脑：内网电脑处理内网业务，外网电脑挂着浙政钉。\r\n" +
                "人在内网电脑前工作时，外网电脑没人操作浙政钉；按客户端自己的空闲规则，一段时间不操作就会锁屏，回来还得掏手机扫码重新登录。\r\n" +
                "一天里反复离开、回来，就会反复被锁、反复扫码。这个工具就是为这个场景做的：在内网电脑上办公的这段时间，让外网电脑上的浙政钉保持在线。",
                ref y);
            AddSection(scroll, "二、两种模式",
                "• 工作日模式：北京时间 08:00–18:00 保持在线。时段外自动停止保活并恢复原生 30 分钟空闲计时，次日 08:00 自动恢复；主开关保持开启。每日窗口最长 10 小时。\r\n" +
                "• 固定时长模式：单次可选 1–12 小时；所选时长内保持在线，到点自动停止、恢复原生 30 分钟空闲计时并关闭主开关，需要时手动重新开启；修改时长会重新计时。\r\n" +
                "• 开机自动启动：默认开启。登录 Windows 后自动在托盘启动本程序；若上次是固定时长模式，自启动时默认切换到工作日模式（主开关状态保持）。\r\n" +
                "• 自动更新：只有开启「开机自动启动」后才显示此按钮，且默认开启；关闭开机自动启动时按钮隐藏、不会自动更新。每天 08:00 后、浙政钉不在前台时检查 GitHub 最新 Release；有新版本则下载到同目录的新版本 exe，校验 PE/文件版本后由新版接管：等旧进程退出、删除旧 exe、启动新版隐藏到托盘。每天最多检查一次。",
                ref y);
            AddSection(scroll, "三、怎么做的",
                "只对运行中的浙政钉进程修改两个空闲锁定字段：锁屏超时（30 → 32767 分钟）和 LastActiveTime（每 60 秒刷新为当前时间）。\r\n" +
                "客户端未锁定时大约每 30 秒会把超时写回 30 分钟，本程序会持续改回；到工作时段结束或固定时长到点，就把超时恢复为原生值并停止刷新。\r\n" +
                "不需要模拟键鼠输入，不要求浙政钉在前台，也不要求你在外网电脑前。",
                ref y);
            AddSection(scroll, "四、它不做什么",
                "不修改客户端磁盘文件或客户端相关注册表，不修改账号、密码、聊天记录或服务端设置，不读取聊天内容，不联网上传。仅为开机自启动写入当前用户 Run 项（主界面可关闭）；开启自动更新时会访问 GitHub 检查版本并下载新版。\r\n" +
                "不代替手机扫码：客户端已经锁上后仍需正常扫码解锁。\r\n" +
                "关闭主开关或退出程序会立即恢复客户端原生超时；工作时段结束或固定时长到点也会恢复原生超时。",
                ref y);
            AddSection(scroll, "五、适配与限制",
                "当前仅支持 32 位客户端，实测 2.32.0-Release.5 与自动升级后的 2.34.0-Release.1。字段定位采用 PE32 头/节表校验 + .text 特征扫描 + 候选对象校验，只有唯一候选通过才写入，否则界面显示“暂无法保活”。\r\n" +
                "界面上的客户端版本号取注册表 DisplayVersion，自动升级后该值可能滞后。程序被强制结束时不保证恢复，客户端重启或下个定时写回会恢复原生 30 分钟。\r\n" +
                "仅适合在自己的外网电脑上使用；离开前请确认是否仍需要保持在线。",
                ref y);
            AddSection(scroll, "六、规则速查",
                "• 工作时段：北京时间 08:00–18:00；时段外暂停并恢复原生 30 分钟空闲计时，次日 08:00 自动恢复。\r\n" +
                "• 固定时长：单次 1–12 小时可选；到点自动停止、关闭主开关并恢复原生超时，需手动重新开启；修改时长重新计时。\r\n" +
                "• 开机自动启动：默认开启；自启动时如上次为固定时长模式则切到工作日模式；工作日模式主开关状态不因关闭软件而改变。\r\n" +
                "• 自动更新：仅开机自动启动开启时显示，默认开启；每天 08:00 后、浙政钉未在前台时检查一次，有新版自动替换并托盘启动；关闭开机自启动后按钮隐藏且不更新。\r\n" +
                "• 右下角「手动更新」按钮会弹窗说明浏览器访问 GitHub 可能需要代理；弹窗左按钮一键开启开机自启和自动更新，右按钮关闭弹窗并打开 GitHub 仓库页面。\r\n" +
                "• 自动监测 DingTalkGov.exe，启动/退出/重启都会自动识别。\r\n" +
                "• 关闭窗口时可选“最小化到托盘 / 退出程序 / 取消”；退出程序会恢复客户端原生超时。",
                ref y);
            AddSection(scroll, "版本信息",
                "浙政钉状态保活 v" + MainForm.AppVersion + " · 单文件程序，无遥测；自动更新时访问 GitHub 检查并下载新版。",
                ref y);

            RoundedButton ok = new RoundedButton();
            ok.Text = "我知道了";
            ok.Location = new Point(452, 568);
            ok.Size = new Size(120, 36);
            ok.BackColor = UiTheme.Bg;
            ok.NormalBack = UiTheme.Accent;
            ok.HoverBack = Color.FromArgb(92, 150, 255);
            ok.PressedBack = Color.FromArgb(47, 111, 224);
            ok.BorderColor = Color.FromArgb(100, 156, 255);
            ok.TextColor = Color.White;
            ok.Click += delegate { Close(); };
            Controls.Add(ok);
            ActiveControl = ok;
        }

        private static void AddSection(Panel panel, string heading, string body, ref int y)
        {
            Label h = new Label();
            h.AutoSize = true;
            h.MaximumSize = new Size(520, 0);
            h.Text = heading;
            h.Font = UiTheme.FontHeader;
            h.ForeColor = UiTheme.Text;
            h.BackColor = UiTheme.Card;
            h.Location = new Point(18, y);
            panel.Controls.Add(h);
            y += h.PreferredHeight + 4;

            Label b = new Label();
            b.AutoSize = true;
            b.MaximumSize = new Size(520, 0);
            b.Text = body;
            b.Font = UiTheme.FontBody;
            b.ForeColor = Color.FromArgb(186, 199, 218);
            b.BackColor = UiTheme.Card;
            b.Location = new Point(18, y);
            panel.Controls.Add(b);
            y += b.PreferredHeight + 16;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(UiTheme.CardBorder, 1f))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }
}
