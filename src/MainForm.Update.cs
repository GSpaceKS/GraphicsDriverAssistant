using System.Diagnostics;

namespace GraphicsDriverAssistant;

public sealed partial class MainForm
{
    private const string UpdateReleasesUrl = "https://github.com/GSpaceKS/GraphicsDriverAssistant/releases";
    private const string UpdateTokenUrl = "https://github.com/settings/tokens";
    private const string UpdateRateLimitNote = "匿名访问 GitHub API 每小时限 60 次；填写令牌可提高限额。令牌只保存在本机。";

    private Panel _updatePage = null!;
    private Label _lblUpdateCurrent = null!;
    private Button _btnCheckUpdate = null!;
    private Label _lblUpdateLast = null!;
    private Panel _pnlUpdateResult = null!;
    private Label _lblUpdateTitle = null!;
    private Label _lblUpdateSummary = null!;
    private Button _btnUpdateDownload = null!;
    private Button _btnUpdateRelease = null!;
    private CheckBox _chkPreview = null!;
    private RadioButton _radBeta = null!;
    private RadioButton _radDev = null!;
    private Label _lblPreviewNote = null!;
    private TextBox _txtGithubToken = null!;
    private Button _btnTokenSave = null!;
    private Button _btnTokenClear = null!;
    private Button _btnTokenGet = null!;
    private Label _lblTokenNote = null!;
    private bool _updateResultHighlight;
    private DateTime? _lastUpdateCheck;
    private UpdateRelease? _latestRelease;
    private bool _checkingUpdate;
    private readonly HttpClient _updateHttp = new() { Timeout = TimeSpan.FromSeconds(20) };

    private void BuildUpdatePage()
    {
        _updatePage = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(S(DesignWidth), S(DesignHeight)),
            BackColor = Theme.Window,
            Visible = false,
        };

        var btnBack = new Button { Text = "← 返回", Location = new Point(S(16), S(12)), Size = new Size(S(82), S(28)) };
        StyleSecondaryButton(btnBack);
        btnBack.Font = _smallFont;
        btnBack.Click += (_, _) => HideUpdatePage();
        _updatePage.Controls.Add(btnBack);

        _updatePage.Controls.Add(new Label
        {
            Text = "更新",
            Location = new Point(S(110), S(11)),
            AutoSize = true,
            Font = _titleFont,
            ForeColor = Theme.Ink,
            BackColor = Color.Transparent,
        });
        AddPageLine(_updatePage, 52);

        // 检查更新卡片
        var checkCard = MakeCard(16, 64, DesignWidth - 32, 86);
        _updatePage.Controls.Add(checkCard);
        checkCard.Controls.Add(new Label
        {
            Text = "检查更新",
            Location = new Point(S(12), S(8)),
            AutoSize = true,
            Font = _boldFont,
            ForeColor = Theme.Ink,
            BackColor = Color.Transparent,
        });
        checkCard.Controls.Add(new Label
        {
            Text = "当前版本",
            Location = new Point(S(12), S(34)),
            AutoSize = true,
            Font = _smallFont,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
        });
        _lblUpdateCurrent = new Label
        {
            Text = "v" + AppVersion,
            Location = new Point(S(12) + S(64), S(31)),
            AutoSize = true,
            Font = _valueFont,
            ForeColor = Theme.Ink,
            BackColor = Color.Transparent,
        };
        checkCard.Controls.Add(_lblUpdateCurrent);
        _btnCheckUpdate = new Button { Text = "检查更新", Location = new Point(S(12) + S(150), S(31)), Size = new Size(S(96), S(26)) };
        StyleSecondaryButton(_btnCheckUpdate);
        _btnCheckUpdate.Font = _smallFont;
        _btnCheckUpdate.Click += async (_, _) => await CheckForUpdatesAsync();
        checkCard.Controls.Add(_btnCheckUpdate);
        _lblUpdateLast = new Label
        {
            Text = "尚未检查",
            Location = new Point(S(12), S(62)),
            AutoSize = true,
            Font = _smallFont,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
        };
        checkCard.Controls.Add(_lblUpdateLast);

