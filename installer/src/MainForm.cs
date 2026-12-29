using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HanhuaInstaller
{
    /// <summary>Thin animated accent bar used as the progress indicator.</summary>
    internal sealed class ActivityBar : Control
    {
        private readonly Timer _timer = new Timer();
        private int _offset;
        private bool _active;

        public ActivityBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 6;
            _timer.Interval = 28;
            _timer.Tick += delegate
            {
                if (!_active) return;
                _offset += 7;
                int span = Math.Max(1, Width) + 120;
                if (_offset > span) _offset = -120;
                Invalidate();
            };
        }

        public void StartBar()
        {
            _active = true;
            _offset = -120;
            Visible = true;
            _timer.Start();
            Invalidate();
        }

        public void StopBar()
        {
            _active = false;
            _timer.Stop();
            Visible = false;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Parent != null ? Parent.BackColor : Theme.PageBg)) e.Graphics.FillRectangle(b, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int y = (Height - 3) / 2;
            RectangleF trackRect = new RectangleF(0f, y, Width, 3f);
            using (GraphicsPath track = Theme.RoundedPath(trackRect, 1.5f))
            using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(228, 233, 240)))
            {
                g.FillPath(trackBrush, track);
                if (!_active) return;
                g.SetClip(track, CombineMode.Intersect);
                int bw = 120;
                using (LinearGradientBrush barBrush = new LinearGradientBrush(new Rectangle(_offset, y, bw, 3), Theme.Accent, Color.FromArgb(238, 112, 112), 0f))
                {
                    g.FillRectangle(barBrush, _offset, y, bw, 3);
                }
                g.ResetClip();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class MainForm : Form
    {
        private const int ContentW = 906;
        private const int ContentH = 510;

        private readonly EngineConfig _baseCfg;
        private readonly bool _selfCheck;
        private readonly string _selfCheckScreenshotDir;
        private readonly int _selfCheckHoldMs;

        private FlatTabControl _tabs;
        private TabPage _tabHome, _tabSplit, _tabAbout;
        private Panel _homeRoot, _splitRoot, _aboutRoot;

        private RoundedButton _btnInstall, _btnRestore, _btnOpen, _btnSplitApply, _btnSplitReload, _btnCopyAddress;
        private CheckBox _chkEnableSplit, _chkSplitEnabled;
        private Label _lblVersion, _lblState, _lblData, _lblSplit, _lblBaseline, _lblService, _lblRefreshTime;
        private Label _lblSplitState, _lblSplitCount, _lblSplitService;
        private Label _lblLogTitle, _lblSupportDisclaimer, _lblQrCaption, _lblFooter, _lblFooterRight, _lblSplitHint, _lblRepoUrl;
        private LinkLabel _lnkRefresh, _lnkManageApps, _lnkSplitRefresh, _lnkResetApps, _lnkCopyLog, _lnkRepo, _lnkDocs;
        private TextBox _txtLog, _txtSplitApps, _txtAddress;
        private ActivityBar _activity;
        private CardPanel _logCard, _homeStatusCard, _splitStatusCard, _aboutCard, _supportCard;
        private PictureBox _qrBox;

        private StatusInfo _status;
        private SplitStatusInfo _split;
        private bool _working;
        private bool _statusLoaded;
        private bool _fillingSplit;
        private bool _splitDirty;
        private bool _closingForSelfCheck;
        private bool _selfCheckPassed;
        private string _selfCheckError = "";

        public bool SelfCheckPassed { get { return _selfCheckPassed; } }

        public MainForm(EngineConfig baseCfg, bool selfCheck, string screenshotDir, int holdMs)
        {
            _baseCfg = baseCfg ?? new EngineConfig();
            _selfCheck = selfCheck;
            _selfCheckScreenshotDir = screenshotDir ?? "";
            _selfCheckHoldMs = holdMs;

            Text = AppInfo.ProductName + " v" + AppInfo.Version;
            Font = Theme.UiFont(9.5f);
            BackColor = Theme.PageBg;
            ForeColor = Theme.Text;
            ClientSize = new Size(980, 680);
            MinimumSize = new Size(996, 719);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            // Layout is pixel-exact and fonts are pixel-unit fonts (see Theme.UiFont), so the
            // window keeps the same 996 x 720 physical footprint on every display scaling.
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = ResourceStore.LoadIcon(ResourceStore.IconResource); } catch { }

            BuildUi();
            FormClosing += OnFormClosing;
            Shown += async delegate
            {
                ApplyPageLayout();
                await RefreshStatusAsync(false);
                if (_selfCheck) await RunSelfCheckAsync();
            };
        }

        // ------------------------------------------------------------------
        // UI construction
        // ------------------------------------------------------------------
        private static Label MakeLabel(string text, Font font, Color fore, int x, int y, int w, int h, Color back)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = fore;
            label.BackColor = back;
            label.Location = new Point(x, y);
            label.Size = new Size(w, h);
            label.AutoSize = false;
            label.UseMnemonic = false;
            label.Margin = new Padding(0);
            return label;
        }

        private static LinkLabel MakeLink(string text, Font font, Color fore, Color back, int x, int y, int w, int h, ContentAlignment align)
        {
            LinkLabel link = new LinkLabel();
            link.Text = text;
            link.Font = font;
            link.LinkColor = fore;
            link.ActiveLinkColor = Theme.AccentDark;
            link.VisitedLinkColor = fore;
            link.LinkBehavior = LinkBehavior.HoverUnderline;
            link.BackColor = back;
            link.Location = new Point(x, y);
            link.Size = new Size(w, h);
            link.AutoSize = false;
            link.TextAlign = align;
            link.TabStop = true;
            return link;
        }

        private void BuildUi()
        {
            Panel content = new Panel();
            content.Dock = DockStyle.Fill;
            content.BackColor = Theme.PageBg;
            content.Padding = new Padding(20, 10, 20, 12);

            _tabs = new FlatTabControl();
            _tabs.Dock = DockStyle.Fill;
            _tabs.Font = Theme.UiFont(10f, FontStyle.Bold);
            _tabs.BackColor = Theme.PageBg;
            _tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            _tabs.ItemSize = new Size(136, 36);
            _tabs.SizeMode = TabSizeMode.Fixed;
            _tabs.Padding = new Point(0, 0);
            _tabs.DrawItem += OnTabDraw;

            _tabHome = new TabPage("汉化");
            _tabSplit = new TabPage("智能分流");
            _tabAbout = new TabPage("关于与支持");
            TabPage[] pages = new TabPage[] { _tabHome, _tabSplit, _tabAbout };
            foreach (TabPage page in pages)
            {
                page.BackColor = Theme.PageBg;
                page.Padding = new Padding(14, 10, 14, 10);
                page.UseVisualStyleBackColor = false;
            }

            _homeRoot = BuildHomePage();
            _splitRoot = BuildSplitPage();
            _aboutRoot = BuildAboutPage();
            _tabHome.Controls.Add(_homeRoot);
            _tabSplit.Controls.Add(_splitRoot);
            _tabAbout.Controls.Add(_aboutRoot);
            _tabs.TabPages.Add(_tabHome);
            _tabs.TabPages.Add(_tabSplit);
            _tabs.TabPages.Add(_tabAbout);
            content.Controls.Add(_tabs);

            BannerPanel banner = new BannerPanel();
            Controls.Add(content);
            Controls.Add(banner);

            AppendLog("就绪。点击“一键安装中文版”开始；首次安装会自动备份原始文件到 ProgramData\\HanhuaEverything。");
        }

        private Panel BuildHomePage()
        {
            int W = ContentW;
            Panel root = new Panel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.PageBg;
            // Give the root its design-time base size BEFORE children use anchors, otherwise
            // bottom/right anchor distances would be computed against Panel's tiny default size.
            root.Size = new Size(ContentW, ContentH);

            CardPanel card = new CardPanel();
            card.Location = new Point(0, 0);
            card.Size = new Size(W, 178);
            _homeStatusCard = card;
            root.Controls.Add(card);

            card.Controls.Add(MakeLabel("当前状态", Theme.UiFont(11f, FontStyle.Bold), Theme.Text, 16, 10, 200, 24, Color.White));
            _lblRefreshTime = MakeLabel("上次刷新：--:--:--", Theme.UiFont(8.5f), Theme.Muted, W - 16 - 64 - 8 - 130, 15, 130, 18, Color.White);
            _lblRefreshTime.TextAlign = ContentAlignment.MiddleRight;
            _lblRefreshTime.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            card.Controls.Add(_lblRefreshTime);
            _lnkRefresh = MakeLink("刷新状态", Theme.UiFont(9f), Theme.Accent, Color.White, W - 16 - 64, 12, 64, 22, ContentAlignment.MiddleRight);
            _lnkRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lnkRefresh.Click += async delegate { if (_selfCheck || _working) return; await RefreshStatusAsync(true); };
            card.Controls.Add(_lnkRefresh);

            int col2 = W / 2 + 8;
            int leftW = col2 - 24;
            int rightW = W - col2 - 16;
            AddCell(card, 16, 42, "ExpressVPN 版本", leftW, out _lblVersion);
            AddCell(card, col2, 42, "汉化状态", rightW, out _lblState);
            AddCell(card, 16, 84, "中文地名（377 条）", leftW, out _lblData);
            AddCell(card, col2, 84, "智能分流", rightW, out _lblSplit);
            AddCell(card, 16, 126, "原始基线", leftW, out _lblBaseline);
            AddCell(card, col2, 126, "ExpressVPN 服务", rightW, out _lblService);

            _chkEnableSplit = new CheckBox();
            _chkEnableSplit.Text = "启用国内应用直连（智能分流）";
            _chkEnableSplit.Font = Theme.UiFont(10f, FontStyle.Bold);
            _chkEnableSplit.ForeColor = Theme.Text;
            _chkEnableSplit.BackColor = Theme.PageBg;
            _chkEnableSplit.AutoSize = true;
            _chkEnableSplit.Checked = true;
            _chkEnableSplit.Location = new Point(2, 186);
            _chkEnableSplit.UseVisualStyleBackColor = false;
            root.Controls.Add(_chkEnableSplit);

            _lnkManageApps = MakeLink("管理名单 →", Theme.UiFont(9f), Theme.Accent, Theme.PageBg, W - 16 - 96, 184, 100, 24, ContentAlignment.MiddleRight);
            _lnkManageApps.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lnkManageApps.Click += delegate { if (!_selfCheck && !_working) _tabs.SelectedIndex = 1; };
            root.Controls.Add(_lnkManageApps);

            root.Controls.Add(MakeLabel("为微信、QQ、钉钉、抖音、WPS 等 14 个常用国内应用添加直连规则；其他应用继续走 VPN。可在“智能分流”页调整名单。",
                Theme.UiFont(8.5f), Theme.Muted, 22, 213, W - 24, 18, Theme.PageBg));

            _btnInstall = new RoundedButton();
            _btnInstall.Kind = ButtonKind.Primary;
            _btnInstall.Text = "一键安装中文版";
            _btnInstall.Font = Theme.UiFont(11.5f, FontStyle.Bold);
            _btnInstall.Location = new Point(0, 242);
            _btnInstall.Size = new Size(252, 48);
            _btnInstall.Click += OnInstallClick;
            root.Controls.Add(_btnInstall);

            _btnRestore = new RoundedButton();
            _btnRestore.Kind = ButtonKind.Secondary;
            _btnRestore.Text = "还原原版";
            _btnRestore.Location = new Point(264, 242);
            _btnRestore.Size = new Size(130, 48);
            _btnRestore.Click += OnRestoreClick;
            root.Controls.Add(_btnRestore);

            _btnOpen = new RoundedButton();
            _btnOpen.Kind = ButtonKind.Secondary;
            _btnOpen.Text = "打开 ExpressVPN";
            _btnOpen.Location = new Point(406, 242);
            _btnOpen.Size = new Size(160, 48);
            _btnOpen.Click += delegate { if (_selfCheck || _working) return; OpenExpressVpn(); };
            root.Controls.Add(_btnOpen);

            root.Controls.Add(MakeLabel("安装前自动备份原始文件；安装与还原会重启 ExpressVPN 服务，当前 VPN 连接可能短暂中断。",
                Theme.UiFont(8.5f), Theme.Muted, 0, 298, W, 18, Theme.PageBg));

            _activity = new ActivityBar();
            _activity.Location = new Point(0, 322);
            _activity.Size = new Size(W, 6);
            _activity.Visible = false;
            root.Controls.Add(_activity);

            _logCard = new CardPanel();
            _logCard.Location = new Point(0, 336);
            _logCard.Size = new Size(W, 174);
            root.Controls.Add(_logCard);

            _lblLogTitle = MakeLabel("运行日志", Theme.UiFont(10f, FontStyle.Bold), Theme.Text, 14, 9, 320, 22, Color.White);
            _logCard.Controls.Add(_lblLogTitle);
            _lnkCopyLog = MakeLink("复制日志", Theme.UiFont(9f), Theme.Accent, Color.White, W - 14 - 64, 10, 64, 22, ContentAlignment.MiddleRight);
            _lnkCopyLog.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lnkCopyLog.Click += OnCopyLogClick;
            _logCard.Controls.Add(_lnkCopyLog);

            _txtLog = new TextBox();
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.BorderStyle = BorderStyle.None;
            _txtLog.BackColor = Theme.InputBg;
            _txtLog.ForeColor = Theme.Text;
            _txtLog.Font = Theme.UiFont(9f);
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.WordWrap = true;
            _txtLog.TabStop = false;
            _txtLog.Location = new Point(10, 36);
            _txtLog.Size = new Size(W - 20, 128);
            _logCard.Controls.Add(_txtLog);

            root.Resize += delegate { ApplyPageLayout(); };
            return root;
        }

        private static void AddCell(Control card, int x, int y, string caption, int colWidth, out Label value)
        {
            Label cap = MakeLabel(caption, Theme.UiFont(8.5f), Theme.Muted, x, y, colWidth, 16, Color.White);
            card.Controls.Add(cap);
            Label val = MakeLabel("读取中…", Theme.UiFont(10f, FontStyle.Bold), Theme.Text, x, y + 18, colWidth, 22, Color.White);
            val.AutoEllipsis = true;
            card.Controls.Add(val);
            value = val;
        }

        private Panel BuildSplitPage()
        {
            int W = ContentW;
            Panel root = new Panel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.PageBg;
            // Give the root its design-time base size BEFORE children use anchors, otherwise
            // bottom/right anchor distances would be computed against Panel's tiny default size.
            root.Size = new Size(ContentW, ContentH);

            CardPanel card = new CardPanel();
            card.Location = new Point(0, 0);
            card.Size = new Size(W, 104);
            _splitStatusCard = card;
            root.Controls.Add(card);

            card.Controls.Add(MakeLabel("智能分流（Split Tunnel）", Theme.UiFont(11f, FontStyle.Bold), Theme.Text, 16, 10, 300, 24, Color.White));
            _lnkSplitRefresh = MakeLink("重新读取", Theme.UiFont(9f), Theme.Accent, Color.White, W - 16 - 70, 12, 70, 22, ContentAlignment.MiddleRight);
            _lnkSplitRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lnkSplitRefresh.Click += async delegate { if (_selfCheck || _working) return; _splitDirty = false; await RefreshStatusAsync(true); };
            card.Controls.Add(_lnkSplitRefresh);

            AddCell(card, 16, 44, "分流状态", 280, out _lblSplitState);
            AddCell(card, 318, 44, "直连规则", 280, out _lblSplitCount);
            AddCell(card, 620, 44, "ExpressVPN 服务", 270, out _lblSplitService);

            root.Controls.Add(MakeLabel("应用级分流：名单内的应用直连国内网络，其余应用与系统流量继续走 VPN。\n它不按网站域名分流——浏览器访问国内网站仍会走 VPN（除非把浏览器加入名单）。修改分流需要管理员权限。",
                Theme.UiFont(9f), Theme.Muted, 2, 112, W - 4, 40, Theme.PageBg));

            _chkSplitEnabled = new CheckBox();
            _chkSplitEnabled.Text = "启用智能分流（Split Tunnel）";
            _chkSplitEnabled.Font = Theme.UiFont(10f, FontStyle.Bold);
            _chkSplitEnabled.ForeColor = Theme.Text;
            _chkSplitEnabled.BackColor = Theme.PageBg;
            _chkSplitEnabled.AutoSize = true;
            _chkSplitEnabled.Location = new Point(2, 158);
            _chkSplitEnabled.UseVisualStyleBackColor = false;
            _chkSplitEnabled.CheckedChanged += delegate { if (!_fillingSplit) _splitDirty = true; };
            root.Controls.Add(_chkSplitEnabled);

            root.Controls.Add(MakeLabel("直连应用名单（每行一个进程名，例如 Weixin.exe）", Theme.UiFont(9.5f, FontStyle.Bold), Theme.Text, 2, 186, 460, 20, Theme.PageBg));

            _lnkResetApps = MakeLink("填入默认 14 个应用", Theme.UiFont(9f), Theme.Accent, Theme.PageBg, W - 16 - 140, 184, 140, 22, ContentAlignment.MiddleRight);
            _lnkResetApps.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lnkResetApps.Click += OnResetAppsClick;
            root.Controls.Add(_lnkResetApps);

            _txtSplitApps = new TextBox();
            _txtSplitApps.Multiline = true;
            _txtSplitApps.AcceptsReturn = true;
            _txtSplitApps.ScrollBars = ScrollBars.Vertical;
            _txtSplitApps.WordWrap = false;
            _txtSplitApps.Font = Theme.MonoFont(9.5f);
            _txtSplitApps.BackColor = Color.White;
            _txtSplitApps.ForeColor = Theme.Text;
            _txtSplitApps.BorderStyle = BorderStyle.FixedSingle;
            _txtSplitApps.Location = new Point(0, 210);
            _txtSplitApps.Size = new Size(W, 238);
            _txtSplitApps.TextChanged += delegate { if (!_fillingSplit) _splitDirty = true; };
            root.Controls.Add(_txtSplitApps);

            _btnSplitApply = new RoundedButton();
            _btnSplitApply.Kind = ButtonKind.Primary;
            _btnSplitApply.Text = "应用设置";
            _btnSplitApply.Location = new Point(0, 460);
            _btnSplitApply.Size = new Size(150, 42);
            _btnSplitApply.Click += OnSplitApplyClick;
            root.Controls.Add(_btnSplitApply);

            _btnSplitReload = new RoundedButton();
            _btnSplitReload.Kind = ButtonKind.Secondary;
            _btnSplitReload.Text = "重新读取";
            _btnSplitReload.Location = new Point(162, 460);
            _btnSplitReload.Size = new Size(118, 42);
            _btnSplitReload.Click += async delegate { if (_selfCheck || _working) return; _splitDirty = false; await RefreshStatusAsync(true); };
            root.Controls.Add(_btnSplitReload);

            _lblSplitHint = MakeLabel("提示：应用设置时会按上方名单同步 bypass 规则，未列出的规则会被移除。",
                Theme.UiFont(8.5f), Theme.Muted, 296, 466, W - 296, 30, Theme.PageBg);
            _lblSplitHint.TextAlign = ContentAlignment.MiddleRight;
            root.Controls.Add(_lblSplitHint);

            root.Resize += delegate { ApplyPageLayout(); };
            return root;
        }

        private Panel BuildAboutPage()
        {
            int W = ContentW;
            Panel root = new Panel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.PageBg;
            // Give the root its design-time base size BEFORE children use anchors, otherwise
            // bottom/right anchor distances would be computed against Panel's tiny default size.
            root.Size = new Size(ContentW, ContentH);

            // ---- About card ----
            CardPanel about = new CardPanel();
            about.Location = new Point(0, 0);
            about.Size = new Size(W, 154);
            _aboutCard = about;
            root.Controls.Add(about);

            PictureBox logo = new PictureBox();
            logo.Location = new Point(18, 20);
            logo.Size = new Size(66, 66);
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.BackColor = Color.White;
            logo.TabStop = false;
            try { logo.Image = ResourceStore.LoadImage(ResourceStore.LogoResource); } catch { }
            about.Controls.Add(logo);

            about.Controls.Add(MakeLabel(AppInfo.ProductName, Theme.UiFont(16f, FontStyle.Bold), Theme.Text, 100, 10, 420, 32, Color.White));
            about.Controls.Add(MakeLabel("版本 " + AppInfo.Version + " · 非官方开源项目 · 与 ExpressVPN 官方无关", Theme.UiFont(9f), Theme.Muted, 102, 42, 720, 20, Color.White));
            about.Controls.Add(MakeLabel("将你本机合法安装的 ExpressVPN 14.4.x 切换为简体中文界面，补充 377 个中文地名，并提供应用级智能分流设置。\n安装器不包含 VPN 本体，也不附带任何 ExpressVPN 专有程序文件；所有原始文件都会先备份，可一键还原。",
                Theme.UiFont(9f), Theme.Text, 100, 64, W - 124, 42, Color.White));

            _lnkRepo = MakeLink("GitHub 仓库", Theme.UiFont(9f), Theme.Accent, Color.White, 100, 118, 104, 22, ContentAlignment.MiddleLeft);
            _lnkRepo.Click += delegate { OpenUrl(AppInfo.RepoUrl, "GitHub 仓库"); };
            about.Controls.Add(_lnkRepo);
            _lnkDocs = MakeLink("使用文档（FAQ）", Theme.UiFont(9f), Theme.Accent, Color.White, 214, 118, 140, 22, ContentAlignment.MiddleLeft);
            _lnkDocs.Click += delegate { OpenUrl(AppInfo.DocsUrl, "使用文档"); };
            about.Controls.Add(_lnkDocs);
            _lblRepoUrl = MakeLabel(AppInfo.RepoUrl, Theme.UiFont(8.5f), Theme.Muted, 370, 121, W - 390, 18, Color.White);
            about.Controls.Add(_lblRepoUrl);

            // ---- Support card ----
            CardPanel support = new CardPanel();
            support.Location = new Point(0, 164);
            support.Size = new Size(W, 196);
            _supportCard = support;
            root.Controls.Add(support);

            support.Controls.Add(MakeLabel("自愿支持作者", Theme.UiFont(11f, FontStyle.Bold), Theme.Text, 18, 10, 300, 24, Color.White));
            support.Controls.Add(MakeLabel(AppInfo.SupportAmount + "（TRC-20 / Tron 网络）", Theme.UiFont(11f, FontStyle.Bold), Theme.Accent, 18, 36, 480, 24, Color.White));

            _txtAddress = new TextBox();
            _txtAddress.Text = AppInfo.SupportAddress;
            _txtAddress.ReadOnly = true;
            _txtAddress.Font = Theme.MonoFont(10.5f);
            _txtAddress.BackColor = Theme.InputBg;
            _txtAddress.ForeColor = Theme.Text;
            _txtAddress.BorderStyle = BorderStyle.FixedSingle;
            _txtAddress.Location = new Point(18, 64);
            _txtAddress.Size = new Size(380, 28);
            _txtAddress.ShortcutsEnabled = true;
            support.Controls.Add(_txtAddress);

            _btnCopyAddress = new RoundedButton();
            _btnCopyAddress.Kind = ButtonKind.Secondary;
            _btnCopyAddress.Text = "复制地址";
            _btnCopyAddress.Font = Theme.UiFont(9f, FontStyle.Bold);
            _btnCopyAddress.Location = new Point(406, 64);
            _btnCopyAddress.Size = new Size(96, 28);
            _btnCopyAddress.Click += OnCopyAddressClick;
            support.Controls.Add(_btnCopyAddress);

            _lblSupportDisclaimer = MakeLabel("自愿支持，不购买功能、不影响使用。", Theme.UiFont(10f, FontStyle.Bold), Theme.AccentDark, 18, 102, 580, 20, Color.White);
            support.Controls.Add(_lblSupportDisclaimer);
            support.Controls.Add(MakeLabel("支持完全出于自愿：不付费也能使用全部功能，不提供付费特权，也不影响安装、还原或分流。\n转账前请核对地址与网络（TRC-20）；加密货币转账不可撤销，请谨慎操作。",
                Theme.UiFont(8.5f), Theme.Muted, 18, 124, 610, 42, Color.White));

            _qrBox = new PictureBox();
            _qrBox.Location = new Point(W - 16 - 148, 12);
            _qrBox.Size = new Size(148, 148);
            _qrBox.SizeMode = PictureBoxSizeMode.Zoom;
            _qrBox.BackColor = Color.White;
            _qrBox.TabStop = false;
            try { _qrBox.Image = ResourceStore.LoadImage(ResourceStore.QrResource); } catch { }
            support.Controls.Add(_qrBox);

            _lblQrCaption = MakeLabel("扫码支持 · 请认准 TRC-20 网络", Theme.UiFont(8.5f), Theme.Muted, W - 16 - 220, 164, 220, 20, Color.White);
            _lblQrCaption.TextAlign = ContentAlignment.MiddleRight;
            support.Controls.Add(_lblQrCaption);

            // ---- Limits & footer ----
            Label limits = MakeLabel(
                "已知限制与提醒：\n" +
                "• 非官方社区项目；修改客户端会破坏数字签名，Windows SmartScreen 可能提示“未知发布者”。\n" +
                "• ExpressVPN 自动更新后汉化可能被还原，重新运行本助手即可（旧基线会按版本自动归档）。\n" +
                "• 最小中文语言包只保留中文，会移除其他界面语言；分流为应用级，不按网站域名分流。\n" +
                "• 仅用于已合法安装并登录的 ExpressVPN 14.4.x；不捆绑 VPN 本体；请遵守所在地法律法规，合规责任由使用者自行承担。",
                Theme.UiFont(8.5f), Theme.Muted, 0, 376, W, 92, Theme.PageBg);
            limits.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            root.Controls.Add(limits);

            _lblFooter = MakeLabel("本工具不会自动联网、不收集遥测；仅在点击链接或打开 ExpressVPN 时启动对应程序。", Theme.UiFont(8.5f), Theme.Muted, 0, 478, W - 270, 20, Theme.PageBg);
            root.Controls.Add(_lblFooter);
            _lblFooterRight = MakeLabel("ExpressVPN 中文助手 · 开源社区项目", Theme.UiFont(8.5f), Theme.Muted, W - 264, 478, 264, 20, Theme.PageBg);
            _lblFooterRight.TextAlign = ContentAlignment.MiddleRight;
            root.Controls.Add(_lblFooterRight);

            root.Resize += delegate { ApplyPageLayout(); };
            return root;
        }

        private void OnTabDraw(object sender, DrawItemEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Rectangle r = e.Bounds;
            using (SolidBrush bg = new SolidBrush(Theme.PageBg)) g.FillRectangle(bg, r);
            bool selected = e.Index == _tabs.SelectedIndex;
            RectangleF pill = new RectangleF(r.X + 2, r.Y + 4, r.Width - 4, r.Height - 8);
            using (GraphicsPath path = Theme.RoundedPath(pill, 8f))
            {
                if (selected)
                {
                    using (SolidBrush b = new SolidBrush(Color.White)) g.FillPath(b, path);
                    using (Pen p = new Pen(Theme.CardBorder, 1f)) g.DrawPath(p, path);
                }
            }
            using (Font font = Theme.UiFont(10f, selected ? FontStyle.Bold : FontStyle.Regular))
            {
                Color color = selected ? Theme.Accent : Theme.Muted;
                TextRenderer.DrawText(g, _tabs.TabPages[e.Index].Text, font, r, color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        // ------------------------------------------------------------------
        // Status rendering
        // ------------------------------------------------------------------
        private async Task RefreshStatusAsync(bool manual)
        {
            if (_working) return;
            StatusInfo st = null;
            string err = null;
            EngineConfig cfg = _baseCfg.Clone();
            try
            {
                await Task.Run(delegate
                {
                    try { st = InstallerEngine.ReadStatus(cfg); }
                    catch (Exception ex) { err = ex.Message; }
                });
            }
            catch (Exception ex) { err = ex.Message; }
            if (st != null)
            {
                _status = st;
                _splitDirty = false;
                ApplyStatusToUi(st);
                _lblRefreshTime.Text = "上次刷新：" + DateTime.Now.ToString("HH:mm:ss");
                if (manual) AppendLog("状态已刷新：" + st.StateText + (st.Localized ? "（中文地名 " + st.FiCoverage + "/" + st.ZhCoverage + "）" : ""));
            }
            else
            {
                AppendLog("状态读取失败：" + err);
                if (manual) MessageBox.Show("读取 ExpressVPN 状态失败：\n\n" + err, "读取失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            _statusLoaded = true;
            UpdateButtons();
        }

        private void ApplyStatusToUi(StatusInfo st)
        {
            // ---- home page ----
            if (!st.InstallDirExists) _lblVersion.Text = "未安装";
            else if (!st.FilesComplete) _lblVersion.Text = "安装不完整";
            else if (string.IsNullOrEmpty(st.Version)) _lblVersion.Text = "无法识别版本";
            else _lblVersion.Text = st.Version + (st.VersionSupported ? "" : " · 不受支持");
            _lblVersion.ForeColor = st.VersionSupported ? Theme.Text : (st.InstallDirExists ? Theme.Danger : Theme.Muted);

            _lblState.Text = st.StateText;
            _lblState.ForeColor = st.Localized ? Theme.Success : (st.PartiallyLocalized ? Theme.Warning : (st.InstallDirExists ? Theme.Text : Theme.Muted));

            if (!st.InstallDirExists) { _lblData.Text = "—"; _lblData.ForeColor = Theme.Muted; }
            else if (!st.DataReadable) { _lblData.Text = "需要管理员权限读取"; _lblData.ForeColor = Theme.Warning; }
            else if (st.FiCoverage == AppInfo.MappingCount && st.ZhCoverage == AppInfo.MappingCount) { _lblData.Text = "377 / 377 条（fi + zh）"; _lblData.ForeColor = Theme.Success; }
            else { _lblData.Text = "fi " + st.FiCoverage + " / zh " + st.ZhCoverage + "（共 377）"; _lblData.ForeColor = Theme.Warning; }

            if (st.Sandbox) { _lblSplit.Text = "沙箱预览（未读取）"; _lblSplit.ForeColor = Theme.Warning; }
            else if (!st.Split.Available) { _lblSplit.Text = "无法读取"; _lblSplit.ForeColor = Theme.Warning; }
            else { _lblSplit.Text = (st.Split.Enabled == true ? "已启用 · " : "已停用 · ") + st.Split.Apps.Count + " 条规则"; _lblSplit.ForeColor = st.Split.Enabled == true ? Theme.Success : Theme.Text; }

            if (st.Baseline.Valid) { _lblBaseline.Text = "已备份，可还原（" + st.Baseline.Version + "）"; _lblBaseline.ForeColor = Theme.Success; }
            else if (st.Baseline.Exists) { _lblBaseline.Text = "基线异常，无法还原"; _lblBaseline.ForeColor = Theme.Danger; }
            else { _lblBaseline.Text = "未建立（首次安装时自动创建）"; _lblBaseline.ForeColor = Theme.Muted; }

            _lblService.Text = st.ServiceStatus;
            _lblService.ForeColor = (st.ServiceStatus == "运行中") ? Theme.Success : ((st.ServiceStatus == "已停止" || st.ServiceStatus == "未安装服务") ? Theme.Danger : Theme.Muted);

            // ---- split page ----
            _split = st.Split;
            if (st.Split.Available)
            {
                _lblSplitState.Text = st.Split.Enabled == true ? "已启用" : "已停用";
                _lblSplitState.ForeColor = st.Split.Enabled == true ? Theme.Success : Theme.Text;
                _lblSplitCount.Text = st.Split.Apps.Count + " 条 bypass 规则";
                _lblSplitCount.ForeColor = Theme.Text;
            }
            else
            {
                _lblSplitState.Text = st.Sandbox ? "沙箱预览（未读取）" : "不可用";
                _lblSplitState.ForeColor = Theme.Warning;
                _lblSplitCount.Text = st.Sandbox ? "默认名单 14 个应用" : "—";
                _lblSplitCount.ForeColor = Theme.Muted;
            }
            _lblSplitService.Text = st.ServiceStatus;
            _lblSplitService.ForeColor = (st.ServiceStatus == "运行中") ? Theme.Success : Theme.Muted;

            _fillingSplit = true;
            try
            {
                if (!_splitDirty)
                {
                    string newText = (st.Split.Available && st.Split.Apps.Count > 0)
                        ? string.Join("\r\n", st.Split.Apps.ToArray())
                        : AppInfo.DefaultBypassAppsText;
                    _txtSplitApps.Text = newText;
                }
                _chkSplitEnabled.Checked = st.Split.Available && st.Split.Enabled == true;
            }
            finally { _fillingSplit = false; }
        }

        private void UpdateButtons()
        {
            bool hasExe = _status != null && _status.InstallDirExists && File.Exists(Path.Combine(_status.InstallDir, AppInfo.ClientExeFile));
            bool splitUsable = _status != null && _status.Split.Available && !_status.Sandbox;
            _btnInstall.Enabled = !_working;
            _btnRestore.Enabled = !_working;
            _btnOpen.Enabled = !_working && hasExe;
            _chkEnableSplit.Enabled = !_working;
            _chkSplitEnabled.Enabled = !_working && splitUsable;
            _txtSplitApps.Enabled = !_working && splitUsable;
            _btnSplitApply.Enabled = !_working && splitUsable;
            _btnSplitReload.Enabled = !_working;
            _lnkResetApps.Enabled = !_working && splitUsable;
            _lnkRefresh.Enabled = !_working;
            _lnkSplitRefresh.Enabled = !_working;
            _lnkManageApps.Enabled = !_working;
        }

        private void AppendLog(string message)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<string>(AppendLog), message); } catch { }
                return;
            }
            if (message == null) return;
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n";
            if (_txtLog == null) return;
            if (_txtLog.TextLength > 400000) _txtLog.Text = _txtLog.Text.Substring(_txtLog.TextLength - 200000);
            _txtLog.AppendText(line);
            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
        }

        private void SetWorking(bool working, string message)
        {
            _working = working;
            if (working)
            {
                _lblLogTitle.Text = "运行日志 · " + message;
                _lblLogTitle.ForeColor = Theme.Accent;
                _activity.StartBar();
            }
            else
            {
                _lblLogTitle.Text = "运行日志";
                _lblLogTitle.ForeColor = Theme.Text;
                _activity.StopBar();
            }
            UpdateButtons();
        }

        // ------------------------------------------------------------------
        // Home page handlers
        // ------------------------------------------------------------------
        private async void OnInstallClick(object sender, EventArgs e)
        {
            if (_selfCheck || _working) return;
            if (_status == null) await RefreshStatusAsync(false);
            StatusInfo st = _status;
            if (st == null || !st.InstallDirExists || !st.FilesComplete)
            {
                MessageBox.Show("未找到完整安装的 ExpressVPN 14.4.x。\n\n请先安装并启动登录一次 ExpressVPN，然后点击“刷新状态”再试。\n本工具不会下载或捆绑 VPN 本体。",
                    "未检测到 ExpressVPN", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!st.VersionSupported)
            {
                MessageBox.Show("当前版本不受支持：\n\n" + (string.IsNullOrEmpty(st.Version) ? "无法识别版本" : st.Version) + "\n\n本工具仅支持 ExpressVPN 14.4.x。已停止，未修改任何文件。",
                    "版本不受支持", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (st.Localized)
            {
                DialogResult again = MessageBox.Show("检测到 ExpressVPN 当前已汉化。\n\n是否重新应用 / 修复中文版？\n• 不会覆盖原始基线备份\n• 会先创建新的时间戳备份\n• 会重新校验全部文件并重启服务",
                    "重新应用中文版", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
                if (again != DialogResult.Yes) return;
            }
            SetWorking(true, "正在安装中文版，请稍候…");
            AppendLog("开始安装中文版（启用国内应用直连：" + (_chkEnableSplit.Checked ? "是" : "否") + "）...");
            EngineConfig cfg = _baseCfg.Clone();
            cfg.EnableSplit = _chkEnableSplit.Checked;
            cfg.NoLaunch = true; // the UI asks the user before opening ExpressVPN
            ApplyOutcome outcome = null;
            Exception error = null;
            try
            {
                await Task.Run(delegate
                {
                    try { outcome = InstallerEngine.Apply(cfg, AppendLog); }
                    catch (Exception ex) { error = ex; }
                });
            }
            catch (Exception ex) { error = ex; }
            SetWorking(false, "");
            await RefreshStatusAsync(false);
            if (error != null)
            {
                AppendLog("[失败] " + error.Message);
                MessageBox.Show("安装未完成。\n\n" + error.Message + "\n\n请查看“运行日志”了解详情；修正问题后可直接重试。",
                    "安装失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            string splitText = outcome.SplitRequested ? "已启用智能分流（14 条默认规则）" : "未修改智能分流（" + outcome.SplitNote + "）";
            DialogResult open = MessageBox.Show(
                "中文版安装完成！\n\n• 界面标签与最小中文语言包已生效\n• 377 条中文地名已写入（fi / zh 槽）\n• " + splitText + "\n• ExpressVPN 服务已重启\n\n是否现在打开 ExpressVPN？",
                "安装完成", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
            if (open == DialogResult.Yes) OpenExpressVpn();
        }

        private async void OnRestoreClick(object sender, EventArgs e)
        {
            if (_selfCheck || _working) return;
            if (_status == null) await RefreshStatusAsync(false);
            StatusInfo st = _status;
            if (st == null || !st.Baseline.Exists)
            {
                MessageBox.Show("尚无可用的原始基线备份，无法还原原版。\n\n• 原始基线会在首次安装中文版时自动创建于：\n  " + Path.Combine(InstallerEngine.DefaultBackupRoot, "baseline") +
                    "\n• 如果从未安装过中文版，当前就是原版；\n• 如果之前汉化过但基线丢失，请重新安装官方 ExpressVPN 14.4.x 以恢复原版。\n\n未修改任何文件。",
                    "无法还原", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!st.Baseline.Valid)
            {
                MessageBox.Show("原始基线备份不完整或已损坏，无法安全还原：\n\n" + st.Baseline.Error + "\n\n请检查备份目录并尝试从其他备份恢复。未修改任何文件。",
                    "基线异常", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            DialogResult confirm = MessageBox.Show(
                "确定要还原为原版吗？\n\n将用首次备份的原始文件覆盖当前客户端：\n• expressvpn-client.exe、translations.rcc、data.json、clientsettings.json\n• 删除 modern_region_meta_override.json\n• 关闭智能分流（直连名单保留）\n• 重启 ExpressVPN 服务（当前连接可能中断）\n\n当前汉化与修改将被撤销，还原后需重新安装才能恢复中文版。\n此操作不可撤销，请再次确认。",
                "还原原版 · 请确认", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;

            SetWorking(true, "正在还原原版，请稍候…");
            AppendLog("开始还原原版（将恢复首次备份的原始文件并关闭智能分流）...");
            EngineConfig cfg = _baseCfg.Clone();
            cfg.Confirmed = true;
            RestoreOutcome outcome = null;
            Exception error = null;
            try
            {
                await Task.Run(delegate
                {
                    try { outcome = InstallerEngine.Restore(cfg, AppendLog); }
                    catch (Exception ex) { error = ex; }
                });
            }
            catch (Exception ex) { error = ex; }
            SetWorking(false, "");
            await RefreshStatusAsync(false);
            if (error != null)
            {
                AppendLog("[失败] " + error.Message);
                MessageBox.Show("还原未完成。\n\n" + error.Message + "\n\n请查看“运行日志”了解详情。", "还原失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            DialogResult open = MessageBox.Show(
                "已还原为 ExpressVPN 原版。\n\n• 原版文件已恢复并通过哈希校验\n• 智能分流已关闭（直连名单保留）\n• ExpressVPN 服务已重启\n\n是否现在打开 ExpressVPN？",
                "还原完成", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
            if (open == DialogResult.Yes) OpenExpressVpn();
        }

        private void OpenExpressVpn()
        {
            if (_selfCheck) return;
            AppendLog("正在打开 ExpressVPN...");
            bool ok = InstallerEngine.LaunchExpressVpn(_baseCfg, AppendLog);
            if (!ok) MessageBox.Show("无法启动 ExpressVPN，请从开始菜单手动打开。", "打开失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void OnCopyLogClick(object sender, EventArgs e)
        {
            if (_selfCheck) return;
            string text = _txtLog.Text;
            if (string.IsNullOrEmpty(text)) { MessageBox.Show("日志为空。", "复制日志", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (CopyText(text)) MessageBox.Show("运行日志已复制到剪贴板。", "复制日志", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else MessageBox.Show("复制失败，请手动选择日志文本复制。", "复制日志", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void OpenUrl(string url, string what)
        {
            if (_selfCheck) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = url;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开" + what + "：\n" + ex.Message, "打开链接失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ------------------------------------------------------------------
        // Split page handlers
        // ------------------------------------------------------------------
        private async void OnSplitApplyClick(object sender, EventArgs e)
        {
            if (_selfCheck || _working) return;
            string err;
            List<string> apps = InstallerEngine.ParseAppList(_txtSplitApps.Text, out err);
            if (err.Length > 0)
            {
                MessageBox.Show("直连应用名单格式有误：\n\n" + err + "\n\n每行填写一个进程名（例如 Weixin.exe），不要填写完整路径、空格或特殊字符。",
                    "名单格式有误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (_status == null || !_status.Split.Available)
            {
                MessageBox.Show("无法读取智能分流状态。请确认 ExpressVPN 14.4.x 已安装并至少启动过一次，然后点击“重新读取”。",
                    "智能分流不可用", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            bool enable = _chkSplitEnabled.Checked;
            if (apps.Count == 0)
            {
                DialogResult warn = MessageBox.Show("当前直连名单为空。应用后将移除全部 bypass 直连规则，并" + (enable ? "启用" : "停用") + "分流。\n\n是否继续？",
                    "空名单确认", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (warn != DialogResult.Yes) return;
            }
            SetWorking(true, "正在应用智能分流设置，请稍候…");
            AppendLog("正在应用智能分流设置（" + (enable ? "启用" : "停用") + "；名单 " + apps.Count + " 个应用）...");
            EngineConfig cfg = _baseCfg.Clone();
            SplitApplyOutcome outcome = null;
            Exception error = null;
            try
            {
                await Task.Run(delegate
                {
                    try { outcome = InstallerEngine.ApplySplitSettings(cfg, enable, apps, true, AppendLog); }
                    catch (Exception ex) { error = ex; }
                });
            }
            catch (Exception ex) { error = ex; }
            SetWorking(false, "");
            _splitDirty = false;
            await RefreshStatusAsync(false);
            if (error != null)
            {
                AppendLog("[失败] " + error.Message);
                MessageBox.Show("智能分流设置未完全生效。\n\n" + error.Message + "\n\n已刷新当前状态；修正后可重试“应用设置”。",
                    "设置失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            MessageBox.Show(outcome.Message, "已应用", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OnResetAppsClick(object sender, EventArgs e)
        {
            if (_selfCheck || _working) return;
            _fillingSplit = true;
            try { _txtSplitApps.Text = AppInfo.DefaultBypassAppsText; }
            finally { _fillingSplit = false; }
            _splitDirty = true;
            AppendLog("已填入默认的 14 个国内应用名单（尚未生效）；点击“应用设置”后写入 ExpressVPN。");
        }

        private void OnCopyAddressClick(object sender, EventArgs e)
        {
            if (_selfCheck) return;
            if (CopyText(AppInfo.SupportAddress))
            {
                MessageBox.Show("支持地址已复制到剪贴板：\n\n" + AppInfo.SupportAddress + "\n\n请确认钱包网络为 TRC-20（Tron）并核对地址后再转账。支持完全自愿，不影响任何功能。",
                    "已复制地址", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show("复制失败，请手动选中地址文本后复制：\n\n" + AppInfo.SupportAddress, "复制失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static bool CopyText(string text)
        {
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    Clipboard.SetDataObject(text, true, 5, 120);
                    return true;
                }
                catch { System.Threading.Thread.Sleep(120); }
            }
            return false;
        }

        // ------------------------------------------------------------------
        // Self-check (read-only UI validation + screenshots)
        // ------------------------------------------------------------------
        private async Task RunSelfCheckAsync()
        {
            bool ok = true;
            List<string> checks = new List<string>();
            List<string> screenshots = new List<string>();
            Action<bool, string> check = delegate(bool condition, string description)
            {
                if (!condition) ok = false;
                checks.Add((condition ? "PASS " : "FAIL ") + description);
            };
            try
            {
                if (_selfCheckScreenshotDir.Length > 0) Directory.CreateDirectory(_selfCheckScreenshotDir);
                for (int i = 0; i < 80 && !_statusLoaded; i++) await Task.Delay(100);
                check(_statusLoaded, "状态读取完成（只读）");
                check(_tabs.TabCount == 3, "存在 3 个分页");
                check(_tabs.TabPages[0].Text == "汉化" && _tabs.TabPages[1].Text == "智能分流" && _tabs.TabPages[2].Text == "关于与支持", "分页标题为：汉化 / 智能分流 / 关于与支持");
                check(Text == AppInfo.ProductName + " v" + AppInfo.Version, "窗口标题正确：" + Text);
                check(Width <= Screen.PrimaryScreen.WorkingArea.Width && Height <= Screen.PrimaryScreen.WorkingArea.Height,
                    "窗口适配当前屏幕工作区：" + Width + "×" + Height + "（工作区 " + Screen.PrimaryScreen.WorkingArea.Width + "×" + Screen.PrimaryScreen.WorkingArea.Height + "）");
                check(AppInfo.DefaultBypassApps.Length == 14, "默认国内应用名单为 14 个");
                string[] fileNames = new string[] { "01-home.png", "02-split.png", "03-about.png" };
                for (int i = 0; i < 3 && i < _tabs.TabCount; i++)
                {
                    _tabs.SelectedIndex = i;
                    Application.DoEvents();
                    await Task.Delay(500);
                    Application.DoEvents();
                    if (_selfCheckScreenshotDir.Length > 0)
                    {
                        string path = Path.Combine(_selfCheckScreenshotDir, fileNames[i]);
                        using (Bitmap bmp = new Bitmap(Width, Height))
                        {
                            DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                            bmp.Save(path, ImageFormat.Png);
                        }
                        screenshots.Add(path);
                        check(File.Exists(path) && new FileInfo(path).Length > 8000, "分页截图已保存：" + fileNames[i]);
                    }
                    if (i == 0)
                    {
                        check(_btnInstall.Visible && _btnInstall.Text == "一键安装中文版", "主按钮“一键安装中文版”可见");
                        check(_btnRestore.Visible && _btnRestore.Text == "还原原版" && _btnOpen.Visible, "“还原原版”“打开 ExpressVPN”按钮可见");
                        check(_chkEnableSplit.Checked, "“启用国内应用直连”复选框默认勾选");
                        check(!string.IsNullOrEmpty(_lblVersion.Text) && !string.IsNullOrEmpty(_lblState.Text) && !string.IsNullOrEmpty(_lblService.Text), "状态卡片已填充：" + _lblVersion.Text + " / " + _lblState.Text + " / " + _lblService.Text);
                        check(_logCard.Width > 600 && _txtLog.Height > 80, "日志区域布局正常");
                    }
                    else if (i == 1)
                    {
                        check(_txtSplitApps.Text.Length > 0, "直连应用名单输入框有内容");
                        string perr;
                        List<string> listed = InstallerEngine.ParseAppList(_txtSplitApps.Text, out perr);
                        check(perr.Length == 0 && listed.Count == 14, "名单可解析且为 14 条（实际 " + listed.Count + " 条）");
                        check(!string.IsNullOrEmpty(_lblSplitState.Text) && !string.IsNullOrEmpty(_lblSplitCount.Text), "分流状态卡片已填充：" + _lblSplitState.Text + " / " + _lblSplitCount.Text);
                    }
                    else if (i == 2)
                    {
                        check(_qrBox.Image != null, "支持二维码图片已加载");
                        check(_txtAddress.Text == AppInfo.SupportAddress, "支持地址文本框内容正确");
                        check(_lblSupportDisclaimer.Text.IndexOf("不购买功能", StringComparison.Ordinal) >= 0, "“自愿支持，不购买功能”声明存在");
                        check(_lblQrCaption.Text.IndexOf("TRC-20", StringComparison.Ordinal) >= 0, "二维码说明标注 TRC-20 网络");
                        check(_lnkRepo.Text == "GitHub 仓库" && _lnkDocs.Text == "使用文档（FAQ）" && _lnkRepo.Visible && _lnkDocs.Visible, "仓库 / 文档链接文案为正式名称且可见");
                        check(_lblRepoUrl.Text == AppInfo.RepoUrl && AppInfo.RepoUrl == "https://github.com/mrchen881006-fourth/expressvpn-zh-assistant" && AppInfo.DocsUrl.EndsWith("/docs/faq.md"), "关于页显示真实仓库地址：" + _lblRepoUrl.Text);
                    }
                }
                _tabs.SelectedIndex = 2;
                Application.DoEvents();
            }
            catch (Exception ex)
            {
                ok = false;
                checks.Add("FAIL 自检异常：" + ex.Message);
                _selfCheckError = ex.ToString();
            }
            _selfCheckPassed = ok;
            try
            {
                if (_selfCheckScreenshotDir.Length > 0)
                {
                    Dictionary<string, object> rep = new Dictionary<string, object>();
                    rep["ok"] = ok;
                    rep["timestamp"] = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz");
                    rep["version"] = AppInfo.Version;
                    rep["ui"] = "WinForms / .NET Framework 4.8";
                    rep["sandboxPreview"] = _baseCfg.Sandbox;
                    float dpiX = 96f;
                    try { using (Graphics g = CreateGraphics()) dpiX = g.DpiX; } catch { }
                    Dictionary<string, object> windowInfo = new Dictionary<string, object>();
                    windowInfo["width"] = Width;
                    windowInfo["height"] = Height;
                    windowInfo["clientWidth"] = ClientSize.Width;
                    windowInfo["clientHeight"] = ClientSize.Height;
                    windowInfo["dpiX"] = dpiX;
                    windowInfo["buttonFontHeight"] = _btnInstall.Font.Height;
                    windowInfo["logFontHeight"] = _txtLog.Font.Height;
                    rep["window"] = windowInfo;
                    Dictionary<string, object> layoutInfo = new Dictionary<string, object>();
                    layoutInfo["homeRoot"] = _homeRoot.ClientSize.Width + "x" + _homeRoot.ClientSize.Height;
                    layoutInfo["splitRoot"] = _splitRoot.ClientSize.Width + "x" + _splitRoot.ClientSize.Height;
                    layoutInfo["aboutRoot"] = _aboutRoot.ClientSize.Width + "x" + _aboutRoot.ClientSize.Height;
                    layoutInfo["logCard"] = _logCard.Bounds.ToString();
                    layoutInfo["txtLog"] = _txtLog.Bounds.ToString();
                    layoutInfo["txtSplitApps"] = _txtSplitApps.Bounds.ToString();
                    layoutInfo["btnSplitApply"] = _btnSplitApply.Bounds.ToString();
                    layoutInfo["lblSplitHint"] = _lblSplitHint.Bounds.ToString();
                    layoutInfo["qrBox"] = _qrBox.Bounds.ToString();
                    rep["layout"] = layoutInfo;
                    rep["checks"] = checks;
                    rep["screenshots"] = screenshots;
                    rep["error"] = _selfCheckError;
                    rep["status"] = _status != null ? _status.ToDictionary() : null;
                    rep["split"] = _split != null ? _split.ToDictionary() : null;
                    File.WriteAllText(Path.Combine(_selfCheckScreenshotDir, "selfcheck.json"), Json.Pretty(rep), new UTF8Encoding(false));
                }
            }
            catch (Exception rex)
            {
                try { Console.WriteLine("[self-check] 无法写入报告：" + rex.Message); } catch { }
            }
            try
            {
                Console.WriteLine(ok ? "[self-check] PASS" : "[self-check] FAIL");
                foreach (string line in checks) Console.WriteLine("  " + line);
            }
            catch { }
            if (ok && _selfCheckHoldMs > 0)
            {
                _tabs.SelectedIndex = 0;
                Application.DoEvents();
                await Task.Delay(_selfCheckHoldMs);
            }
            _closingForSelfCheck = true;
            Close();
        }

        /// <summary>
        /// Pixel-exact layout using the real page-root sizes. Anchoring alone is unreliable here
        /// because tab pages only receive their final size after the form is shown.
        /// </summary>
        private void ApplyPageLayout()
        {
            if (_homeRoot == null || _splitRoot == null || _aboutRoot == null) return;
            int hw = _homeRoot.ClientSize.Width;
            int hh = _homeRoot.ClientSize.Height;
            if (hw > 100 && hh > 100)
            {
                _homeStatusCard.SetBounds(0, 0, hw, 178);
                _activity.SetBounds(0, 322, hw, 6);
                int logH = Math.Max(130, hh - 336);
                _logCard.SetBounds(0, 336, hw, logH);
                _txtLog.SetBounds(10, 36, Math.Max(120, hw - 20), Math.Max(60, logH - 46));
            }
            int sw = _splitRoot.ClientSize.Width;
            int sh = _splitRoot.ClientSize.Height;
            if (sw > 100 && sh > 100)
            {
                _splitStatusCard.SetBounds(0, 0, sw, 104);
                _txtSplitApps.SetBounds(0, 210, sw, Math.Max(120, sh - 272));
                _btnSplitApply.Location = new Point(0, sh - 50);
                _btnSplitReload.Location = new Point(162, sh - 50);
                _lblSplitHint.SetBounds(296, sh - 46, Math.Max(120, sw - 296), 30);
            }
            int aw = _aboutRoot.ClientSize.Width;
            int ah = _aboutRoot.ClientSize.Height;
            if (aw > 100 && ah > 100)
            {
                _aboutCard.SetBounds(0, 0, aw, 154);
                _supportCard.SetBounds(0, 164, aw, 196);
                _qrBox.Location = new Point(aw - 16 - 148, 12);
                _lblQrCaption.Location = new Point(aw - 16 - 220, 164);
                _lblFooter.Location = new Point(0, ah - 32);
                _lblFooterRight.Location = new Point(aw - 264, ah - 32);
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_working && !_closingForSelfCheck)
            {
                e.Cancel = true;
                MessageBox.Show("正在执行操作，请等待完成后再关闭窗口。", "操作进行中", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}
