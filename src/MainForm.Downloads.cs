using System.Diagnostics;

namespace GraphicsDriverAssistant;

public sealed partial class MainForm
{
    private void BuildQueuePopup()
    {
        _queuePopup = new Panel
        {
            BackColor = Theme.Window,
            Visible = false,
            BorderStyle = BorderStyle.FixedSingle,
        };

        _queueHeader = new Panel { Location = new Point(0, 0), BackColor = CardBack };
        _queueHeader.Controls.Add(new Label
        {
            Text = "下载队列",
            Location = new Point(S(12), S(10)),
            AutoSize = true,
            Font = _boldFont,
            ForeColor = Ink,
            BackColor = Color.Transparent,
        });
        _queueHeaderCount = new Label
        {
            Text = "",
            Location = new Point(S(78), S(12)),
            AutoSize = true,
            Font = _smallFont,
            ForeColor = Muted,
            BackColor = Color.Transparent,
        };
        _queueHeader.Controls.Add(_queueHeaderCount);

        _btnQueueCollapse = new Button { Text = "收起", Location = new Point(S(394), S(6)), Size = new Size(S(52), S(25)) };
        StyleSecondaryButton(_btnQueueCollapse);
        _btnQueueCollapse.Font = _smallFont;
        _btnQueueCollapse.Click += (_, _) => HideQueuePopup();
        _queueHeader.Controls.Add(_btnQueueCollapse);

        _queueHeaderLine = new Panel { BackColor = LineColor, Height = 1 };
        _queueHeader.Controls.Add(_queueHeaderLine);

        _queueBody = new Panel
        {
            Location = new Point(0, S(38)),
            BackColor = Theme.Window,
            AutoScroll = true,
        };

        _queuePopup.Controls.Add(_queueHeader);
        _queuePopup.Controls.Add(_queueBody);
        Controls.Add(_queuePopup);
    }

    private void ToggleQueuePopup() => SetQueueOpen(!_queueOpen);

    private void HideQueuePopup() => SetQueueOpen(false);

    private void OpenQueuePopup() => SetQueueOpen(true);

    private void SetQueueOpen(bool open)
    {
        if (open && _downloads.Snapshot().Count == 0) return;
        _queueOpen = open;
        _queuePopup.Visible = open;
        if (open) _queuePopup.BringToFront();
        UpdateDownloadUi();
    }

    private void UpdateSpeeds(List<DownloadTask> tasks, DateTime now)
    {
        var alive = new HashSet<string>();
        foreach (var t in tasks)
        {
            alive.Add(t.Id);
            if (t.State == DownloadState.Downloading)
            {
                if (_speedSamples.TryGetValue(t.Id, out var prev))
                {
                    var dt = (now - prev.Time).TotalSeconds;
                    if (dt >= 0.15)
                    {
                        var inst = Math.Max(0, (t.DownloadedBytes - prev.Bytes) / dt);
                        var smooth = prev.Speed <= 0 ? inst : prev.Speed * 0.6 + inst * 0.4;
                        _speedSamples[t.Id] = (t.DownloadedBytes, now, smooth);
                        t.SpeedBps = smooth;
                    }
                }
                else
                {
                    _speedSamples[t.Id] = (t.DownloadedBytes, now, 0);
                }
            }
            else
            {
                t.SpeedBps = 0;
                _speedSamples.Remove(t.Id);
            }
        }
        if (_speedSamples.Count > alive.Count)
        {
            foreach (var key in _speedSamples.Keys.Where(k => !alive.Contains(k)).ToList())
                _speedSamples.Remove(key);
        }
    }

