namespace GraphicsDriverAssistant;

public sealed partial class MainForm : Form
{
    private const int PageSize = 6;
    private const int QuickCount = 6;
    private const int MidCount = 30;
    private const int FullCount = 50;
    private const int DesignWidth = 940;
    private const int DesignHeight = 594;
    private const string AppTitle = "显卡驱动助手";
    private const string RepoUrl = "https://github.com/GSpaceKS/GraphicsDriverAssistant";
    private const string DchNote = "DCH：Win10/11 现行的驱动打包格式，2021 年后的驱动基本都是它。\n标准版：旧式驱动包，只有 2021 年及更早的版本才有。";

    private static Color Ink => Theme.Ink;
    private static Color Muted => Theme.Muted;
    private static Color CardBack => Theme.Card;
    private static Color LineColor => Theme.GridLine;
    private static Color LinkColor => Theme.LinkColor;
    private static readonly Color Brand = Color.FromArgb(118, 185, 0);
    private static readonly Color BrandHover = Color.FromArgb(106, 168, 0);
    private static readonly Color BrandDown = Color.FromArgb(96, 152, 0);
    private static readonly Color AmdRed = Color.FromArgb(237, 28, 36);
    private static readonly Color AmdRedHover = Color.FromArgb(220, 24, 32);
    private static readonly Color AmdRedDown = Color.FromArgb(200, 20, 28);

    private readonly NvidiaSource _nvidia = new();
    private readonly float _scale;
    private readonly AppSettings _settings;
    private readonly DownloadManager _downloads;
    private NvidiaCatalog? _nvidiaCatalog;
    private AmdCatalog? _amdCatalog;
    private IVendorCatalog? _catalog;
    private VendorKind _vendor = VendorKind.Nvidia;
    private LocalDevice _device = new();
    private List<DriverEntry> _allResults = new();
    private List<DriverEntry> _filtered = new();
    private List<string> _modelPool = new();
    private readonly Dictionary<string, List<DriverEntry>> _resultCache = new();
    private readonly Dictionary<string, AmdProductPage> _amdPages = new();
    private readonly Dictionary<VendorKind, VendorSelectionState> _vendorStates = new();
    private readonly Dictionary<string, Task<AmdProductPage>> _amdPageTasks = new();
    private readonly Dictionary<string, QueueRowUi> _queueRows = new();
    private readonly Dictionary<string, (long Bytes, DateTime Time, double Speed)> _speedSamples = new();
    private string _detectedOsId = "135";
    private string _amdOsForUrl = "";
    private string _resultsKey = "";
    private string _emptyMessage = "没有匹配的结果";
    private string _baseStatus = "就绪";

    private int _visibleCount;
    private bool _appending;
    private bool _probing;
    private bool _suppressModelFilter;
    private bool _suppressMenu;
    private bool _suppressVendor;
    private bool _suppressFilter;
    private bool _queueOpen;
    private int _querySeq;
    private int _vendorSeq;
    private int _amdOsSeq;
    private CancellationTokenSource? _queryCts;
    private CancellationTokenSource? _probeCts;
    private ToolTip _tips = null!;
    private System.Windows.Forms.Timer _uiTimer = null!;
    private DataGridViewRow? _placeholderRow;
    private readonly List<ComboListTip> _comboTips = new();

    private Font _smallFont = null!;
    private Font _valueFont = null!;
    private Font _boldFont = null!;
    private Font _titleFont = null!;
    private Font _italicSmallFont = null!;