        // 检查结果：始终显示的结果卡片（未检查时显示占位，检查后在同一位置更新）
        _updatePage.Controls.Add(MakeCaption("检查结果", 16, 160));
        _pnlUpdateResult = new Panel
        {
            Location = new Point(S(16), S(186)),
            Size = new Size(S(DesignWidth - 32), S(84)),
            BackColor = Theme.Card,
            Tag = "resultcard",
        };
        _pnlUpdateResult.Paint += (_, pe) =>
        {
            using var pen = new Pen(_updateResultHighlight ? (Theme.IsDark ? Color.FromArgb(0x2B, 0x3E, 0x52) : Theme.Border) : Theme.Border, 1f);
            pe.Graphics.DrawRectangle(pen, 0, 0, _pnlUpdateResult.Width - 1, _pnlUpdateResult.Height - 1);
        };
        _lblUpdateTitle = new Label
        {
            Location = new Point(S(12), S(14)),
            AutoSize = true,
            Font = _boldFont,
            ForeColor = Theme.IsDark ? Color.White : Theme.Ink,
            BackColor = Color.Transparent,
        };
        _pnlUpdateResult.Controls.Add(_lblUpdateTitle);
        _lblUpdateSummary = new Label
        {
            Location = new Point(S(12), S(46)),
            Size = new Size(S(DesignWidth - 32 - 240), S(28)),
            Font = _smallFont,
            ForeColor = Theme.IsDark ? Theme.Muted : Color.FromArgb(0x61, 0x61, 0x61),
            BackColor = Color.Transparent,
            AutoEllipsis = true,
        };
        _pnlUpdateResult.Controls.Add(_lblUpdateSummary);
        _btnUpdateDownload = new Button { Text = "下载", Location = new Point(S(DesignWidth - 32 - 12 - 76 - 12 - 86), S(24)), Size = new Size(S(86), S(28)) };
        StyleAccentButton(_btnUpdateDownload);
        _btnUpdateDownload.Font = _boldFont;
        _btnUpdateDownload.Click += (_, _) =>
        {
            if (_latestRelease == null) return;
            if (!string.IsNullOrWhiteSpace(_latestRelease.DownloadUrl)) OpenUrl(_latestRelease.DownloadUrl);
            else OpenUrl(string.IsNullOrWhiteSpace(_latestRelease.HtmlUrl) ? UpdateReleasesUrl : _latestRelease.HtmlUrl);
        };
        _pnlUpdateResult.Controls.Add(_btnUpdateDownload);
        _btnUpdateRelease = new Button { Text = "查看发布页", Location = new Point(S(DesignWidth - 32 - 12 - 86), S(24)), Size = new Size(S(86), S(28)) };
        StyleSecondaryButton(_btnUpdateRelease);
        _btnUpdateRelease.Font = _smallFont;
        _btnUpdateRelease.Click += (_, _) =>
        {
            var url = _latestRelease?.HtmlUrl;
            OpenUrl(string.IsNullOrWhiteSpace(url) ? UpdateReleasesUrl : url);
        };
        _pnlUpdateResult.Controls.Add(_btnUpdateRelease);
        _updatePage.Controls.Add(_pnlUpdateResult);


        // 预览版计划
        _updatePage.Controls.Add(MakeCaption("预览版计划", 16, 296));
        var previewCard = MakeCard(16, 318, DesignWidth - 32, 118);
        _updatePage.Controls.Add(previewCard);
        _chkPreview = new CheckBox
        {
            Text = "加入预览版计划",
            Location = new Point(S(12), S(8)),
            AutoSize = true,
            Font = _boldFont,
            ForeColor = Theme.Ink,
            BackColor = Color.Transparent,
        };
        _chkPreview.CheckedChanged += (_, _) =>
        {
            _radBeta.Enabled = _chkPreview.Checked;
            _radDev.Enabled = _chkPreview.Checked;
        };
        previewCard.Controls.Add(_chkPreview);
        _radBeta = new RadioButton
        {
            Text = "Beta（较稳定，更新稍晚）",
            Location = new Point(S(36), S(34)),
            AutoSize = true,
            Font = Font,
            ForeColor = Theme.Ink,
            BackColor = Color.Transparent,
        };
        _radDev = new RadioButton
        {
            Text = "Dev（最新，可能有 bug）",
            Location = new Point(S(36) + S(190), S(34)),
            AutoSize = true,
            Font = Font,
            ForeColor = Theme.Ink,
            BackColor = Color.Transparent,
        };
        previewCard.Controls.Add(_radBeta);
        previewCard.Controls.Add(_radDev);
        _lblPreviewNote = new Label
        {
            Text = "未加入预览版计划时，只接收正式版更新。",
            Location = new Point(S(36), S(62)),
            AutoSize = true,
            Font = _smallFont,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
        };
        previewCard.Controls.Add(_lblPreviewNote);

