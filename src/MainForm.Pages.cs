using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace GraphicsDriverAssistant;

public sealed partial class MainForm
{
    private void AddPageLine(Control parent, int y, int x = 16, int w = DesignWidth - 32)
    {
        parent.Controls.Add(new Panel
        {
            Location = new Point(S(x), S(y)),
            Size = new Size(S(w), Math.Max(1, S(1))),
            BackColor = LineColor,
        });
    }

    private void AddSettingRow(Control parent, int y, string title, string? subtitle, Control control)
    {
        var lbl = new Label
        {
            Text = title,
            Location = new Point(S(24), S(y + (subtitle == null ? 10 : 6))),
            AutoSize = true,
            Font = Font,
            ForeColor = Ink,
            BackColor = Color.Transparent,
        };
        parent.Controls.Add(lbl);
        if (subtitle != null)
        {
            parent.Controls.Add(new Label
            {
                Text = subtitle,
                Location = new Point(S(24), S(y + 25)),
                AutoSize = true,
                Font = _smallFont,
                ForeColor = Muted,
                BackColor = Color.Transparent,
            });
        }
        control.Location = new Point(S(640), S(y + 10));
        control.Size = new Size(S(284), S(26));
        parent.Controls.Add(control);
    }

    private void BuildSettingsPage()
    {
        _settingsPage = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(S(DesignWidth), S(DesignHeight)),
            BackColor = Theme.Window,
            Visible = false,
        };

        var btnBack = new Button { Text = "← 返回", Location = new Point(S(16), S(12)), Size = new Size(S(82), S(28)) };
        StyleSecondaryButton(btnBack);
        btnBack.Font = _smallFont;
        btnBack.Click += (_, _) => HideSettingsPage();
        _settingsPage.Controls.Add(btnBack);

        _settingsPage.Controls.Add(new Label
        {
            Text = "设置",
            Location = new Point(S(110), S(11)),
            AutoSize = true,
            Font = _titleFont,
            ForeColor = Ink,
            BackColor = Color.Transparent,
        });
        AddPageLine(_settingsPage, 52);
        _settingsPage.Controls.Add(MakeCaption("下载", 16, 64));

        var rowY = 88;
        const int rowH = 48;

        _settingsPage.Controls.Add(MakeCaption("外观", 16, rowY - 8));
        _cmbTheme = MakeCombo(640, 0, 284, ComboBoxStyle.DropDownList);
        _cmbTheme.Items.AddRange(new object[] { "跟随系统", "浅色", "深色" });
        AddSettingRow(_settingsPage, rowY, "主题", "选择界面的显示风格", _cmbTheme);
        AddPageLine(_settingsPage, rowY + 46);
        rowY += rowH;

        _cmbMaxParallel = MakeCombo(640, 0, 284, ComboBoxStyle.DropDownList);
        _cmbMaxParallel.Items.AddRange(new object[] { "1 个", "2 个", "3 个", "4 个" });
        AddSettingRow(_settingsPage, rowY, "同时下载任务数", null, _cmbMaxParallel);
        AddPageLine(_settingsPage, rowY + 46);
        rowY += rowH;

        _cmbThreads = MakeCombo(640, 0, 284, ComboBoxStyle.DropDownList);
        _cmbThreads.Items.AddRange(new object[] { "1 线程", "2 线程", "4 线程", "8 线程" });
        AddSettingRow(_settingsPage, rowY, "单任务线程数", "每个下载任务的分段并行连接数", _cmbThreads);
        AddPageLine(_settingsPage, rowY + 46);
        rowY += rowH;

        _settingsPage.Controls.Add(new Label
        {
            Text = "默认下载目录",
            Location = new Point(S(24), S(rowY + 10)),
            AutoSize = true,
            Font = Font,
            ForeColor = Ink,
            BackColor = Color.Transparent,
        });
        _txtDownloadDir = new TextBox
        {
            Location = new Point(S(456), S(rowY + 10)),
            Size = new Size(S(350), S(25)),
            ReadOnly = true,
            BackColor = Theme.InputBack,
            ForeColor = Theme.Ink,
            Font = Font,
        };
        _settingsPage.Controls.Add(_txtDownloadDir);
        var btnChooseDir = new Button { Text = "更改…", Location = new Point(S(812), S(rowY + 9)), Size = new Size(S(112), S(27)) };
        StyleSecondaryButton(btnChooseDir);
        btnChooseDir.Font = _smallFont;
        btnChooseDir.Click += (_, _) => ChooseDownloadDir();
        _settingsPage.Controls.Add(btnChooseDir);
        AddPageLine(_settingsPage, rowY + 46);
        rowY += rowH;