    private Label _lblGpu = null!;
    private Label _lblOs = null!;
    private Label _lblDriver = null!;
    private Button _btnQuery = null!;
    private ComboBox _cmbVendor = null!;
    private ComboBox _cmbCategory = null!;
    private ComboBox _cmbSeries = null!;
    private ComboBox _cmbModel = null!;
    private ComboBox _cmbOs = null!;
    private ComboBox _cmbLang = null!;
    private ComboBox _cmbType = null!;
    private ComboBox _cmbDch = null!;
    private Label _lblTypeCaption = null!;
    private Label _lblLangCaption = null!;
    private Label _lblDchCaption = null!;
    private Label _dchInfo = null!;
    private TextBox _txtVersion = null!;
    private Button _btnProbe = null!;
    private Button _btnUpdate = null!;
    private DataGridView _grid = null!;
    private ToolStripStatusLabel _statusLabel = null!;
    private ToolStripStatusLabel _statusRight = null!;
    private DownloadCapsule _capsule = null!;
    private ToolStripControlHost _capsuleHost = null!;

    private Panel _settingsPage = null!;
    private ComboBox _cmbTheme = null!;
    private ComboBox _cmbMaxParallel = null!;
    private ComboBox _cmbThreads = null!;
    private ComboBox _cmbOnClose = null!;
    private TextBox _txtDownloadDir = null!;
    private ToggleSwitch _chkOpenFolder = null!;
    private Label _lblCatalogInfo = null!;
    private Button _btnRefreshCatalog = null!;

    private Panel _aboutPage = null!;

    private Panel _queuePopup = null!;
    private Panel _queueHeader = null!;
    private Panel _queueBody = null!;
    private Label _queueHeaderCount = null!;
    private Button _btnQueueCollapse = null!;
    private Panel _queueHeaderLine = null!;

    public MainForm()
    {
        using (var g = CreateGraphics()) _scale = g.DpiX / 96f;

        Text = AppTitle;
        Font = new Font("Microsoft YaHei UI", 9F);
        BackColor = Theme.Window;
        ForeColor = Ink;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        ClientSize = new Size(S(DesignWidth), S(DesignHeight));
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        using (var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("app.ico"))
        {
            if (iconStream != null) Icon = new Icon(iconStream);
        }

        _smallFont = new Font(Font.FontFamily, 8.5F);
        _valueFont = new Font(Font.FontFamily, 10F, FontStyle.Bold);
        _boldFont = new Font(Font.FontFamily, 9F, FontStyle.Bold);
        _titleFont = new Font(Font.FontFamily, 12F, FontStyle.Bold);
        _italicSmallFont = new Font(Font.FontFamily, 8.5F, FontStyle.Italic);

        _settings = AppSettings.Load();
        Theme.Apply(_settings.Theme);
        Theme.Changed += OnThemeChanged;
        _downloads = new DownloadManager();
        _downloads.ApplySettings(_settings.MaxParallelDownloads, _settings.ThreadsPerDownload);

        BuildUi();
        ApplyThemeToUi();

        _uiTimer = new System.Windows.Forms.Timer { Interval = 200 };
        _uiTimer.Tick += (_, _) => UpdateDownloadUi();
        _uiTimer.Start();

        Load += async (_, _) =>
        {
            ApplyTitleBarTheme();
            _downloads.LoadPersistedQueue();
            await InitAsync();
            UpdateDownloadUi();
        };
        KeyDown += OnFormKeyDown;
        FormClosing += OnFormClosing;
        FormClosed += (_, _) =>
        {
            Theme.Changed -= OnThemeChanged;
            _queryCts?.Cancel();
            _probeCts?.Cancel();
            _uiTimer.Stop();
            _uiTimer.Dispose();
            _downloads.Dispose();
            _nvidia.Dispose();
        };
    }

    private int S(float v) => (int)Math.Round(v * _scale);

