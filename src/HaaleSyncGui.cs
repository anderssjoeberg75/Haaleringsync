using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace HaaleSync.Gui
{
    internal static class NativeMethods
    {
        [DllImport("user32.dll")]
        internal static extern bool SetProcessDPIAware();

        [DllImport("dwmapi.dll")]
        internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        internal const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        internal const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;

        internal static void EnableDarkTitleBar(IntPtr handle)
        {
            try
            {
                int useDark = 1;
                if (DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));
                }
            }
            catch
            {
                // Ignorera på äldre Windows-versioner
            }
        }
    }

    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(13, 17, 23);           // #0d1117
        public static readonly Color Card = Color.FromArgb(22, 27, 34);         // #161b22
        public static readonly Color InputBg = Color.FromArgb(13, 17, 23);      // #0d1117
        public static readonly Color Border = Color.FromArgb(48, 54, 61);       // #30363d
        public static readonly Color CardBorder = Color.FromArgb(38, 44, 54);   // #262c36
        public static readonly Color Text = Color.FromArgb(230, 237, 243);      // #e6edf3
        public static readonly Color Muted = Color.FromArgb(139, 148, 158);     // #8b949e
        public static readonly Color Accent = Color.FromArgb(31, 111, 235);     // #1f6feb
        public static readonly Color AccentHover = Color.FromArgb(56, 139, 253);// #388bfd
        public static readonly Color AccentText = Color.FromArgb(88, 166, 255); // #58a6ff
        public static readonly Color Green = Color.FromArgb(63, 185, 80);       // #3fb950
        public static readonly Color GreenBg = Color.FromArgb(23, 52, 33);
        public static readonly Color Amber = Color.FromArgb(210, 153, 34);      // #d29922
        public static readonly Color AmberBg = Color.FromArgb(56, 44, 18);
        public static readonly Color Red = Color.FromArgb(248, 81, 73);         // #f85149
        public static readonly Color RedBg = Color.FromArgb(61, 27, 29);
        public static readonly Color SecondaryBtn = Color.FromArgb(33, 38, 45); // #21262d
        public static readonly Color SecondaryBtnHover = Color.FromArgb(48, 54, 61);
    }

    internal class RoundedCardPanel : Panel
    {
        public int CornerRadius { get; set; }
        public Color BorderColor { get; set; }
        public Color FillColor { get; set; }

        public RoundedCardPanel()
        {
            CornerRadius = 12;
            BorderColor = Theme.CardBorder;
            FillColor = Theme.Card;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = CreateRoundedPath(rect, CornerRadius))
            using (SolidBrush brush = new SolidBrush(FillColor))
            using (Pen pen = new Pen(BorderColor, 1f))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
        }

        internal static GraphicsPath CreateRoundedPath(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal class RoundedButton : Button
    {
        public int CornerRadius { get; set; }
        public Color NormalColor { get; set; }
        public Color HoverColor { get; set; }
        public Color DisabledColor { get; set; }
        public Color BorderColor { get; set; }

        private bool _hovering;

        public RoundedButton()
        {
            CornerRadius = 8;
            NormalColor = Theme.Accent;
            HoverColor = Theme.AccentHover;
            DisabledColor = Color.FromArgb(33, 44, 61);
            BorderColor = Color.Transparent;

            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            ForeColor = Color.White;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovering = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovering = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color parentBg = Parent != null ? Parent.BackColor : Theme.Card;
            using (SolidBrush clear = new SolidBrush(parentBg))
                g.FillRectangle(clear, ClientRectangle);

            Color fill = !Enabled ? DisabledColor : (_hovering ? HoverColor : NormalColor);
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = RoundedCardPanel.CreateRoundedPath(rect, CornerRadius))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (BorderColor != Color.Transparent)
                {
                    using (Pen pen = new Pen(BorderColor, 1f))
                        g.DrawPath(pen, path);
                }
            }

            Color textCol = Enabled ? ForeColor : Theme.Muted;
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                ClientRectangle,
                textCol,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    internal class DarkTextBoxWrapper : Panel
    {
        public TextBox InnerBox { get; private set; }
        private bool _focused;

        public DarkTextBoxWrapper(bool isPassword)
        {
            BackColor = Theme.InputBg;
            Padding = new Padding(10, 7, 10, 7);
            Height = 36;
            DoubleBuffered = true;
            ResizeRedraw = true;

            InnerBox = new TextBox();
            InnerBox.BorderStyle = BorderStyle.None;
            InnerBox.BackColor = Theme.InputBg;
            InnerBox.ForeColor = Theme.Text;
            InnerBox.Font = new Font("Segoe UI", 10F);
            InnerBox.Dock = DockStyle.Fill;
            InnerBox.UseSystemPasswordChar = isPassword;

            InnerBox.GotFocus += delegate { _focused = true; Invalidate(); };
            InnerBox.LostFocus += delegate { _focused = false; Invalidate(); };

            Controls.Add(InnerBox);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color border = _focused ? Theme.AccentText : Theme.Border;
            using (GraphicsPath path = RoundedCardPanel.CreateRoundedPath(rect, 7))
            using (SolidBrush bg = new SolidBrush(Theme.InputBg))
            using (Pen pen = new Pen(border, _focused ? 1.5f : 1f))
            {
                e.Graphics.FillPath(bg, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    internal class StatusPill : Label
    {
        public Color PillBackColor { get; set; }

        public StatusPill()
        {
            AutoSize = false;
            TextAlign = ContentAlignment.MiddleCenter;
            Font = new Font("Segoe UI Semibold", 8.5F);
            PillBackColor = Theme.GreenBg;
            ForeColor = Theme.Green;
            BackColor = Theme.Bg;
            Size = new Size(116, 26);
            DoubleBuffered = true;
        }

        public void SetState(string text, Color fg, Color bg)
        {
            Text = text;
            ForeColor = fg;
            PillBackColor = bg;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush clear = new SolidBrush(Theme.Bg))
                e.Graphics.FillRectangle(clear, ClientRectangle);

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = RoundedCardPanel.CreateRoundedPath(rect, 12))
            using (SolidBrush fill = new SolidBrush(PillBackColor))
            {
                e.Graphics.FillPath(fill, path);
            }

            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                ClientRectangle,
                ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>Liten dialog för tvåfaktorskoden (TOTP eller reservkod) vid inloggning.</summary>
    internal static class MfaPrompt
    {
        public static string Show(IWin32Window owner)
        {
            using (var form = new Form())
            {
                form.Text = "Tvåfaktorskod";
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterParent;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ShowInTaskbar = false;
                form.ClientSize = new Size(340, 150);
                form.BackColor = Theme.Card;
                form.ForeColor = Theme.Text;
                form.Font = new Font("Segoe UI", 10F);

                var label = new Label
                {
                    Text = "Ange koden från din autentiseringsapp\n(eller en reservkod) för app.roburformaai.app:",
                    Location = new Point(16, 14),
                    Size = new Size(310, 44),
                    ForeColor = Theme.Text,
                };
                var box = new TextBox
                {
                    Location = new Point(16, 64),
                    Size = new Size(308, 26),
                    BackColor = Theme.InputBg,
                    ForeColor = Theme.Text,
                    BorderStyle = BorderStyle.FixedSingle,
                };
                var ok = new Button { Text = "Logga in", DialogResult = DialogResult.OK, Location = new Point(148, 106), Size = new Size(84, 30) };
                var cancel = new Button { Text = "Avbryt", DialogResult = DialogResult.Cancel, Location = new Point(240, 106), Size = new Size(84, 30) };
                foreach (var b in new[] { ok, cancel })
                {
                    b.FlatStyle = FlatStyle.Flat;
                    b.BackColor = b == ok ? Theme.Accent : Theme.SecondaryBtn;
                    b.ForeColor = Color.White;
                    b.FlatAppearance.BorderColor = Theme.Border;
                }
                form.Controls.AddRange(new Control[] { label, box, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;

                return form.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
            }
        }
    }

    /// <summary>Dialog där användaren väljer vilken av de hittade HAALE-ringarna som ska synkas.</summary>
    internal static class RingPicker
    {
        public static RingCandidate Show(IWin32Window owner, List<RingCandidate> rings, string currentAddress)
        {
            using (var form = new Form())
            {
                form.Text = "Välj ring";
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterParent;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ShowInTaskbar = false;
                form.ClientSize = new Size(400, 270);
                form.BackColor = Theme.Card;
                form.ForeColor = Theme.Text;
                form.Font = new Font("Segoe UI", 10F);

                var label = new Label
                {
                    Text = "Hittade " + rings.Count + " HAALE-ring(ar). Välj den du vill synka:",
                    Location = new Point(16, 14),
                    Size = new Size(368, 22),
                    ForeColor = Theme.Text,
                };
                var list = new ListBox
                {
                    Location = new Point(16, 42),
                    Size = new Size(368, 170),
                    BackColor = Theme.InputBg,
                    ForeColor = Theme.Text,
                    BorderStyle = BorderStyle.FixedSingle,
                    IntegralHeight = false,
                };
                int selected = 0;
                for (int i = 0; i < rings.Count; i++)
                {
                    bool isCurrent = string.Equals(rings[i].Address, currentAddress, StringComparison.OrdinalIgnoreCase);
                    list.Items.Add(HaaleRingScan.DisplayText(rings[i]) + (isCurrent ? "  ✓ nuvarande" : ""));
                    if (isCurrent) selected = i;
                }
                list.SelectedIndex = selected;

                var ok = new Button { Text = "Välj", DialogResult = DialogResult.OK, Location = new Point(208, 226), Size = new Size(84, 30) };
                var cancel = new Button { Text = "Avbryt", DialogResult = DialogResult.Cancel, Location = new Point(300, 226), Size = new Size(84, 30) };
                foreach (var b in new[] { ok, cancel })
                {
                    b.FlatStyle = FlatStyle.Flat;
                    b.BackColor = b == ok ? Theme.Accent : Theme.SecondaryBtn;
                    b.ForeColor = Color.White;
                    b.FlatAppearance.BorderColor = Theme.Border;
                }
                list.DoubleClick += delegate { if (list.SelectedIndex >= 0) { form.DialogResult = DialogResult.OK; form.Close(); } };

                form.Controls.AddRange(new Control[] { label, list, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;

                if (form.ShowDialog(owner) != DialogResult.OK || list.SelectedIndex < 0) return null;
                return rings[list.SelectedIndex];
            }
        }
    }

    public class MainForm : Form
    {
        private readonly string _baseDir;
        private readonly RoburFormaClient _client;

        private StatusPill _statusPill;
        private DarkTextBoxWrapper _emailBox;
        private DarkTextBoxWrapper _passwordBox;
        private RoundedButton _togglePwdBtn;
        private CheckBox _rememberCheck;
        private Label _savedHintLabel;
        private RoundedButton _saveCredsBtn;
        private RoundedButton _clearCredsBtn;

        private Label _ringInfoLabel;
        private Label _lastSyncLabel;
        private RoundedButton _syncButton;
        private RoundedButton _scanButton;
        private ProgressBar _progressBar;
        private RichTextBox _logBox;

        private bool _isBusy;
        private bool _passwordVisible;

        public MainForm()
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _client = new RoburFormaClient();

            Text = "HAALE II Sync — Robur Forma AI";
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5F);
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(540, 680);
            ClientSize = new Size(580, 740);
            AutoScaleMode = AutoScaleMode.Dpi;
            DoubleBuffered = true;

            BuildLayout();
            LoadSavedCredentials();
            RefreshRingSummary();

            LogLine("Redo. Ange din inloggning till app.roburformaai.app och klicka på Synka nu.");
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.EnableDarkTitleBar(Handle);
        }

        private void BuildLayout()
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(20, 14, 20, 16);
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.BackColor = Theme.Bg;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // Header
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // Login card
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // Sync card
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));  // Log card

            root.Controls.Add(BuildHeader(), 0, 0);
            root.Controls.Add(BuildLoginCard(), 0, 1);
            root.Controls.Add(BuildSyncCard(), 0, 2);
            root.Controls.Add(BuildLogCard(), 0, 3);

            Controls.Add(root);
        }

        private Control BuildHeader()
        {
            var header = new TableLayoutPanel();
            header.Dock = DockStyle.Top;
            header.AutoSize = true;
            header.ColumnCount = 2;
            header.RowCount = 1;
            header.Margin = new Padding(0, 0, 0, 10);
            header.BackColor = Theme.Bg;
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var left = new TableLayoutPanel();
            left.AutoSize = true;
            left.Dock = DockStyle.Fill;
            left.ColumnCount = 1;
            left.BackColor = Theme.Bg;
            left.Margin = new Padding(0);

            var title = new Label();
            title.Text = "HAALE II Sync";
            title.Font = new Font("Segoe UI Semibold", 17F);
            title.ForeColor = Theme.Text;
            title.AutoSize = true;
            title.Margin = new Padding(0);

            var sub = new Label();
            sub.Text = "Koppling mot app.roburformaai.app";
            sub.Font = new Font("Segoe UI", 9.5F);
            sub.ForeColor = Theme.Muted;
            sub.AutoSize = true;
            sub.Margin = new Padding(2, 2, 0, 0);

            left.Controls.Add(title);
            left.Controls.Add(sub);

            _statusPill = new StatusPill();
            _statusPill.Anchor = AnchorStyles.Right;
            _statusPill.Margin = new Padding(12, 6, 0, 0);
            _statusPill.SetState("Redo", Theme.Green, Theme.GreenBg);

            header.Controls.Add(left, 0, 0);
            header.Controls.Add(_statusPill, 1, 0);
            return header;
        }

        private Control BuildLoginCard()
        {
            var card = new RoundedCardPanel();
            card.Dock = DockStyle.Top;
            card.AutoSize = true;
            card.Padding = new Padding(18, 13, 18, 13);
            card.Margin = new Padding(0, 0, 0, 10);

            var inner = new TableLayoutPanel();
            inner.Dock = DockStyle.Top;
            inner.AutoSize = true;
            inner.BackColor = Theme.Card;
            inner.ColumnCount = 1;
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            // Card header row
            var topRow = new TableLayoutPanel();
            topRow.Dock = DockStyle.Top;
            topRow.AutoSize = true;
            topRow.ColumnCount = 2;
            topRow.RowCount = 1;
            topRow.BackColor = Theme.Card;
            topRow.Margin = new Padding(0, 0, 0, 10);
            topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            topRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var cardTitle = new Label();
            cardTitle.Text = "Inloggning";
            cardTitle.Font = new Font("Segoe UI Semibold", 11F);
            cardTitle.ForeColor = Theme.Text;
            cardTitle.AutoSize = true;
            cardTitle.Anchor = AnchorStyles.Left;
            cardTitle.Margin = new Padding(0);

            var urlLabel = new Label();
            urlLabel.Text = "https://app.roburformaai.app";
            urlLabel.Font = new Font("Consolas", 8.5F);
            urlLabel.ForeColor = Theme.AccentText;
            urlLabel.AutoSize = true;
            urlLabel.Anchor = AnchorStyles.Right;
            urlLabel.Margin = new Padding(8, 3, 0, 0);

            topRow.Controls.Add(cardTitle, 0, 0);
            topRow.Controls.Add(urlLabel, 1, 0);
            inner.Controls.Add(topRow);

            // Email label & input
            var emailLbl = MakeFieldLabel("E-post / Användarnamn");
            inner.Controls.Add(emailLbl);

            _emailBox = new DarkTextBoxWrapper(false);
            _emailBox.Dock = DockStyle.Top;
            _emailBox.Margin = new Padding(0, 0, 0, 10);
            _emailBox.InnerBox.KeyDown += Input_KeyDown;
            inner.Controls.Add(_emailBox);

            // Password label & input row
            var pwdLbl = MakeFieldLabel("Lösenord");
            inner.Controls.Add(pwdLbl);

            var pwdRow = new TableLayoutPanel();
            pwdRow.Dock = DockStyle.Top;
            pwdRow.Height = 38;
            pwdRow.BackColor = Theme.Card;
            pwdRow.ColumnCount = 2;
            pwdRow.RowCount = 1;
            pwdRow.Margin = new Padding(0, 0, 0, 10);
            pwdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            pwdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76F));

            _passwordBox = new DarkTextBoxWrapper(true);
            _passwordBox.Dock = DockStyle.Fill;
            _passwordBox.Margin = new Padding(0, 0, 8, 0);
            _passwordBox.InnerBox.KeyDown += Input_KeyDown;

            _togglePwdBtn = new RoundedButton();
            _togglePwdBtn.Text = "Visa";
            _togglePwdBtn.Font = new Font("Segoe UI", 8.5F);
            _togglePwdBtn.Dock = DockStyle.Fill;
            _togglePwdBtn.Margin = new Padding(0);
            _togglePwdBtn.NormalColor = Theme.SecondaryBtn;
            _togglePwdBtn.HoverColor = Theme.SecondaryBtnHover;
            _togglePwdBtn.BorderColor = Theme.Border;
            _togglePwdBtn.ForeColor = Theme.Text;
            _togglePwdBtn.Click += TogglePassword_Click;

            pwdRow.Controls.Add(_passwordBox, 0, 0);
            pwdRow.Controls.Add(_togglePwdBtn, 1, 0);
            inner.Controls.Add(pwdRow);

            // Bottom row: remember checkbox + save/clear buttons
            var actionsRow = new TableLayoutPanel();
            actionsRow.Dock = DockStyle.Top;
            actionsRow.Height = 32;
            actionsRow.BackColor = Theme.Card;
            actionsRow.ColumnCount = 3;
            actionsRow.RowCount = 1;
            actionsRow.Margin = new Padding(0, 2, 0, 0);
            actionsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            actionsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86F));
            actionsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76F));

            _rememberCheck = new CheckBox();
            _rememberCheck.Text = "Kom ihåg inloggning (krypterat)";
            _rememberCheck.Checked = true;
            _rememberCheck.ForeColor = Theme.Muted;
            _rememberCheck.BackColor = Theme.Card;
            _rememberCheck.Font = new Font("Segoe UI", 8.8F);
            _rememberCheck.AutoSize = true;
            _rememberCheck.Anchor = AnchorStyles.Left;
            _rememberCheck.Margin = new Padding(0, 4, 0, 0);

            _saveCredsBtn = new RoundedButton();
            _saveCredsBtn.Text = "Spara";
            _saveCredsBtn.Font = new Font("Segoe UI", 8.5F);
            _saveCredsBtn.Dock = DockStyle.Fill;
            _saveCredsBtn.Margin = new Padding(0, 1, 6, 1);
            _saveCredsBtn.NormalColor = Theme.SecondaryBtn;
            _saveCredsBtn.HoverColor = Theme.SecondaryBtnHover;
            _saveCredsBtn.BorderColor = Theme.Border;
            _saveCredsBtn.ForeColor = Theme.Text;
            _saveCredsBtn.Click += SaveCredentials_Click;

            _clearCredsBtn = new RoundedButton();
            _clearCredsBtn.Text = "Rensa";
            _clearCredsBtn.Font = new Font("Segoe UI", 8.5F);
            _clearCredsBtn.Dock = DockStyle.Fill;
            _clearCredsBtn.Margin = new Padding(0, 1, 0, 1);
            _clearCredsBtn.NormalColor = Theme.SecondaryBtn;
            _clearCredsBtn.HoverColor = Theme.SecondaryBtnHover;
            _clearCredsBtn.BorderColor = Theme.Border;
            _clearCredsBtn.ForeColor = Theme.Muted;
            _clearCredsBtn.Click += ClearCredentials_Click;

            actionsRow.Controls.Add(_rememberCheck, 0, 0);
            actionsRow.Controls.Add(_saveCredsBtn, 1, 0);
            actionsRow.Controls.Add(_clearCredsBtn, 2, 0);
            inner.Controls.Add(actionsRow);

            _savedHintLabel = new Label();
            _savedHintLabel.Text = "";
            _savedHintLabel.Font = new Font("Segoe UI", 8.2F);
            _savedHintLabel.ForeColor = Theme.Muted;
            _savedHintLabel.BackColor = Theme.Card;
            _savedHintLabel.AutoSize = true;
            _savedHintLabel.Margin = new Padding(0, 6, 0, 0);
            inner.Controls.Add(_savedHintLabel);

            card.Controls.Add(inner);
            return card;
        }

        private Control BuildSyncCard()
        {
            var card = new RoundedCardPanel();
            card.Dock = DockStyle.Top;
            card.AutoSize = true;
            card.Padding = new Padding(18, 13, 18, 13);
            card.Margin = new Padding(0, 0, 0, 10);

            var inner = new TableLayoutPanel();
            inner.Dock = DockStyle.Top;
            inner.AutoSize = true;
            inner.BackColor = Theme.Card;
            inner.ColumnCount = 1;
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            var title = new Label();
            title.Text = "Synkronisering";
            title.Font = new Font("Segoe UI Semibold", 11F);
            title.ForeColor = Theme.Text;
            title.BackColor = Theme.Card;
            title.AutoSize = true;
            title.Margin = new Padding(0, 0, 0, 6);
            inner.Controls.Add(title);

            _ringInfoLabel = new Label();
            _ringInfoLabel.Text = "Ring: Ej synkad ännu";
            _ringInfoLabel.Font = new Font("Segoe UI", 9F);
            _ringInfoLabel.ForeColor = Theme.Muted;
            _ringInfoLabel.BackColor = Theme.Card;
            _ringInfoLabel.AutoSize = true;
            _ringInfoLabel.Margin = new Padding(0, 0, 0, 2);
            inner.Controls.Add(_ringInfoLabel);

            _lastSyncLabel = new Label();
            _lastSyncLabel.Text = "Senast synkad: –";
            _lastSyncLabel.Font = new Font("Segoe UI", 8.5F);
            _lastSyncLabel.ForeColor = Theme.Muted;
            _lastSyncLabel.BackColor = Theme.Card;
            _lastSyncLabel.AutoSize = true;
            _lastSyncLabel.Margin = new Padding(0, 0, 0, 12);
            inner.Controls.Add(_lastSyncLabel);

            _syncButton = new RoundedButton();
            _syncButton.Text = "Synka nu";
            _syncButton.Font = new Font("Segoe UI Semibold", 11F);
            _syncButton.Dock = DockStyle.Top;
            _syncButton.Height = 44;
            _syncButton.CornerRadius = 9;
            _syncButton.NormalColor = Theme.Accent;
            _syncButton.HoverColor = Theme.AccentHover;
            _syncButton.ForeColor = Color.White;
            _syncButton.Margin = new Padding(0, 0, 0, 10);
            _syncButton.Click += SyncButton_Click;
            inner.Controls.Add(_syncButton);

            _progressBar = new ProgressBar();
            _progressBar.Dock = DockStyle.Top;
            _progressBar.Height = 6;
            _progressBar.Style = ProgressBarStyle.Marquee;
            _progressBar.MarqueeAnimationSpeed = 25;
            _progressBar.Visible = false;
            _progressBar.Margin = new Padding(0, 0, 0, 10);
            inner.Controls.Add(_progressBar);

            _scanButton = new RoundedButton();
            _scanButton.Text = "Sök ring (BLE)";
            _scanButton.Font = new Font("Segoe UI", 9F);
            _scanButton.Dock = DockStyle.Top;
            _scanButton.Height = 34;
            _scanButton.Margin = new Padding(0);
            _scanButton.NormalColor = Theme.SecondaryBtn;
            _scanButton.HoverColor = Theme.SecondaryBtnHover;
            _scanButton.BorderColor = Theme.Border;
            _scanButton.ForeColor = Theme.Text;
            _scanButton.Click += ScanButton_Click;
            inner.Controls.Add(_scanButton);

            card.Controls.Add(inner);
            return card;
        }

        private Control BuildLogCard()
        {
            var card = new RoundedCardPanel();
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(16, 12, 16, 14);
            card.Margin = new Padding(0);

            var header = new TableLayoutPanel();
            header.Dock = DockStyle.Top;
            header.AutoSize = true;
            header.ColumnCount = 2;
            header.RowCount = 1;
            header.BackColor = Theme.Card;
            header.Margin = new Padding(0, 0, 0, 6);
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var title = new Label();
            title.Text = "Aktivitetslogg";
            title.Font = new Font("Segoe UI Semibold", 9.5F);
            title.ForeColor = Theme.Muted;
            title.AutoSize = true;
            title.Anchor = AnchorStyles.Left;
            title.Margin = new Padding(0, 0, 0, 6);

            var clearLink = new LinkLabel();
            clearLink.Text = "Rensa logg";
            clearLink.Font = new Font("Segoe UI", 8.5F);
            clearLink.LinkColor = Theme.Muted;
            clearLink.ActiveLinkColor = Theme.AccentText;
            clearLink.LinkBehavior = LinkBehavior.HoverUnderline;
            clearLink.AutoSize = true;
            clearLink.Anchor = AnchorStyles.Right;
            clearLink.Margin = new Padding(8, 1, 0, 6);
            clearLink.Click += delegate { _logBox.Clear(); };

            header.Controls.Add(title, 0, 0);
            header.Controls.Add(clearLink, 1, 0);

            _logBox = new RichTextBox();
            _logBox.Dock = DockStyle.Fill;
            _logBox.ReadOnly = true;
            _logBox.BorderStyle = BorderStyle.None;
            _logBox.BackColor = Theme.InputBg;
            _logBox.ForeColor = Theme.Text;
            _logBox.Font = new Font("Consolas", 8.8F);
            _logBox.WordWrap = true;
            _logBox.DetectUrls = false;

            var logHolder = new Panel();
            logHolder.Dock = DockStyle.Fill;
            logHolder.BackColor = Theme.InputBg;
            logHolder.Padding = new Padding(8, 6, 8, 6);
            logHolder.Controls.Add(_logBox);

            card.Controls.Add(logHolder);
            card.Controls.Add(header);
            return card;
        }

        private Label MakeFieldLabel(string text)
        {
            var lbl = new Label();
            lbl.Text = text;
            lbl.Font = new Font("Segoe UI", 8.8F);
            lbl.ForeColor = Theme.Muted;
            lbl.BackColor = Theme.Card;
            lbl.AutoSize = true;
            lbl.Margin = new Padding(0, 0, 0, 4);
            return lbl;
        }

        private void Input_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !_isBusy)
            {
                e.SuppressKeyPress = true;
                SyncButton_Click(sender, EventArgs.Empty);
            }
        }

        private void TogglePassword_Click(object sender, EventArgs e)
        {
            _passwordVisible = !_passwordVisible;
            _passwordBox.InnerBox.UseSystemPasswordChar = !_passwordVisible;
            _togglePwdBtn.Text = _passwordVisible ? "Dölj" : "Visa";
        }

        private void LoadSavedCredentials()
        {
            bool hasFile = File.Exists(CredentialStore.GetStorePath(_baseDir));
            var creds = CredentialStore.Load(_baseDir);
            _emailBox.InnerBox.Text = creds.Email ?? "";
            _passwordBox.InnerBox.Text = creds.Password ?? "";
            _rememberCheck.Checked = creds.RememberMe;

            if (hasFile && !string.IsNullOrEmpty(creds.Email))
            {
                _savedHintLabel.Text = "Sparad inloggning inläst (krypterad för din Windows-användare).";
                _savedHintLabel.ForeColor = Theme.Green;
            }
            else
            {
                _savedHintLabel.Text = "Uppgifterna sparas krypterat lokalt med Windows DPAPI.";
                _savedHintLabel.ForeColor = Theme.Muted;
            }
        }

        private RoburFormaCredentials ReadCredentialsFromForm()
        {
            return new RoburFormaCredentials
            {
                BaseUrl = RoburFormaClient.DefaultBaseUrl,
                Email = _emailBox.InnerBox.Text.Trim(),
                Password = _passwordBox.InnerBox.Text,
                RememberMe = _rememberCheck.Checked
            };
        }

        private void SaveCredentials_Click(object sender, EventArgs e)
        {
            var creds = ReadCredentialsFromForm();
            if (string.IsNullOrEmpty(creds.Email))
            {
                _savedHintLabel.Text = "Ange e-post/användarnamn innan du sparar.";
                _savedHintLabel.ForeColor = Theme.Amber;
                _emailBox.InnerBox.Focus();
                return;
            }

            try
            {
                CredentialStore.Save(_baseDir, creds);
                _savedHintLabel.Text = "Inloggning sparad krypterat lokalt.";
                _savedHintLabel.ForeColor = Theme.Green;
                LogLine("Sparade inloggningsuppgifter lokalt för " + creds.Email + ".");
            }
            catch (Exception ex)
            {
                _savedHintLabel.Text = "Kunde inte spara: " + ex.Message;
                _savedHintLabel.ForeColor = Theme.Red;
            }
        }

        private void ClearCredentials_Click(object sender, EventArgs e)
        {
            CredentialStore.Delete(_baseDir);
            _emailBox.InnerBox.Text = "";
            _passwordBox.InnerBox.Text = "";
            _savedHintLabel.Text = "Sparad inloggning rensad.";
            _savedHintLabel.ForeColor = Theme.Muted;
            LogLine("Rensade sparade inloggningsuppgifter.");
        }

        private void RefreshRingSummary()
        {
            try
            {
                string mac = null;
                string addrPath = Path.Combine(_baseDir, "ring_address.txt");
                if (File.Exists(addrPath))
                    mac = File.ReadAllText(addrPath).Trim();

                string dbPath = Path.Combine(_baseDir, "data", "haale_data.json");
                if (File.Exists(dbPath))
                {
                    var ser = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 };
                    var data = ser.DeserializeObject(File.ReadAllText(dbPath, Encoding.UTF8)) as Dictionary<string, object>;
                    if (data != null)
                    {
                        string name = "HAALE II";
                        if (data.ContainsKey("Device") && data["Device"] is Dictionary<string, object>)
                        {
                            var dev = (Dictionary<string, object>)data["Device"];
                            if (dev.ContainsKey("Name") && dev["Name"] != null) name = dev["Name"].ToString();
                            if (dev.ContainsKey("MacAddress") && dev["MacAddress"] != null) mac = dev["MacAddress"].ToString();
                        }

                        string batText = "";
                        if (data.ContainsKey("Battery") && data["Battery"] is Dictionary<string, object>)
                        {
                            var bat = (Dictionary<string, object>)data["Battery"];
                            if (bat.ContainsKey("Percent") && bat["Percent"] != null)
                            {
                                bool chg = bat.ContainsKey("Charging") && bat["Charging"] is bool && (bool)bat["Charging"];
                                batText = "  •  Batteri: " + bat["Percent"] + "%" + (chg ? " (laddar)" : "");
                            }
                        }

                        string lastSynced = data.ContainsKey("LastSyncedAt") && data["LastSyncedAt"] != null
                            ? data["LastSyncedAt"].ToString()
                            : "–";

                        _ringInfoLabel.Text = "Ring: " + name + (string.IsNullOrEmpty(mac) ? "" : " (" + mac + ")") + batText;
                        _lastSyncLabel.Text = "Senast synkad lokalt: " + lastSynced;
                        return;
                    }
                }

                if (!string.IsNullOrEmpty(mac))
                    _ringInfoLabel.Text = "Ring: HAALE II (" + mac + ")";
                else
                    _ringInfoLabel.Text = "Ring: Söker automatiskt vid synk";
                _lastSyncLabel.Text = "Senast synkad lokalt: –";
            }
            catch
            {
                _ringInfoLabel.Text = "Ring: Redo för synk";
            }
        }

        private void SetBusy(bool busy, string statusText, Color fg, Color bg)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(delegate { SetBusy(busy, statusText, fg, bg); }));
                return;
            }

            _isBusy = busy;
            _syncButton.Enabled = !busy;
            _syncButton.Text = busy ? "Synkroniserar..." : "Synka nu";
            _scanButton.Enabled = !busy;
            _saveCredsBtn.Enabled = !busy;
            _clearCredsBtn.Enabled = !busy;
            _emailBox.InnerBox.Enabled = !busy;
            _passwordBox.InnerBox.Enabled = !busy;
            _progressBar.Visible = busy;
            _statusPill.SetState(statusText, fg, bg);
        }

        private void LogLine(string message)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(delegate { LogLine(message); }));
                return;
            }

            string stamp = DateTime.Now.ToString("HH:mm:ss");
            _logBox.AppendText("[" + stamp + "] " + message + Environment.NewLine);
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.ScrollToCaret();
        }

        private void SyncButton_Click(object sender, EventArgs e)
        {
            if (_isBusy) return;

            var creds = ReadCredentialsFromForm();
            if (string.IsNullOrEmpty(creds.Email) || string.IsNullOrEmpty(creds.Password))
            {
                MessageBox.Show(
                    this,
                    "Fyll i både e-post/användarnamn och lösenord för app.roburformaai.app innan du synkar.",
                    "Inloggning saknas",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                if (string.IsNullOrEmpty(creds.Email))
                    _emailBox.InnerBox.Focus();
                else
                    _passwordBox.InnerBox.Focus();
                return;
            }

            if (creds.RememberMe)
            {
                try
                {
                    CredentialStore.Save(_baseDir, creds);
                    _savedHintLabel.Text = "Inloggning sparad krypterat lokalt.";
                    _savedHintLabel.ForeColor = Theme.Green;
                }
                catch { }
            }
            else
            {
                CredentialStore.Delete(_baseDir);
            }

            SetBusy(true, "Synkar...", Theme.Amber, Theme.AmberBg);
            LogLine("--- Startar synkronisering ---");

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    // Steg 1: Lokal BLE-synk från HAALE II-ringen via HaaleSync.exe
                    string cliPath = Path.Combine(_baseDir, "HaaleSync.exe");
                    bool localOk = false;

                    if (File.Exists(cliPath))
                    {
                        LogLine("Steg 1/2: Läser in data från HAALE II-ring via BLE...");
                        int exitCode = RunCliCommand(cliPath, "sync");
                        localOk = exitCode == 0;
                        if (localOk)
                            LogLine("Lokal ringsynk klar.");
                        else
                            LogLine("Lokal ringsynk avslutades med kod " + exitCode + " (kontrollera att ringen är inom räckvidd).");
                    }
                    else
                    {
                        LogLine("Hittade inte HaaleSync.exe i " + _baseDir + " — hoppar över lokal BLE-synk.");
                    }

                    BeginInvoke(new Action(RefreshRingSummary));

                    // Steg 2: Inloggning och uppladdning av dygnsvärden till app.roburformaai.app
                    LogLine("Steg 2/2: Molnsynk mot app.roburformaai.app...");
                    string dataJson = Path.Combine(_baseDir, "data", "haale_data.json");
                    var cloudRes = _client.SyncToCloud(creds, dataJson, LogLine, AskMfaCode);
                    LogLine(cloudRes.Message);

                    if (localOk && cloudRes.Success)
                        SetBusy(false, "Synk klar", Theme.Green, Theme.GreenBg);
                    else if (cloudRes.Success)
                        SetBusy(false, "Ring ej nådd", Theme.Amber, Theme.AmberBg);
                    else
                        SetBusy(false, "Synkfel", Theme.Red, Theme.RedBg);
                }
                catch (Exception ex)
                {
                    LogLine("Fel under synkronisering: " + ex.Message);
                    SetBusy(false, "Fel", Theme.Red, Theme.RedBg);
                }
            });
        }

        /// <summary>Frågar efter tvåfaktorskoden på UI-tråden (anropas från synktråden).</summary>
        private string AskMfaCode()
        {
            if (InvokeRequired)
                return (string)Invoke(new Func<string>(AskMfaCode));
            return MfaPrompt.Show(this);
        }

        private void ScanButton_Click(object sender, EventArgs e)
        {
            if (_isBusy) return;

            string cliPath = Path.Combine(_baseDir, "HaaleSync.exe");
            if (!File.Exists(cliPath))
            {
                LogLine("Hittade inte HaaleSync.exe i " + _baseDir);
                return;
            }

            SetBusy(true, "Skannar...", Theme.AccentText, Theme.SecondaryBtn);
            LogLine("--- Söker efter HAALE-ringar via BLE ---");

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var rings = new List<RingCandidate>();
                    int exitCode = RunCliCommand(cliPath, "scan --rings", delegate(string line)
                    {
                        var ring = HaaleRingScan.TryParseRingLine(line);
                        if (ring == null) return false;
                        rings.Add(ring);
                        LogLine("  " + HaaleRingScan.DisplayText(ring));
                        return true;
                    });

                    if (exitCode != 0)
                    {
                        SetBusy(false, "Skannfel", Theme.Red, Theme.RedBg);
                        return;
                    }

                    SetBusy(false, "Redo", Theme.Green, Theme.GreenBg);
                    BeginInvoke(new Action(delegate { ChooseRing(rings); }));
                }
                catch (Exception ex)
                {
                    LogLine("Skanningsfel: " + ex.Message);
                    SetBusy(false, "Fel", Theme.Red, Theme.RedBg);
                }
            });
        }

        /// <summary>Visar hittade ringar och sparar den valda som ringen att synka.</summary>
        private void ChooseRing(List<RingCandidate> rings)
        {
            if (rings.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "Hittade ingen HAALE-ring. Kontrollera att ringen är laddad, i närheten och inte ansluten till mobilen.",
                    "Ingen ring hittades",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            string current = null;
            string cfgPath = Path.Combine(_baseDir, "ring_address.txt");
            try { if (File.Exists(cfgPath)) current = File.ReadAllText(cfgPath).Trim(); } catch { }

            var chosen = RingPicker.Show(this, rings, current);
            if (chosen == null) return;

            try
            {
                File.WriteAllText(cfgPath, chosen.Address);
                _ringInfoLabel.Text = "Ring: " + chosen.Name + " (" + chosen.Address + ")  •  vald, synkas med Synka nu";
                LogLine("Vald ring: " + HaaleRingScan.DisplayText(chosen));
            }
            catch (Exception ex)
            {
                LogLine("Kunde inte spara vald ring: " + ex.Message);
            }
        }

        private int RunCliCommand(string exePath, string arguments)
        {
            return RunCliCommand(exePath, arguments, null);
        }

        /// <summary>Kör HaaleSync.exe; rader som <paramref name="lineHandler"/> tar hand om loggas inte rått.</summary>
        private int RunCliCommand(string exePath, string arguments, Func<string, bool> lineHandler)
        {
            var psi = new ProcessStartInfo();
            psi.FileName = exePath;
            psi.Arguments = arguments;
            psi.WorkingDirectory = _baseDir;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;

            using (var proc = new Process())
            {
                proc.StartInfo = psi;
                proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs ev)
                {
                    if (string.IsNullOrWhiteSpace(ev.Data)) return;
                    if (lineHandler != null && lineHandler(ev.Data)) return;
                    LogLine("  " + ev.Data);
                };
                proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs ev)
                {
                    if (!string.IsNullOrWhiteSpace(ev.Data))
                        LogLine("  [FEL] " + ev.Data);
                };

                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                proc.WaitForExit();
                return proc.ExitCode;
            }
        }

        [STAThread]
        public static void Main()
        {
            NativeMethods.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