        _cmbOnClose = MakeCombo(640, 0, 284, ComboBoxStyle.DropDownList);
        _cmbOnClose.Items.AddRange(new object[] { "暂停并保留", "直接取消" });
        AddSettingRow(_settingsPage, rowY, "关闭窗口时仍有下载", "暂停：下次启动可继续；取消：删除临时文件", _cmbOnClose);
        AddPageLine(_settingsPage, rowY + 46);
        rowY += rowH;

        _settingsPage.Controls.Add(new Label
        {
            Text = "下载完成后打开所在文件夹",
            Location = new Point(S(24), S(rowY + 10)),
            AutoSize = true,
            Font = Font,
            ForeColor = Ink,
            BackColor = Color.Transparent,
        });
        _chkOpenFolder = new ToggleSwitch
        {
            Location = new Point(S(886), S(rowY + 12)),
            Size = new Size(S(38), S(20)),
        };
        _settingsPage.Controls.Add(_chkOpenFolder);
        AddPageLine(_settingsPage, rowY + 46);
        rowY += rowH;

        _settingsPage.Controls.Add(MakeCaption("查询与缓存", 16, rowY + 10));
        rowY += 26;

        _settingsPage.Controls.Add(new Label
        {
            Text = "型号目录缓存",
            Location = new Point(S(24), S(rowY + 6)),
            AutoSize = true,
            Font = Font,
            ForeColor = Ink,
            BackColor = Color.Transparent,
        });
        _lblCatalogInfo = new Label
        {
            Text = "7 天后启动时自动更新（按当前厂商刷新）",
            Location = new Point(S(24), S(rowY + 25)),
            AutoSize = true,
            Font = _smallFont,
            ForeColor = Muted,
            BackColor = Color.Transparent,
        };
        _settingsPage.Controls.Add(_lblCatalogInfo);
        _btnRefreshCatalog = new Button { Text = "立即刷新", Location = new Point(S(794), S(rowY + 9)), Size = new Size(S(130), S(28)) };
        StyleSecondaryButton(_btnRefreshCatalog);
        _btnRefreshCatalog.Font = _smallFont;
        _btnRefreshCatalog.Click += RefreshCatalog_Click;
        _settingsPage.Controls.Add(_btnRefreshCatalog);
        AddPageLine(_settingsPage, rowY + 48);

        AddPageLine(_settingsPage, 520);

        var btnReset = new Button { Text = "恢复默认", Location = new Point(S(16), S(536)), Size = new Size(S(100), S(30)) };
        StyleSecondaryButton(btnReset);
        btnReset.Font = _smallFont;
        btnReset.Click += (_, _) => FillSettingsUi(AppSettings.Default());
        _settingsPage.Controls.Add(btnReset);

        var btnCancel = new Button { Text = "取消", Location = new Point(S(738), S(536)), Size = new Size(S(80), S(30)) };
        StyleSecondaryButton(btnCancel);
        btnCancel.Font = _smallFont;
        btnCancel.Click += (_, _) => HideSettingsPage();
        _settingsPage.Controls.Add(btnCancel);

        var btnSave = new Button { Text = "保存", Location = new Point(S(824), S(536)), Size = new Size(S(100), S(30)) };
        StylePrimaryButton(btnSave);
        btnSave.Font = _boldFont;
        btnSave.Click += (_, _) => SaveSettingsFromUi();
        _settingsPage.Controls.Add(btnSave);