    private void BuildUi()
    {
        _tips = new ToolTip { AutoPopDelay = 10000, InitialDelay = 200, ReshowDelay = 100, ShowAlways = true };

        Controls.Add(MakeCaption("本机设备", 16, 12));

        var btnDetect = new Button { Text = "重新检测", Location = new Point(S(626), S(8)), Size = new Size(S(86), S(28)) };
        StyleSecondaryButton(btnDetect);
        btnDetect.Click += async (_, _) => await DetectLocalAndApplyAsync();
        Controls.Add(btnDetect);

        var btnSettings = new Button { Text = "设置", Location = new Point(S(718), S(8)), Size = new Size(S(64), S(28)) };
        StyleSecondaryButton(btnSettings);
        btnSettings.Click += (_, _) => ShowSettingsPage();
        Controls.Add(btnSettings);

        _btnUpdate = new Button { Text = "检查更新", Location = new Point(S(788), S(8)), Size = new Size(S(64), S(28)) };
        StyleSecondaryButton(_btnUpdate);
        _btnUpdate.Click += (_, _) => ShowUpdatePage();
        Controls.Add(_btnUpdate);

        var btnAbout = new Button { Text = "关于", Location = new Point(S(858), S(8)), Size = new Size(S(66), S(28)) };
        StyleSecondaryButton(btnAbout);
        btnAbout.Click += (_, _) => ShowAboutPage();
        Controls.Add(btnAbout);

        AddCard(16, 40, 386, "显卡", out _lblGpu);
        AddCard(410, 40, 252, "系统", out _lblOs);
        AddCard(670, 40, 254, "当前驱动", out _lblDriver);
        var divider1 = new Panel { Location = new Point(0, S(104)), Size = new Size(S(DesignWidth), 1), BackColor = LineColor };
        Controls.Add(divider1);

        Controls.Add(MakeCaption("手动选择", 16, 114));

        _cmbVendor = MakeCombo(16, 154, 82, ComboBoxStyle.DropDownList);
        AttachEllipsisCombo(_cmbVendor);
        _cmbVendor.Items.AddRange(new object[] { "NVIDIA", "AMD" });
        _cmbVendor.SelectedIndex = 0;
        _cmbVendor.SelectedIndexChanged += CmbVendor_SelectedIndexChanged;
        Controls.Add(MakeCaption("厂商", 16, 136));
        Controls.Add(_cmbVendor);

        _cmbCategory = MakeCombo(106, 154, 146, ComboBoxStyle.DropDownList);
        AttachEllipsisCombo(_cmbCategory);
        Controls.Add(MakeCaption("型号", 106, 136));
        Controls.Add(_cmbCategory);
        _cmbCategory.SelectedIndexChanged += CmbCategory_SelectedIndexChanged;

        _cmbSeries = MakeCombo(260, 154, 218, ComboBoxStyle.DropDownList);
        AttachEllipsisCombo(_cmbSeries);
        Controls.Add(MakeCaption("系列", 260, 136));
        Controls.Add(_cmbSeries);
        _cmbSeries.SelectedIndexChanged += CmbSeries_SelectedIndexChanged;

        _cmbModel = MakeCombo(486, 154, 208, ComboBoxStyle.DropDown);
        AttachEllipsisCombo(_cmbModel);
        GuardTypingCursor(_cmbModel);
        _cmbModel.TextUpdate += CmbModel_TextUpdate;
        _cmbModel.SelectionChangeCommitted += CmbModel_SelectionCommitted;
        _cmbModel.DropDownClosed += (_, _) => RestoreModelPool();
        _cmbModel.KeyDown += CmbModel_KeyDown;
        Controls.Add(MakeCaption("具体型号", 486, 136));
        Controls.Add(_cmbModel);

        _cmbOs = MakeCombo(702, 154, 222, ComboBoxStyle.DropDownList);
        AttachEllipsisCombo(_cmbOs);
        Controls.Add(MakeCaption("操作系统", 702, 136));
        Controls.Add(_cmbOs);

        _lblLangCaption = MakeCaption("语言", 16, 186);
        Controls.Add(_lblLangCaption);
        _cmbLang = MakeCombo(16, 204, 168, ComboBoxStyle.DropDownList);
        AttachEllipsisCombo(_cmbLang);
        Controls.Add(_cmbLang);

        _lblTypeCaption = MakeCaption("驱动类型", 192, 186);
        Controls.Add(_lblTypeCaption);
        _cmbType = MakeCombo(192, 204, 242, ComboBoxStyle.DropDownList);
        AttachEllipsisCombo(_cmbType);
        _cmbType.Items.AddRange(new object[] { "Game Ready", "Studio" });
        _cmbType.SelectedIndex = 0;
        Controls.Add(_cmbType);

        _lblDchCaption = MakeCaption("驱动制式", 442, 186);
        Controls.Add(_lblDchCaption);
        _cmbDch = MakeCombo(442, 204, 130, ComboBoxStyle.DropDownList);
        AttachEllipsisCombo(_cmbDch);
        _cmbDch.Items.AddRange(new object[] { "DCH", "标准版" });
        _cmbDch.SelectedIndex = 0;
        _dchInfo = new Label
        {
            Text = "ⓘ",
            AutoSize = true,
            Font = new Font("Segoe UI Symbol", 9.5F),
            ForeColor = Muted,
            BackColor = Color.Transparent,
            Location = new Point(S(442) + _lblDchCaption.PreferredWidth + S(4), S(184)),
        };
        _tips.SetToolTip(_dchInfo, DchNote);
        Controls.Add(_dchInfo);
        Controls.Add(_cmbDch);

        _btnQuery = new Button { Text = "查询历史版本", Location = new Point(S(808), S(240)), Size = new Size(S(116), S(30)) };
        _btnQuery.FlatStyle = FlatStyle.Flat;
        _btnQuery.FlatAppearance.BorderSize = 0;
        _btnQuery.BackColor = Brand;
        _btnQuery.ForeColor = Color.White;
        _btnQuery.FlatAppearance.MouseOverBackColor = BrandHover;
        _btnQuery.FlatAppearance.MouseDownBackColor = BrandDown;
        _btnQuery.Font = _boldFont;
        _btnQuery.Cursor = Cursors.Hand;
        _btnQuery.Click += async (_, _) => await QueryAsync();
        Controls.Add(_btnQuery);

        var divider2 = new Panel { Location = new Point(0, S(282)), Size = new Size(S(DesignWidth), 1), BackColor = LineColor };
        Controls.Add(divider2);

        Controls.Add(MakeCaption("查询结果", 16, 292));

        _txtVersion = new TextBox
        {
            Location = new Point(S(664), S(289)),
            Size = new Size(S(178), S(25)),
            PlaceholderText = "搜索版本…",
            BackColor = Theme.InputBack,
            ForeColor = Theme.Ink,
            BorderStyle = BorderStyle.FixedSingle,
        };
        GuardTypingCursor(_txtVersion);
        _txtVersion.TextChanged += (_, _) =>
        {
            if (_suppressFilter) return;
            _emptyMessage = "没有匹配的结果";
            ApplyFilterAndReset();
        };
        _txtVersion.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await ProbeVersionAsync();
        };
        Controls.Add(_txtVersion);