    private void UpdateDownloadUi()
    {
        if (IsDisposed || !IsHandleCreated) return;
        var tasks = _downloads.Snapshot();
        var now = DateTime.UtcNow;
        UpdateSpeeds(tasks, now);

        while (_downloads.Completed.TryDequeue(out var done))
        {
            _baseStatus = $"下载完成：{done.Version}";
            if (_settings.OpenFolderWhenDone && File.Exists(done.FilePath))
            {
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{done.FilePath}\"")
                    {
                        UseShellExecute = true,
                    });
                }
                catch
                {
                }
            }
        }

        if (tasks.Count == 0)
        {
            if (_queueOpen || _queuePopup.Visible)
            {
                _queueOpen = false;
                _queuePopup.Visible = false;
            }
            _capsuleHost.Visible = false;
            _capsule.Visible = false;
            ClearQueueRows();
        }
        else
        {
            var active = tasks.Any(t => t.State is DownloadState.Downloading or DownloadState.Pausing);
            var paused = tasks.Count(t => t.State == DownloadState.Paused);
            var failed = tasks.Count(t => t.State == DownloadState.Failed);
            var queued = tasks.Count(t => t.State == DownloadState.Queued);
            long total = 0, downloaded = 0;
            foreach (var t in tasks)
            {
                if (t.TotalBytes <= 0) continue;
                total += t.TotalBytes;
                downloaded += Math.Clamp(t.DownloadedBytes, 0, t.TotalBytes);
            }
            var agg = total > 0 ? (double)downloaded / total : 0;
            string label;
            if (active) label = $"{tasks.Count} 项 · {Math.Round(agg * 100)}%";
            else if (paused > 0) label = $"已暂停 {paused} 项";
            else if (queued > 0) label = $"等待 {queued} 项";
            else if (failed > 0) label = $"{failed} 项失败";
            else label = $"{tasks.Count} 项";
            _capsule.SetState(label, agg, active, _queueOpen);
            _capsule.Visible = true;
            _capsuleHost.Visible = true;
            _capsuleHost.Size = _capsule.Size;
        }

        string statusText;
        var downloading = tasks.FirstOrDefault(t => t.State is DownloadState.Downloading or DownloadState.Pausing);
        if (downloading != null)
        {
            statusText = $"正在下载 {downloading.Version}… {Math.Round(downloading.Progress * 100)}%";
        }
        else if (tasks.Any(t => t.State == DownloadState.Paused))
        {
            statusText = $"已暂停 {tasks.Count(t => t.State == DownloadState.Paused)} 个下载任务";
        }
        else if (tasks.Any(t => t.State == DownloadState.Queued))
        {
            statusText = $"等待下载 {tasks.Count(t => t.State == DownloadState.Queued)} 个任务";
        }
        else if (tasks.Any(t => t.State == DownloadState.Failed))
        {
            statusText = $"下载失败：{tasks.First(t => t.State == DownloadState.Failed).Version}";
        }
        else
        {
            statusText = _baseStatus;
        }
        if (_statusLabel.Text != statusText) _statusLabel.Text = statusText;

        if (_queueOpen && tasks.Count > 0)
        {
            if (!_queuePopup.Visible)
            {
                _queuePopup.Visible = true;
                _queuePopup.BringToFront();
            }
            UpdateQueueUi(tasks);
        }
        else if (_queuePopup.Visible)
        {
            _queueOpen = false;
            _queuePopup.Visible = false;
        }
    }

    private void UpdateQueueUi(List<DownloadTask> tasks)
    {
        var clientW = S(458);
        const int headerH = 38;
        var rowH = S(78);
        var showScroll = tasks.Count > 3;
        var visibleRows = Math.Min(Math.Max(1, tasks.Count), 3);
        var bodyH = visibleRows * rowH;
        _queuePopup.ClientSize = new Size(clientW, S(headerH) + bodyH);
        _queueHeader.SetBounds(0, 0, clientW, S(headerH));
        _queueHeaderLine.SetBounds(0, S(headerH) - 1, clientW, 1);
        _btnQueueCollapse.Location = new Point(clientW - S(64), S(6));
        _queueBody.SetBounds(0, S(headerH), clientW, bodyH);
        _queueBody.AutoScrollMinSize = new Size(0, tasks.Count * rowH);

        var x = ClientSize.Width - _queuePopup.Width - S(10);
        var y = ClientSize.Height - _queuePopup.Height - S(30);
        _queuePopup.Location = new Point(Math.Max(S(8), x), Math.Max(S(8), y));

        var rowW = clientW - (showScroll ? S(18) : S(2));
        var ids = new HashSet<string>();
        for (var i = 0; i < tasks.Count; i++)
        {
            var t = tasks[i];
            ids.Add(t.Id);
            if (!_queueRows.TryGetValue(t.Id, out var row))
            {
                row = CreateQueueRow(t);
                _queueRows[t.Id] = row;
                _queueBody.Controls.Add(row.Root);
            }
            row.Root.SetBounds(0, i * rowH, rowW, rowH);
            UpdateQueueRow(row, t);
        }
        foreach (var id in _queueRows.Keys.Where(k => !ids.Contains(k)).ToList())
        {
            var row = _queueRows[id];
            _queueBody.Controls.Remove(row.Root);
            row.Root.Dispose();
            _queueRows.Remove(id);
        }

        var act = tasks.Count(t => t.State is DownloadState.Downloading or DownloadState.Pausing);
        var queued = tasks.Count(t => t.State == DownloadState.Queued);
        var paused = tasks.Count(t => t.State == DownloadState.Paused);
        var failed = tasks.Count(t => t.State == DownloadState.Failed);
        var parts = new List<string>();
        if (act > 0) parts.Add($"{act} 进行中");
        if (queued > 0) parts.Add($"{queued} 等待");
        if (paused > 0) parts.Add($"{paused} 已暂停");
        if (failed > 0) parts.Add($"{failed} 失败");
        _queueHeaderCount.Text = string.Join(" · ", parts);
    }

    private void ClearQueueRows()
    {
        foreach (var row in _queueRows.Values)
        {
            _queueBody.Controls.Remove(row.Root);
            row.Root.Dispose();
        }
        _queueRows.Clear();
    }

    private QueueRowUi CreateQueueRow(DownloadTask task)
    {
        var root = new Panel { BackColor = Theme.Window, Height = S(78) };
        var lblVersion = new Label
        {
            Text = task.Version,
            Font = _boldFont,
            ForeColor = Ink,
            BackColor = Color.Transparent,
            AutoSize = true,
        };
        var lblStatus = new Label
        {
            Font = _smallFont,
            ForeColor = Muted,
            BackColor = Color.Transparent,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleRight,
        };
        var lblMeta = new Label
        {
            Font = _smallFont,
            ForeColor = Muted,
            BackColor = Color.Transparent,
            AutoSize = false,
            AutoEllipsis = true,
        };
        var bar = new FlatProgressBar
        {
            TrackColor = Theme.QueueTrack,
            FillColor = Brand,
        };
        var lblPercent = new Label
        {
            Font = _smallFont,
            ForeColor = Muted,
            BackColor = Color.Transparent,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleRight,
        };
        var btnPrimary = MakeRowButton();
        var btnCancel = MakeRowButton();
        btnCancel.Text = "取消";
        var line = new Panel { BackColor = LineColor, Height = Math.Max(1, S(1)) };

        root.Controls.AddRange(new Control[]
        {
            lblVersion, lblStatus, lblMeta, bar, lblPercent, btnPrimary, btnCancel, line
        });

        var id = task.Id;
        btnPrimary.Click += async (_, _) =>
        {
            var current = _downloads.Snapshot().FirstOrDefault(x => x.Id == id);
            if (current == null) return;
            await OnQueuePrimaryAsync(current);
        };
        btnCancel.Click += async (_, _) =>
        {
            var current = _downloads.Snapshot().FirstOrDefault(x => x.Id == id);
            if (current == null) return;
            _baseStatus = $"已取消下载：{current.Version}";
            await _downloads.CancelAsync(current);
            UpdateDownloadUi();
        };

        return new QueueRowUi
        {
            Root = root,
            LblVersion = lblVersion,
            LblStatus = lblStatus,
            LblMeta = lblMeta,
            Bar = bar,
            LblPercent = lblPercent,
            BtnPrimary = btnPrimary,
            BtnCancel = btnCancel,
            Line = line
        };
    }

    private Button MakeRowButton()
    {
        var b = new Button { Size = new Size(S(52), S(24)), Font = _smallFont };
        StyleSecondaryButton(b);
        return b;
    }

    private async Task OnQueuePrimaryAsync(DownloadTask task)
    {
        if (task.State is DownloadState.Downloading or DownloadState.Queued)
        {
            await _downloads.PauseAsync(task);
        }
        else if (task.State is DownloadState.Paused or DownloadState.Failed)
        {
            _downloads.Resume(task);
        }
        UpdateDownloadUi();
    }

    private void UpdateQueueRow(QueueRowUi row, DownloadTask t)
    {
        var w = row.Root.Width;
        row.LblVersion.Text = t.Version;
        row.LblVersion.Location = new Point(S(14), S(8));
        row.LblStatus.SetBounds(w - S(14) - S(236), S(9), S(236), S(18));
        row.LblMeta.Text = $"{t.Type} · {(string.IsNullOrEmpty(t.SizeText) ? DownloadManager.FormatSize(t.TotalBytes) : t.SizeText)}";
        if (t.State == DownloadState.Failed && !string.IsNullOrEmpty(t.Error))
            row.LblMeta.Text += " · " + t.Error;
        row.LblMeta.SetBounds(S(14), S(27), w - S(28), S(18));

        var cancelW = S(52);
        var primaryW = S(52);
        var gap = S(6);
        var pctW = S(34);
        var cancelX = w - S(12) - cancelW;
        var primaryX = cancelX - gap - primaryW;
        var pctX = primaryX - S(6) - pctW;
        row.BtnCancel.SetBounds(cancelX, S(44), cancelW, S(24));
        row.BtnPrimary.SetBounds(primaryX, S(44), primaryW, S(24));
        row.LblPercent.SetBounds(pctX, S(45), pctW, S(22));
        row.Bar.SetBounds(S(14), S(53), Math.Max(S(40), pctX - S(8) - S(14)), S(6));
        row.Line.SetBounds(S(12), S(77), Math.Max(1, w - S(24)), 1);

        var pct = Math.Round(t.Progress * 100);
        row.Bar.Value = t.Progress;
        row.LblPercent.Text = $"{pct}%";
        row.LblStatus.ForeColor = Muted;
        row.Bar.FillColor = Brand;

        switch (t.State)
        {
            case DownloadState.Downloading:
            {
                var speed = t.SpeedBps;
                var speedText = speed > 1024 ? $"{speed / 1048576.0:F1} MB/s" : "";
                var etaText = speed > 1024 && t.TotalBytes > t.DownloadedBytes
                    ? FormatEta((t.TotalBytes - t.DownloadedBytes) / speed)
                    : "";
                row.LblStatus.Text = "下载中" +
                                     (speedText.Length > 0 ? " · " + speedText : "") +
                                     (etaText.Length > 0 ? " · " + etaText : "");
                row.BtnPrimary.Text = "暂停";
                row.BtnPrimary.Visible = true;
                row.BtnPrimary.Enabled = true;
                break;
            }
            case DownloadState.Pausing:
                row.LblStatus.Text = "正在暂停…";
                row.BtnPrimary.Text = "暂停";
                row.BtnPrimary.Visible = true;
                row.BtnPrimary.Enabled = false;
                break;
            case DownloadState.Paused:
                row.LblStatus.Text = $"已暂停 · {pct}%";
                row.LblStatus.ForeColor = Theme.Warn;
                row.Bar.FillColor = Theme.Muted;
                row.BtnPrimary.Text = "继续";
                row.BtnPrimary.Visible = true;
                row.BtnPrimary.Enabled = true;
                break;
            case DownloadState.Queued:
                row.LblStatus.Text = "等待中";
                row.BtnPrimary.Visible = false;
                row.BtnPrimary.Enabled = false;
                break;
            case DownloadState.Failed:
                row.LblStatus.Text = "下载失败";
                row.LblStatus.ForeColor = Theme.Error;
                row.Bar.FillColor = Theme.Error;
                row.BtnPrimary.Text = "重试";
                row.BtnPrimary.Visible = true;
                row.BtnPrimary.Enabled = true;
                break;
            default:
                row.BtnPrimary.Visible = false;
                break;
        }
        row.BtnCancel.Enabled = true;
    }

    private static string FormatEta(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return "";
        var s = (int)Math.Round(seconds);
        if (s < 60) return $"剩余 {s} 秒";
        if (s < 3600) return $"剩余 {s / 60} 分 {s % 60} 秒";
        return $"剩余 {s / 3600} 小时 {(s % 3600) / 60} 分";
    }

    private sealed class QueueRowUi
    {
        public Panel Root = null!;
        public Label LblVersion = null!;
        public Label LblStatus = null!;
        public Label LblMeta = null!;
        public Label LblPercent = null!;
        public FlatProgressBar Bar = null!;
        public Button BtnPrimary = null!;
        public Button BtnCancel = null!;
        public Panel Line = null!;
    }
}