        // GitHub 令牌
        _updatePage.Controls.Add(MakeCaption("GitHub 令牌（可选）", 16, 448));
        _txtGithubToken = new TextBox
        {
            Location = new Point(S(16), S(470)),
            Size = new Size(S(520), S(26)),
            UseSystemPasswordChar = true,
            Font = Font,
            BackColor = Theme.InputBack,
            ForeColor = Theme.Ink,
            BorderStyle = BorderStyle.FixedSingle,
        };
        _updatePage.Controls.Add(_txtGithubToken);
        _btnTokenSave = new Button { Text = "保存", Location = new Point(S(548), S(470)), Size = new Size(S(66), S(26)) };
        StyleSecondaryButton(_btnTokenSave);
        _btnTokenSave.Font = _smallFont;
        _btnTokenSave.Click += (_, _) =>
        {
            _settings.GitHubToken = _txtGithubToken.Text.Trim();
            _settings.Save();
            SetUpdateTokenMessage("令牌已保存到本机");
        };
        _updatePage.Controls.Add(_btnTokenSave);
        _btnTokenClear = new Button { Text = "清除", Location = new Point(S(620), S(470)), Size = new Size(S(66), S(26)) };
        StyleSecondaryButton(_btnTokenClear);
        _btnTokenClear.Font = _smallFont;
        _btnTokenClear.Click += (_, _) =>
        {
            _txtGithubToken.Text = "";
            _settings.GitHubToken = "";
            _settings.Save();
            SetUpdateTokenMessage("令牌已清除");
        };
        _updatePage.Controls.Add(_btnTokenClear);
        _btnTokenGet = new Button { Text = "获取令牌…", Location = new Point(S(692), S(470)), Size = new Size(S(96), S(26)) };
        StyleSecondaryButton(_btnTokenGet);
        _btnTokenGet.Font = _smallFont;
        _btnTokenGet.Click += (_, _) => OpenUrl(UpdateTokenUrl);
        _updatePage.Controls.Add(_btnTokenGet);
        _lblTokenNote = new Label
        {
            Text = UpdateRateLimitNote,
            Location = new Point(S(16), S(504)),
            AutoSize = true,
            Font = _smallFont,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
        };
        _updatePage.Controls.Add(_lblTokenNote);