        _btnProbe = new Button
        {
            Text = "搜索",
            Location = new Point(S(848), S(288)),
            Size = new Size(S(76), S(26)),
            Font = _smallFont,
        };
        StyleSecondaryButton(_btnProbe);
        _btnProbe.Click += async (_, _) => await ProbeVersionAsync();
        _tips.SetToolTip(_btnProbe, "输入完整版本号（如 552.22）后点击或回车：\n列表中找不到时，按当前选择直接到 NVIDIA 服务器验证是否存在");
        _tips.SetToolTip(_txtVersion, "输入版本号过滤列表；输入完整版本号后回车可从 CDN 搜索该版本");
        Controls.Add(_btnProbe);

        _grid = BuildGrid();
        _grid.Location = new Point(S(16), S(318));
        _grid.Size = new Size(S(908), S(228));
        Controls.Add(_grid);

        var status = new StatusStrip
        {
            SizingGrip = false,
            AutoSize = false,
            Height = S(26),
            BackColor = Theme.Surface,
            Padding = new Padding(S(12), 0, S(8), 0),
        };
        _statusLabel = new ToolStripStatusLabel("就绪") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        _statusRight = new ToolStripStatusLabel("") { TextAlign = ContentAlignment.MiddleRight };
        _capsule = new DownloadCapsule(_scale, _smallFont) { Visible = false };
        _capsule.Click += (_, _) => ToggleQueuePopup();
        _capsuleHost = new ToolStripControlHost(_capsule)
        {
            AutoSize = false,
            Size = _capsule.Size,
            Margin = new Padding(S(6), 0, 0, 0),
            Visible = false,
        };
        status.Items.AddRange(new ToolStripItem[] { _statusLabel, _statusRight, _capsuleHost });
        Controls.Add(status);
        _tips.SetToolTip(_capsule, "点击查看下载队列");