        Controls.Add(_settingsPage);
    }

    private void FillSettingsUi(AppSettings s)
    {
        _cmbTheme.SelectedIndex = Theme.Parse(s.Theme) switch
        {
            AppTheme.Light => 1,
            AppTheme.Dark => 2,
            _ => 0,
        };
        _cmbMaxParallel.SelectedIndex = Math.Clamp(s.MaxParallelDownloads, 1, 4) - 1;
        _cmbThreads.SelectedIndex = s.ThreadsPerDownload switch
        {
            1 => 0,
            2 => 1,
            4 => 2,
            8 => 3,
            _ => 2,
        };
        _cmbOnClose.SelectedIndex = s.OnCloseActiveDownloads == "cancel" ? 1 : 0;
        _txtDownloadDir.Text = s.DownloadDirectory;
        _chkOpenFolder.Checked = s.OpenFolderWhenDone;
        _lblCatalogInfo.Text = "7 天后启动时自动更新（按当前厂商刷新）";
    }

    private void SaveSettingsFromUi()
    {
        var newTheme = _cmbTheme.SelectedIndex switch
        {
            1 => "light",
            2 => "dark",
            _ => "system",
        };
        _settings.Theme = newTheme;
        Theme.Apply(newTheme);
        _settings.MaxParallelDownloads = _cmbMaxParallel.SelectedIndex + 1;
        _settings.ThreadsPerDownload = _cmbThreads.SelectedIndex switch
        {
            0 => 1,
            1 => 2,
            2 => 4,
            3 => 8,
            _ => 4,
        };
        _settings.OnCloseActiveDownloads = _cmbOnClose.SelectedIndex == 1 ? "cancel" : "pause";
        var dir = _txtDownloadDir.Text.Trim();
        _settings.DownloadDirectory = dir.Length > 0 ? dir : AppSettings.DefaultDownloadDirectory;
        _settings.OpenFolderWhenDone = _chkOpenFolder.Checked;
        _settings.Normalize();
        _settings.Save();
        Theme.Apply(_settings.Theme);
        _downloads.ApplySettings(_settings.MaxParallelDownloads, _settings.ThreadsPerDownload);
        HideSettingsPage();
        SetStatus("设置已保存");
    }

    private void ChooseDownloadDir()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "选择默认下载目录",
            ShowNewFolderButton = true,
            SelectedPath = Directory.Exists(_txtDownloadDir.Text) ? _txtDownloadDir.Text : _settings.DownloadDirectory,
        };
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _txtDownloadDir.Text = dlg.SelectedPath;
        }
    }

    private async void RefreshCatalog_Click(object? sender, EventArgs e)
    {
        if (!_btnRefreshCatalog.Enabled) return;
        _btnRefreshCatalog.Enabled = false;
        _btnRefreshCatalog.Text = "刷新中…";
        _lblCatalogInfo.Text = "正在更新型号目录…";
        try
        {
            if (_vendor == VendorKind.Amd)
            {
                _amdCatalog = await LoadAmdCatalogAsync(forceRefresh: true);
                if (_vendor == VendorKind.Amd)
                {
                    var state = CaptureVendorState();
                    _catalog = _amdCatalog;
                    ResetResultsForVendor();
                    _vendorStates[VendorKind.Amd] = state;
                    await RestoreVendorStateAsync(VendorKind.Amd);
                }
            }
            else
            {
                _nvidiaCatalog = await LoadNvidiaCatalogAsync(forceRefresh: true);
                if (_vendor == VendorKind.Nvidia)
                {
                    var state = CaptureVendorState();
                    _catalog = _nvidiaCatalog;
                    var langId = SelectedId(_cmbLang);
                    RunMenuUpdate(() => ReloadLanguages(_nvidiaCatalog, langId));
                    ResetResultsForVendor();
                    _vendorStates[VendorKind.Nvidia] = state;
                    await RestoreVendorStateAsync(VendorKind.Nvidia);
                    DetectLocal();
                }
            }
            _lblCatalogInfo.Text = "已刷新";
        }
        catch (Exception ex)
        {
            _lblCatalogInfo.Text = "刷新失败";
            MessageBox.Show(this, "刷新型号目录失败：" + ex.Message, AppTitle,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _btnRefreshCatalog.Enabled = true;
            _btnRefreshCatalog.Text = "立即刷新";
        }
    }

    private void ShowSettingsPage()
    {
        if (_queuePopup.Visible) HideQueuePopup();
        FillSettingsUi(_settings);
        _aboutPage.Visible = false;
        _settingsPage.Visible = true;
        _settingsPage.BringToFront();
    }

    private void HideSettingsPage()
    {
        _settingsPage.Visible = false;
        UpdateDownloadUi();
    }

    private static Image? LoadGithubIcon()
    {
        try
        {
            var name = Theme.IsDark ? "github_dark.png" : "github_light.png";
            using var s = typeof(MainForm).Assembly.GetManifestResourceStream(name);
            if (s == null) return null;
            using var bmp = new Bitmap(s);
            return new Bitmap(bmp, new Size(40, 40));
        }
        catch
        {
            return null;
        }
    }
    private void BuildAboutPage()
    {
        _aboutPage = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(S(DesignWidth), S(DesignHeight)),
            BackColor = Theme.Window,
            Visible = false,
        };

        try
        {
            using var s = typeof(MainForm).Assembly.GetManifestResourceStream("app.ico");
            if (s != null)
            {
                using var ic = new Icon(s, new Size(S(72), S(72)));
                _aboutPage.Controls.Add(new PictureBox
                {
                    Image = ic.ToBitmap(),
                    Location = new Point(S((DesignWidth - 72) / 2), S(120)),
                    Size = new Size(S(72), S(72)),
                    SizeMode = PictureBoxSizeMode.Zoom,
                    BackColor = Color.Transparent,
                });
            }
        }
        catch
        {
        }

        _aboutPage.Controls.Add(new Label
        {
            Text = AppTitle,
            Location = new Point(S(270), S(206)),
            Size = new Size(S(400), S(30)),
            Font = _titleFont,
            ForeColor = Theme.Ink,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Transparent,
        });
        _aboutPage.Controls.Add(new Label
        {
            Text = "版本 " + AppVersion,
            Location = new Point(S(270), S(238)),
            Size = new Size(S(400), S(20)),
            Font = _smallFont,
            ForeColor = Theme.Muted,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Transparent,
        });

        var linkRow = new Panel
        {
            Location = new Point(S(350), S(290)),
            Size = new Size(S(240), S(30)),
            BackColor = Color.Transparent,
        };
        try
        {
            var ghIcon = new PictureBox
            {
                Location = new Point(S(38), S(5)),
                Size = new Size(S(20), S(20)),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
                Tag = "githubIcon",
            };
            ghIcon.Image = LoadGithubIcon();
            ghIcon.Click += (_, _) => OpenUrl(RepoUrl);
            linkRow.Controls.Add(ghIcon);
        }
        catch
        {
        }
        var repoLink = new LinkLabel
        {
            Text = "在 GitHub 上查看源码",
            Location = new Point(S(64), S(4)),
            AutoSize = true,
            Font = Font,
            LinkBehavior = LinkBehavior.HoverUnderline,
            LinkColor = Theme.LinkColor,
            ActiveLinkColor = Theme.LinkColor,
            VisitedLinkColor = Theme.LinkColor,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand,
            TabStop = false,
        };
        repoLink.LinkClicked += (_, _) => OpenUrl(RepoUrl);
        linkRow.Controls.Add(repoLink);
        _aboutPage.Controls.Add(linkRow);

        var btnClose = new Button
        {
            Text = "关闭",
            Location = new Point(S((DesignWidth - 88) / 2), S(336)),
            Size = new Size(S(88), S(30)),
        };
        StyleSecondaryButton(btnClose);
        btnClose.Font = _smallFont;
        btnClose.Click += (_, _) => HideAboutPage();
        _aboutPage.Controls.Add(btnClose);

        Controls.Add(_aboutPage);
    }
    private void ShowAboutPage()
    {
        if (_queuePopup.Visible) HideQueuePopup();
        _settingsPage.Visible = false;
        _aboutPage.Visible = true;
        _aboutPage.BringToFront();
    }

    private void HideAboutPage()
    {
        _aboutPage.Visible = false;
        UpdateDownloadUi();
    }
}