        Controls.Add(_updatePage);
    }

    private void FillUpdateUi()
    {
        _lblUpdateCurrent.Text = "v" + AppVersion;
        _latestRelease = null;
        _chkPreview.Checked = _settings.UpdateIncludePrerelease;
        _radBeta.Checked = _settings.UpdateChannel == "beta";
        _radDev.Checked = _settings.UpdateChannel != "beta";
        _radBeta.Enabled = _settings.UpdateIncludePrerelease;
        _radDev.Enabled = _settings.UpdateIncludePrerelease;
        _txtGithubToken.Text = _settings.GitHubToken;
        _lblUpdateLast.Text = _lastUpdateCheck.HasValue
            ? "上次检查：" + _lastUpdateCheck.Value.ToString("yyyy-MM-dd HH:mm")
            : "尚未检查";
        ShowUpdateResultPlaceholder("尚未检查更新");
    }

    private void SaveUpdateSettings()
    {
        _settings.UpdateIncludePrerelease = _chkPreview.Checked;
        _settings.UpdateChannel = _radBeta.Checked ? "beta" : "dev";
        _settings.Save();
    }

    private void SetUpdateTokenMessage(string text)
    {
        _lblUpdateLast.Text = text;
    }

    private void ShowUpdateResultPlaceholder(string title)
    {
        _updateResultHighlight = false;
        _pnlUpdateResult.BackColor = Theme.Card;
        _lblUpdateTitle.ForeColor = Theme.IsDark ? Color.White : Theme.Ink;
        _lblUpdateTitle.Text = title;
        _lblUpdateSummary.ForeColor = Theme.IsDark ? Theme.Muted : Color.FromArgb(0x61, 0x61, 0x61);
        _lblUpdateSummary.Text = "";
        _btnUpdateDownload.Visible = false;
        _btnUpdateRelease.Visible = false;
        _pnlUpdateResult.Invalidate();
    }

    private void ShowUpdateResultFound(UpdateRelease release)
    {
        _latestRelease = release;
        _updateResultHighlight = true;
        _pnlUpdateResult.BackColor = Theme.IsDark ? Color.FromArgb(0x1A, 0x2A, 0x3A) : Color.FromArgb(0xF0, 0xF6, 0xFC);
        _lblUpdateTitle.ForeColor = Theme.IsDark ? Color.White : Theme.Ink;
        var channelLabel = release.Channel == "dev" ? "Dev" : release.Channel == "beta" ? "Beta" : "正式版";
        _lblUpdateTitle.Text = $"发现新版本 v{release.Version}  {channelLabel}";
        _lblUpdateSummary.Text = (release.PublishedAt.Length > 0 ? "发布日期 " + release.PublishedAt + " · " : "") + release.Summary;
        _btnUpdateDownload.Visible = true;
        _btnUpdateRelease.Visible = true;
        _pnlUpdateResult.Invalidate();
    }

    private void ShowUpdateResultError(string message)
    {
        _updateResultHighlight = false;
        _pnlUpdateResult.BackColor = Theme.Card;
        _lblUpdateTitle.ForeColor = Theme.Error;
        _lblUpdateTitle.Text = "检查失败";
        _lblUpdateSummary.Text = message;
        _lblUpdateSummary.ForeColor = Theme.Error;
        _btnUpdateDownload.Visible = false;
        _btnUpdateRelease.Visible = false;
        _pnlUpdateResult.Invalidate();
    }

    private async Task CheckForUpdatesAsync()
    {
        if (_checkingUpdate) return;
        _checkingUpdate = true;
        SaveUpdateSettings();
        _btnCheckUpdate.Enabled = false;
        _btnCheckUpdate.Text = "检查中…";
        _latestRelease = null;
        _lblUpdateSummary.ForeColor = Theme.IsDark ? Theme.Muted : Color.FromArgb(0x61, 0x61, 0x61);
        ShowUpdateResultPlaceholder("正在检查更新…");
        try
        {
            var releases = await UpdateService.FetchAsync(_updateHttp, _settings.GitHubToken, CancellationToken.None);
            _lastUpdateCheck = DateTime.Now;
            _lblUpdateLast.Text = "上次检查：" + _lastUpdateCheck.Value.ToString("yyyy-MM-dd HH:mm");
            var best = UpdateService.PickNewer(releases, AppVersion, _settings.UpdateIncludePrerelease, _settings.UpdateChannel);
            if (best == null)
            {
                _lblUpdateSummary.ForeColor = Theme.IsDark ? Theme.Muted : Color.FromArgb(0x61, 0x61, 0x61);
                ShowUpdateResultPlaceholder("已是最新版本");
            }
            else
            {
                _lblUpdateSummary.ForeColor = Theme.IsDark ? Theme.Muted : Color.FromArgb(0x61, 0x61, 0x61);
                ShowUpdateResultFound(best);
            }
        }
        catch (Exception ex)
        {
            ShowUpdateResultError(ex.Message);
        }
        finally
        {
            _checkingUpdate = false;
            _btnCheckUpdate.Enabled = true;
            _btnCheckUpdate.Text = "检查更新";
        }
    }

    private void ShowUpdatePage()
    {
        if (_queuePopup.Visible) HideQueuePopup();
        FillUpdateUi();
        _settingsPage.Visible = false;
        _aboutPage.Visible = false;
        _updatePage.Visible = true;
        _updatePage.BringToFront();
    }

    private void HideUpdatePage()
    {
        _updatePage.Visible = false;
        UpdateDownloadUi();
    }

    private void ApplyTitleBarTheme()
    {
        try
        {
            if (!IsHandleCreated) return;
            var useDark = Theme.IsDark ? 1 : 0;
            DwmSetWindowAttribute(Handle, 20, ref useDark, sizeof(int));
            DwmSetWindowAttribute(Handle, 19, ref useDark, sizeof(int));
        }
        catch
        {
        }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnThemeChanged(sender, e)));
            return;
        }
        ApplyThemeToUi();
    }

    private void ApplyThemeToUi()
    {
        SuspendLayout();
        ApplyTitleBarTheme();
        BackColor = Theme.Window;
        ForeColor = Theme.Ink;
        ApplyThemeRecursive(this);
        ResumeLayout(true);
        Invalidate(true);
        Refresh();
    }

    private void ApplyThemeRecursive(Control root)
    {
        foreach (Control child in root.Controls)
        {
            switch (child)
            {
                case StatusStrip ss:
                    ss.BackColor = Theme.Surface;
                    ss.ForeColor = Theme.Muted;
                    foreach (ToolStripItem item in ss.Items)
                    {
                        item.ForeColor = Theme.Muted;
                    }
                    break;
                case DataGridView grid:
                    StyleGridForTheme(grid);
                    break;
                case TextBoxBase text:
                    text.BackColor = Theme.InputBack;
                    text.ForeColor = Theme.Ink;
                    break;
                case ComboBox combo:
                    ApplyComboColors(combo);
                    combo.Invalidate();
                    break;
                case Button button:
                    StyleButtonForTheme(button);
                    break;
                case LinkLabel link:
                    link.LinkColor = Theme.LinkColor;
                    link.ActiveLinkColor = Theme.LinkColor;
                    link.VisitedLinkColor = Theme.LinkColor;
                    link.ForeColor = Theme.LinkColor;
                    break;
                case PictureBox pic when pic.Tag is string t && t == "githubIcon":
                    pic.Image = LoadGithubIcon();
                    break;
                case CheckBox check:
                    check.ForeColor = Theme.Ink;
                    break;
                case RadioButton radio:
                    radio.ForeColor = Theme.Ink;
                    break;
                case FlatProgressBar bar:
                    bar.TrackColor = Theme.QueueTrack;
                    bar.FillColor = Theme.Accent;
                    break;
                case ToggleSwitch toggle:
                    toggle.BackColor = Theme.Window;
                    break;
                case DownloadCapsule capsule:
                    capsule.BackColor = Theme.Surface;
                    break;
                case Panel panel:
                    if (ReferenceEquals(panel, _settingsPage) || ReferenceEquals(panel, _aboutPage) || ReferenceEquals(panel, _updatePage))
                        panel.BackColor = Theme.Window;
                    else if (ReferenceEquals(panel, _queuePopup) || ReferenceEquals(panel, _queueBody))
                        panel.BackColor = Theme.Window;
                    else if (ReferenceEquals(panel, _queueHeader))
                        panel.BackColor = Theme.Card;
                    else if (ReferenceEquals(panel, _pnlUpdateResult))
                        panel.BackColor = _updateResultHighlight
                            ? (Theme.IsDark ? Color.FromArgb(0x1A, 0x2A, 0x3A) : Color.FromArgb(0xF0, 0xF6, 0xFC))
                            : Theme.Card;
                    else if (panel.Tag as string == "card")
                        panel.BackColor = Theme.Card;
                    else if (panel.Height == S(1))
                        panel.BackColor = Theme.GridLine;
                    else if (_queueRows.Values.Any(r => ReferenceEquals(r.Root, panel)))
                        panel.BackColor = Theme.Window;
                    else
                        panel.BackColor = Theme.Window;
                    panel.Invalidate();
                    break;
                case Label label:
                    RecolorLabel(label);
                    break;
            }
            if (child.HasChildren)
                ApplyThemeRecursive(child);
        }
    }


    private static void RecolorLabel(Label label)
    {
        var c = label.ForeColor;
        if (label.Tag as string == "muted" || Near(c, Theme.LightMuted) || Near(c, Theme.DarkMuted))
        {
            label.ForeColor = Theme.Muted;
            return;
        }
        if (Near(c, Theme.LightText) || Near(c, Theme.DarkText))
        {
            label.ForeColor = Theme.Ink;
            return;
        }
    }

    private static bool Near(Color a, Color b)
    {
        if (a.A != b.A) return false;
        return Math.Abs(a.R - b.R) <= 3 && Math.Abs(a.G - b.G) <= 3 && Math.Abs(a.B - b.B) <= 3;
    }

    private void StyleButtonForTheme(Button button)
    {
        if (ReferenceEquals(button, _btnQuery))
        {
            ApplyVendorButtonColors();
            return;
        }
        if (button.FlatStyle != FlatStyle.Flat)
            button.FlatStyle = FlatStyle.Flat;
        var kind = GetButtonKind(button) ?? "secondary";
        if (kind == "accent")
        {
            button.BackColor = Theme.Accent;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.BorderColor = Theme.Accent;
            button.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
            button.FlatAppearance.MouseDownBackColor = Theme.AccentDown;
        }
        else
        {
            button.BackColor = Theme.Surface;
            button.ForeColor = Theme.Ink;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = Theme.Border;
            button.FlatAppearance.MouseOverBackColor = Theme.HoverBack;
            button.FlatAppearance.MouseDownBackColor = Theme.DownBack;
        }
        button.Invalidate();
    }

    private void ApplyVendorButtonColors(Button? button = null)
    {
        var b = button ?? _btnQuery;
        if (_vendor == VendorKind.Amd)
        {
            b.BackColor = AmdRed;
            b.FlatAppearance.MouseOverBackColor = AmdRedHover;
            b.FlatAppearance.MouseDownBackColor = AmdRedDown;
        }
        else
        {
            b.BackColor = Brand;
            b.FlatAppearance.MouseOverBackColor = BrandHover;
            b.FlatAppearance.MouseDownBackColor = BrandDown;
        }
        b.ForeColor = Color.White;
        b.FlatAppearance.BorderSize = 0;
    }

    private void StyleGridForTheme(DataGridView grid)
    {
        grid.BackgroundColor = Theme.Window;
        grid.GridColor = Theme.GridLine;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Surface;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Surface;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Muted;
        grid.DefaultCellStyle.BackColor = Theme.Window;
        grid.DefaultCellStyle.ForeColor = Theme.Ink;
        grid.DefaultCellStyle.SelectionBackColor = Theme.SelectionBack;
        grid.DefaultCellStyle.SelectionForeColor = Theme.Ink;
        foreach (DataGridViewColumn col in grid.Columns)
        {
            if (col is DataGridViewLinkColumn link)
            {
                link.LinkColor = Theme.LinkColor;
                link.ActiveLinkColor = Theme.LinkColor;
                link.VisitedLinkColor = Theme.LinkColor;
            }
        }
        foreach (DataGridViewRow row in grid.Rows)
        {
            var isMessage = row.Tag == null;
            row.DefaultCellStyle.BackColor = Theme.Window;
            row.DefaultCellStyle.ForeColor = isMessage ? Theme.Muted : Theme.Ink;
            row.DefaultCellStyle.SelectionBackColor = isMessage ? Theme.Window : Theme.SelectionBack;
            row.DefaultCellStyle.SelectionForeColor = isMessage ? Theme.Muted : Theme.Ink;
            foreach (DataGridViewCell cell in row.Cells)
            {
                if (cell is DataGridViewLinkCell) continue;
                var dim = isMessage || (row.Tag is DriverEntry d &&
                    ((cell.ColumnIndex == 4 && d.DetailsUrl.Length == 0) ||
                     (cell.ColumnIndex == 5 && d.Url.Length == 0)));
                cell.Style.ForeColor = dim ? Theme.Muted : Theme.Ink;
                cell.Style.SelectionForeColor = dim ? Theme.Muted : Theme.Ink;
            }
        }
        grid.Invalidate();
    }

    private Panel MakeCard(int x, int y, int w, int h)
    {
        var card = new Panel
        {
            Location = new Point(S(x), S(y)),
            Size = new Size(S(w), S(h)),
            BackColor = Theme.Card,
            Tag = "card",
        };
        card.Paint += (_, pe) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            pe.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        return card;
    }


}