        BuildSettingsPage();
        BuildAboutPage();
        BuildUpdatePage();
        BuildQueuePopup();
    }

    private static string AppVersion
    {
        get
        {
            var v = typeof(MainForm).Assembly.GetName().Version;
            return v == null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    private Label MakeCaption(string text, int x, int y) => new()
    {
        Text = text,
        Location = new Point(S(x), S(y)),
        AutoSize = true,
        Font = _smallFont,
        ForeColor = Muted,
        BackColor = Color.Transparent,
    };

    private ComboBox MakeCombo(int x, int y, int w, ComboBoxStyle style)
    {
        var combo = new ComboBox
        {
            Location = new Point(S(x), S(y)),
            Size = new Size(S(w), S(26)),
            DropDownStyle = style,
            Font = Font,
        };
        ApplyComboColors(combo);
        combo.DrawItem += (_, e) => DrawComboItem(combo, e);
        return combo;
    }

    private static void ApplyComboColors(ComboBox combo)
    {
        if (!Theme.IsDark)
        {
            combo.FlatStyle = FlatStyle.Standard;
            combo.DrawMode = DrawMode.Normal;
            combo.BackColor = Color.White;
            combo.ForeColor = Theme.Ink;
            return;
        }
        combo.FlatStyle = FlatStyle.Flat;
        combo.BackColor = Theme.Surface;
        combo.ForeColor = Theme.Ink;
        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.ItemHeight = Math.Max(16, combo.Font.Height + 4);
    }


    private static void DrawComboItem(ComboBox combo, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        var back = selected ? Theme.SelectionBack : Theme.Surface;
        var fore = selected ? Theme.Ink : Theme.Ink;
        using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, e.Bounds);
        var text = combo.GetItemText(combo.Items[e.Index]);
        TextRenderer.DrawText(e.Graphics, text, combo.Font, e.Bounds, fore,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    private readonly List<Panel> _deviceCards = new();

    private void AddCard(int x, int y, int w, string caption, out Label value)
    {
        var card = new Panel { Location = new Point(S(x), S(y)), Size = new Size(S(w), S(56)), BackColor = CardBack, Tag = "card" };
        _deviceCards.Add(card);
        var cap = new Label
        {
            Text = caption,
            Location = new Point(S(12), S(8)),
            AutoSize = true,
            Font = _smallFont,
            ForeColor = Muted,
            BackColor = Color.Transparent,
        };
        value = new Label
        {
            Text = "",
            Location = new Point(S(12), S(27)),
            Size = new Size(S(w - 24), S(22)),
            Font = _valueFont,
            ForeColor = Ink,
            AutoEllipsis = true,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        card.Controls.Add(cap);
        card.Controls.Add(value);
        Controls.Add(card);
    }

    private void AddLine(int y)
    {
        Controls.Add(new Panel
        {
            Location = new Point(0, S(y)),
            Size = new Size(S(DesignWidth), Math.Max(1, S(1))),
            BackColor = LineColor,
        });
    }

    private static void StyleSecondaryButton(Button b)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.BackColor = Theme.Surface;
        b.ForeColor = Theme.Ink;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.BorderColor = Theme.Border;
        b.FlatAppearance.MouseOverBackColor = Theme.HoverBack;
        b.FlatAppearance.MouseDownBackColor = Theme.DownBack;
        b.Cursor = Cursors.Hand;
        SetButtonKind(b, "secondary");
    }

    private static void StylePrimaryButton(Button b)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.BackColor = Theme.Accent;
        b.ForeColor = Color.White;
        b.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
        b.FlatAppearance.MouseDownBackColor = Theme.AccentDown;
        b.Cursor = Cursors.Hand;
        SetButtonKind(b, "accent");
    }

    private static void StyleAccentButton(Button b)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.BackColor = Theme.Accent;
        b.ForeColor = Color.White;
        b.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
        b.FlatAppearance.MouseDownBackColor = Theme.AccentDown;
        b.Cursor = Cursors.Hand;
        SetButtonKind(b, "accent");
    }

    private static void SetButtonKind(Button b, string kind) => b.Tag = "btn:" + kind;

    private static string? GetButtonKind(Button b) => b.Tag is string s && s.StartsWith("btn:") ? s[4..] : null;

    private DataGridView BuildGrid()
    {
        var grid = new DataGridView
        {
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AllowUserToResizeColumns = false,
            AllowUserToOrderColumns = false,
            AutoGenerateColumns = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Theme.Window,
            BorderStyle = BorderStyle.FixedSingle,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            RowHeadersVisible = false,
            ReadOnly = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            ScrollBars = ScrollBars.Vertical,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = S(34),
            GridColor = LineColor,
            Font = Font,
        };
        grid.RowTemplate.Height = S(32);

        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.Surface,
            ForeColor = Muted,
            Font = _smallFont,
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            SelectionBackColor = Theme.Surface,
        };
        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.Window,
            ForeColor = Ink,
            SelectionBackColor = Theme.SelectionBack,
            SelectionForeColor = Ink,
            Font = Font,
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            WrapMode = DataGridViewTriState.False,
        };

        grid.Columns.Add(MakeTextColumn("colVersion", "版本", 16));
        grid.Columns.Add(MakeTextColumn("colDate", "发布日期", 20));
        grid.Columns.Add(MakeTextColumn("colType", "类型", 28));
        grid.Columns.Add(MakeTextColumn("colSize", "大小", 14));
        grid.Columns.Add(MakeLinkColumn("colDetails", "详情", 11));
        grid.Columns.Add(MakeLinkColumn("colDownload", "下载", 11));

        grid.Scroll += (_, _) => TryLoadMore();
        grid.CellContentClick += Grid_CellContentClick;
        grid.DataError += (_, e) => e.ThrowException = false;
        return grid;
    }

    private static DataGridViewTextBoxColumn MakeTextColumn(string name, string header, int weight) => new()
    {
        Name = name,
        HeaderText = header,
        FillWeight = weight,
        SortMode = DataGridViewColumnSortMode.NotSortable,
        ReadOnly = true,
    };

    private static DataGridViewLinkColumn MakeLinkColumn(string name, string header, int weight) => new()
    {
        Name = name,
        HeaderText = header,
        FillWeight = weight,
        Text = header,
        UseColumnTextForLinkValue = true,
        TrackVisitedState = false,
        LinkColor = LinkColor,
        ActiveLinkColor = LinkColor,
        SortMode = DataGridViewColumnSortMode.NotSortable,
        ReadOnly = true,
    };

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        try
        {
            _uiTimer.Stop();
        }
        catch
        {
        }
        try
        {
            _downloads.Shutdown(keepFiles: _settings.OnCloseActiveDownloads == "pause");
        }
        catch
        {
        }
    }

    private void OnFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Escape) return;
        if (_settingsPage.Visible)
        {
            HideSettingsPage();
            e.Handled = true;
        }
        else if (_aboutPage.Visible)
        {
            HideAboutPage();
            e.Handled = true;
        }
        else if (_queueOpen)
        {
            HideQueuePopup();
            e.Handled = true;
        }
    }
}
