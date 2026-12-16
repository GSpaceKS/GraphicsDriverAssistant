using System.Diagnostics;

namespace GraphicsDriverAssistant;

public sealed partial class MainForm
{
    private async Task InitAsync()
    {
        SetStatus("正在加载型号目录…");
        var initial = LocalDevice.Detect();
        _device = initial;
        _detectedOsId = initial.OsId;

        if (initial.Vendor == VendorKind.Amd)
        {
            try
            {
                _amdCatalog = await LoadAmdCatalogAsync(forceRefresh: false);
            }
            catch (Exception ex)
            {
                SetStatus("型号目录加载失败");
                MessageBox.Show(this, "型号目录加载失败：" + ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            await SwitchVendorAsync(VendorKind.Amd);
        }
        else
        {
            _ = WarmupAsync();
            try
            {
                _nvidiaCatalog = await LoadNvidiaCatalogAsync(forceRefresh: false);
            }
            catch (Exception ex)
            {
                SetStatus("型号目录加载失败");
                MessageBox.Show(this, "型号目录加载失败：" + ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            await SwitchVendorAsync(VendorKind.Nvidia);
        }

        DetectLocal();

        _grid.Height = _grid.ColumnHeadersHeight + _grid.RowTemplate.Height * PageSize + S(2);
        SetStatus("就绪");
    }

    private async Task<NvidiaCatalog> LoadNvidiaCatalogAsync(bool forceRefresh)
    {
        var legacy = await NvidiaLegacyProducts.LoadAsync(_nvidia.Http);
        return forceRefresh
            ? await NvidiaCatalog.RefreshAsync(_nvidia.Http, legacy.Products)
            : await NvidiaCatalog.LoadAsync(_nvidia.Http, legacy.Products);
    }

    private Task<AmdCatalog> LoadAmdCatalogAsync(bool forceRefresh)
        => forceRefresh ? AmdCatalog.RefreshAsync(_nvidia.Http) : AmdCatalog.LoadAsync(_nvidia.Http);

    private async void CmbVendor_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_suppressVendor) return;
        var vendor = _cmbVendor.SelectedIndex == 1 ? VendorKind.Amd : VendorKind.Nvidia;
        if (vendor == _vendor) return;
        await SwitchVendorAsync(vendor);
    }

    private void SyncVendorCombo()
    {
        _suppressVendor = true;
        try
        {
            _cmbVendor.SelectedIndex = _vendor == VendorKind.Amd ? 1 : 0;
        }
        finally
        {
            _suppressVendor = false;
        }
    }

    private async Task SwitchVendorAsync(VendorKind vendor)
    {
        var seq = ++_vendorSeq;
        if (vendor == VendorKind.Amd && _amdCatalog == null)
        {
            SetStatus("正在加载 AMD 型号目录…");
            try
            {
                var cat = await LoadAmdCatalogAsync(forceRefresh: false);
                if (seq != _vendorSeq) return;
                _amdCatalog = cat;
            }
            catch (Exception ex)
            {
                if (seq != _vendorSeq) return;
                SetStatus("AMD 型号目录加载失败");
                SyncVendorCombo();
                MessageBox.Show(this, "AMD 型号目录加载失败：" + ex.Message, AppTitle,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }
        if (seq != _vendorSeq) return;

        if (_vendor != vendor) _vendorStates[_vendor] = CaptureVendorState();

        _vendor = vendor;
        _catalog = vendor == VendorKind.Amd ? _amdCatalog : _nvidiaCatalog;
        SyncVendorCombo();
        ApplyVendorUi(vendor);
        ResetResultsForVendor();

        if (_catalog == null) return;

        if (vendor == VendorKind.Nvidia && _nvidiaCatalog != null)
        {
            var keepLang = SelectedId(_cmbLang);
            RunMenuUpdate(() => ReloadLanguages(_nvidiaCatalog, keepLang));
        }

        SetStatus("就绪");
        await RestoreVendorStateAsync(vendor);
    }

    private void ApplyVendorUi(VendorKind vendor)
    {
        var nvidia = vendor == VendorKind.Nvidia;
        _lblLangCaption.Visible = nvidia;
        _cmbLang.Visible = nvidia;
        _lblDchCaption.Visible = nvidia;
        _cmbDch.Visible = nvidia;
        _dchInfo.Visible = nvidia;
        _btnProbe.Visible = nvidia;

        _btnQuery.BackColor = nvidia ? Brand : AmdRed;
        _btnQuery.FlatAppearance.MouseOverBackColor = nvidia ? BrandHover : AmdRedHover;
        _btnQuery.FlatAppearance.MouseDownBackColor = nvidia ? BrandDown : AmdRedDown;

        if (nvidia)
        {
            _lblTypeCaption.Text = "驱动类型";
            _lblTypeCaption.Location = new Point(S(192), S(186));
            _cmbType.Location = new Point(S(192), S(204));
            _cmbType.Size = new Size(S(242), S(26));
            _cmbType.Items.Clear();
            _cmbType.Items.AddRange(new object[] { "Game Ready", "Studio" });
            _cmbType.SelectedIndex = 0;
            _txtVersion.PlaceholderText = "搜索版本…";
            _txtVersion.SetBounds(S(664), S(289), S(178), S(25));
            _tips.SetToolTip(_txtVersion, "输入版本号过滤列表；输入完整版本号后回车可从 CDN 搜索该版本");
        }
        else
        {
            _lblTypeCaption.Text = "版本类型";
            _lblTypeCaption.Location = new Point(S(16), S(186));
            _cmbType.Location = new Point(S(16), S(204));
            _cmbType.Size = new Size(S(168), S(26));
            _cmbType.Items.Clear();
            _cmbType.Items.AddRange(new object[] { "全部", "WHQL 推荐", "可选" });
            _cmbType.SelectedIndex = 0;
            _txtVersion.PlaceholderText = "筛选版本…";
            _txtVersion.SetBounds(S(664), S(289), S(260), S(25));
            _tips.SetToolTip(_txtVersion, "输入版本号过滤当前列表");
        }
    }

    private void ResetResultsForVendor()
    {
        _querySeq++;
        _queryCts?.Cancel();
        _queryCts?.Dispose();
        _queryCts = null;
        _probeCts?.Cancel();
        _probeCts = null;
        _probing = false;
        _btnProbe.Enabled = true;
        _allResults = new List<DriverEntry>();
        _filtered = new List<DriverEntry>();
        _visibleCount = 0;
        _grid.Rows.Clear();
        _placeholderRow = null;
        _resultsKey = "";
        _amdOsForUrl = "";
        _amdOsSeq++;
        _emptyMessage = "没有匹配的结果";
        _statusRight.Text = "";
        if (_txtVersion.Text.Length > 0)
        {
            _suppressFilter = true;
            try
            {
                _txtVersion.Text = "";
            }
            finally
            {
                _suppressFilter = false;
            }
        }
        _btnQuery.Enabled = true;
    }

    private sealed class VendorSelectionState
    {
        public string CategoryId { get; init; } = "";
        public string SeriesId { get; init; } = "";
        public string ModelName { get; init; } = "";
        public string OsId { get; init; } = "";
        public string LangId { get; init; } = "";
        public int TypeIndex { get; init; } = -1;
        public int DchIndex { get; init; } = -1;
    }

    private VendorSelectionState CaptureVendorState() => new()
    {
        CategoryId = SelectedId(_cmbCategory),
        SeriesId = SelectedId(_cmbSeries),
        ModelName = _cmbModel.Text.Trim(),
        OsId = SelectedId(_cmbOs),
        LangId = SelectedId(_cmbLang),
        TypeIndex = _cmbType.SelectedIndex,
        DchIndex = _cmbDch.SelectedIndex,
    };

    private void EnsureFilterDefaults()
    {
        if (_vendor == VendorKind.Nvidia)
        {
            if (_cmbLang.SelectedIndex < 0 && _cmbLang.Items.Count > 0)
            {
                var idx = IndexOfNode(_cmbLang, "2052");
                _cmbLang.SelectedIndex = idx >= 0 ? idx : 0;
            }
            if (_cmbType.SelectedIndex < 0 && _cmbType.Items.Count > 0) _cmbType.SelectedIndex = 0;
            if (_cmbDch.SelectedIndex < 0 && _cmbDch.Items.Count > 0) _cmbDch.SelectedIndex = 0;
        }
        else if (_cmbType.SelectedIndex < 0 && _cmbType.Items.Count > 0)
        {
            _cmbType.SelectedIndex = 0;
        }
    }

    private void ClearFilterSelections(VendorKind vendor)
    {
        if (vendor == VendorKind.Nvidia)
        {
            _cmbLang.SelectedIndex = -1;
            _cmbType.SelectedIndex = -1;
            _cmbDch.SelectedIndex = -1;
        }
        else
        {
            _cmbType.SelectedIndex = -1;
        }
    }

    private void RestoreFilterSelections(VendorSelectionState state, VendorKind vendor)
    {
        if (vendor == VendorKind.Nvidia)
        {
            var langIdx = state.LangId.Length > 0 ? IndexOfNode(_cmbLang, state.LangId) : -1;
            _cmbLang.SelectedIndex = langIdx;
            _cmbType.SelectedIndex = state.TypeIndex >= 0 && state.TypeIndex < _cmbType.Items.Count
                ? state.TypeIndex
                : -1;
            _cmbDch.SelectedIndex = state.DchIndex >= 0 && state.DchIndex < _cmbDch.Items.Count
                ? state.DchIndex
                : -1;
        }
        else
        {
            _cmbType.SelectedIndex = state.TypeIndex >= 0 && state.TypeIndex < _cmbType.Items.Count
                ? state.TypeIndex
                : -1;
        }
    }

    private void PopulateCategories()
    {
        if (_catalog == null) return;
        RunMenuUpdate(() =>
        {
            FillComboItems(_cmbCategory, _catalog.Categories);
            _cmbCategory.SelectedIndex = -1;
            FillComboItems(_cmbSeries, Array.Empty<MenuNode>());
            _cmbSeries.SelectedIndex = -1;
            _modelPool = new List<string>();
            ReplaceModelItems(Array.Empty<string>());
            _cmbModel.SelectedIndex = -1;
            _cmbModel.Text = "";
            FillComboItems(_cmbOs, Array.Empty<MenuNode>());
            _cmbOs.SelectedIndex = -1;
        });
        _amdOsSeq++;
        _amdOsForUrl = "";
    }

    private bool SelectLocalGpuForVendor(VendorKind vendor)
    {
        if (_catalog == null) return false;
        var gpuName = _device.GpuNameFor(vendor);
        if (gpuName.Length == 0) return false;
        var hit = _catalog.Match(gpuName);
        if (hit == null) return false;
        ApplySelection(hit, _device.OsId);
        return true;
    }

    private async Task RestoreVendorStateAsync(VendorKind vendor)
    {
        if (_catalog == null) return;
        PopulateCategories();
        if (!_vendorStates.TryGetValue(vendor, out var state))
        {
            if (!SelectLocalGpuForVendor(vendor)) ClearFilterSelections(vendor);
            return;
        }
        RestoreFilterSelections(state, vendor);
        if (state.CategoryId.Length == 0)
        {
            if (SelectLocalGpuForVendor(vendor)) EnsureFilterDefaults();
            else ClearFilterSelections(vendor);
            return;
        }
        var cat = _catalog.Categories.FirstOrDefault(c => c.Id == state.CategoryId);
        if (cat == null)
        {
            if (SelectLocalGpuForVendor(vendor)) EnsureFilterDefaults();
            return;
        }

        RunMenuUpdate(() =>
        {
            var ci = IndexOfNode(_cmbCategory, cat.Id);
            if (ci >= 0) _cmbCategory.SelectedIndex = ci;
            FillSeriesCombo(cat, state.SeriesId.Length > 0 ? state.SeriesId : null);
        });

        if (_cmbSeries.SelectedItem is not MenuNode series) return;
        if (state.ModelName.Length == 0) return;
        RunMenuUpdate(() => FillProductsCombo(series, state.ModelName));
        var sel = ResolveSelection();
        if (sel == null) return;

        if (vendor == VendorKind.Nvidia)
        {
            RunMenuUpdate(() => FillOsCombo(sel.Value.Series, state.OsId.Length > 0 ? state.OsId : null));
            return;
        }

        var url = sel.Value.Product.Url;
        if (url.Length == 0) return;
        if (_amdPages.TryGetValue(url, out var page))
        {
            _amdOsSeq++;
            _amdOsForUrl = url;
            FillAmdOsCombo(page, state.OsId.Length > 0 ? state.OsId : null, preferDetected: true);
        }
        else
        {
            RefreshAmdOsAsync(url, state.OsId.Length > 0 ? state.OsId : null);
        }
    }

    private void ReloadLanguages(NvidiaCatalog catalog, string? preferId)
    {
        FillComboItems(_cmbLang, catalog.Languages);
        var idx = string.IsNullOrEmpty(preferId) ? -1 : IndexOfNode(_cmbLang, preferId);
        if (idx < 0) idx = IndexOfNode(_cmbLang, "2052");
        _cmbLang.SelectedIndex = idx >= 0 ? idx : 0;
    }

    private async Task WarmupAsync()
    {
        try
        {
            await _nvidia.LookupAsync("120", "929", "57", "2052", false, true, 1).ConfigureAwait(false);
        }
        catch
        {
        }
    }

    private static int IndexOfNode(ComboBox combo, string id)
    {
        for (var i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is MenuNode n && n.Id == id) return i;
        }
        return -1;
    }

    private static string SelectedId(ComboBox combo)
        => combo.SelectedItem is MenuNode n ? n.Id : "";

    private void FillComboItems(ComboBox combo, IEnumerable<MenuNode> nodes)
    {
        combo.BeginUpdate();
        try
        {
            combo.Items.Clear();
            foreach (var node in nodes) combo.Items.Add(node);
        }
        finally
        {
            combo.EndUpdate();
        }
    }

    private void RunMenuUpdate(Action action)
    {
        _suppressMenu = true;
        _suppressModelFilter = true;
        try
        {
            action();
        }
        finally
        {
            _suppressModelFilter = false;
            _suppressMenu = false;
        }
    }

    private void ApplySelection(CatalogHit hit, string? preferOsId)
    {
        if (_catalog == null) return;
        RunMenuUpdate(() =>
        {
            FillComboItems(_cmbCategory, _catalog.Categories);
            var ci = IndexOfNode(_cmbCategory, hit.Category.Id);
            if (ci >= 0) _cmbCategory.SelectedIndex = ci;

            FillSeriesCombo(hit.Category, hit.Series.Id);
            FillProductsCombo(hit.Series, hit.Product.Name);
            FillOsCombo(hit.Series, preferOsId);
        });
        AfterSelectionChanged();
    }

    private void FillSeriesCombo(MenuNode category, string? selectSeriesId)
    {
        FillComboItems(_cmbSeries, category.Children);
        var idx = string.IsNullOrEmpty(selectSeriesId) ? -1 : IndexOfNode(_cmbSeries, selectSeriesId);
        _cmbSeries.SelectedIndex = idx;
    }

    private void FillProductsCombo(MenuNode series, string? selectName)
    {
        _modelPool = series.Children.Select(p => p.Name).ToList();
        ReplaceModelItems(_modelPool);
        if (_modelPool.Count == 0 || string.IsNullOrEmpty(selectName))
        {
            _cmbModel.SelectedIndex = -1;
            _cmbModel.Text = "";
            return;
        }
        var idx = _modelPool.IndexOf(selectName);
        if (idx >= 0)
        {
            _cmbModel.SelectedIndex = idx;
        }
        else
        {
            _cmbModel.SelectedIndex = -1;
            _cmbModel.Text = selectName;
        }
    }

    private void FillOsCombo(MenuNode series, string? preferOsId)
    {
        FillComboItems(_cmbOs, series.Systems);
        if (_cmbOs.Items.Count == 0) return;
        var idx = string.IsNullOrEmpty(preferOsId) ? -1 : IndexOfNode(_cmbOs, preferOsId);
        if (idx < 0) idx = IndexOfNode(_cmbOs, _detectedOsId);
        if (idx < 0) idx = 0;
        _cmbOs.SelectedIndex = idx;
    }

    private void AfterSelectionChanged()
    {
        var sel = ResolveSelection();
        if (_vendor == VendorKind.Nvidia)
        {
            if (sel == null) return;
            EnsureFilterDefaults();
            var keepOs = SelectedId(_cmbOs);
            RunMenuUpdate(() => FillOsCombo(sel.Value.Series, keepOs.Length > 0 ? keepOs : null));
            return;
        }
        if (_vendor != VendorKind.Amd) return;
        if (sel == null || sel.Value.Product.Url.Length == 0)
        {
            _amdOsForUrl = "";
            _amdOsSeq++;
            FillComboItems(_cmbOs, Array.Empty<MenuNode>());
            _cmbOs.SelectedIndex = -1;
            return;
        }
        EnsureFilterDefaults();
        RefreshAmdOsAsync(sel.Value.Product.Url, preferOsId: null);
    }

    private async void RefreshAmdOsAsync(string productUrl, string? preferOsId = null)
    {
        var seq = ++_amdOsSeq;
        _amdOsForUrl = productUrl;
        FillComboItems(_cmbOs, Array.Empty<MenuNode>());
        _cmbOs.SelectedIndex = -1;
        SetStatus("正在加载系统列表…");
        try
        {
            var page = await GetAmdPageAsync(productUrl);
            if (seq != _amdOsSeq || _vendor != VendorKind.Amd || _amdOsForUrl != productUrl) return;
            FillAmdOsCombo(page, preferId: preferOsId, preferDetected: true);
            SetStatus(page.Systems.Count == 0
                ? "该型号暂无驱动记录"
                : "已加载系统列表，点击「查询历史版本」查看驱动");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (seq == _amdOsSeq && _vendor == VendorKind.Amd && _amdOsForUrl == productUrl)
                SetStatus("加载 AMD 驱动页失败：" + ex.Message);
        }
    }

    private void FillAmdOsCombo(AmdProductPage page, string? preferId, bool preferDetected)
    {
        var nodes = page.Systems.Select(s => new MenuNode { Id = s.Name, Name = s.Name }).ToList();
        FillComboItems(_cmbOs, nodes);
        if (nodes.Count == 0) return;
        var idx = string.IsNullOrEmpty(preferId) ? -1 : IndexOfNode(_cmbOs, preferId);
        if (idx < 0 && preferDetected) idx = PickAmdOsIndex(nodes, _device.OsName);
        if (idx < 0) idx = 0;
        _cmbOs.SelectedIndex = idx;
    }

    private static int PickAmdOsIndex(List<MenuNode> nodes, string localOsName)
    {
        if (!localOsName.Contains("Windows", StringComparison.OrdinalIgnoreCase)) return -1;
        var local64 = localOsName.Contains("64", StringComparison.Ordinal);
        var best = -1;
        var bestScore = 0;
        for (var i = 0; i < nodes.Count; i++)
        {
            var lower = nodes[i].Name.ToLowerInvariant();
            int score;
            if (lower.Contains("windows 11")) score = lower.Contains("32-bit") ? 85 : 100;
            else if (lower.Contains("windows 10")) score = lower.Contains("32-bit") ? 65 : 80;
            else if (lower.Contains("windows")) score = 50;
            else continue;
            if (local64 && lower.Contains("64-bit")) score += 2;
            if (score > bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    private Task<AmdProductPage> GetAmdPageAsync(string url)
    {
        if (_amdPages.TryGetValue(url, out var cached)) return Task.FromResult(cached);
        if (!_amdPageTasks.TryGetValue(url, out var task))
        {
            task = FetchAmdPageAsync(url);
            _amdPageTasks[url] = task;
        }
        return task;
    }

    private async Task<AmdProductPage> FetchAmdPageAsync(string url)
    {
        try
        {
            var page = await AmdCatalog.LoadDriversAsync(_nvidia.Http, url);
            _amdPages[url] = page;
            return page;
        }
        finally
        {
            _amdPageTasks.Remove(url);
        }
    }

    private void CmbCategory_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_suppressMenu) return;
        if (_cmbCategory.SelectedItem is not MenuNode cat) return;
        RunMenuUpdate(() =>
        {
            FillSeriesCombo(cat, null);
            _modelPool = new List<string>();
            ReplaceModelItems(Array.Empty<string>());
            _cmbModel.SelectedIndex = -1;
            _cmbModel.Text = "";
            ClearOsCombo();
        });
    }

    private void CmbSeries_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_suppressMenu) return;
        if (_cmbSeries.SelectedItem is not MenuNode series) return;
        RunMenuUpdate(() =>
        {
            FillProductsCombo(series, null);
            ClearOsCombo();
        });
    }

    private void ClearOsCombo()
    {
        FillComboItems(_cmbOs, Array.Empty<MenuNode>());
        _cmbOs.SelectedIndex = -1;
        if (_vendor == VendorKind.Amd)
        {
            _amdOsForUrl = "";
            _amdOsSeq++;
        }
    }

    private void CmbModel_TextUpdate(object? sender, EventArgs e)
    {
        if (_suppressModelFilter) return;
        if (_cmbModel.SelectedIndex >= 0 && _cmbModel.SelectedIndex < _cmbModel.Items.Count
            && Equals(_cmbModel.Items[_cmbModel.SelectedIndex], _cmbModel.Text))
        {
            return;
        }

        var typed = _cmbModel.Text.Trim();
        if (typed.Length == 0)
        {
            ResetModelItems(_modelPool, null);
            return;
        }

        var matched = _modelPool.Where(n => n.Contains(typed, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matched.Count == 0 && _catalog != null)
        {
            matched = _catalog.Search(typed).Select(h => h.Product.Name).Distinct().ToList();
        }
        if (matched.Count == 0) return;

        ResetModelItems(matched, typed);

        if (IsHandleCreated)
        {
            BeginInvoke((Action)(() =>
            {
                try
                {
                    if (_cmbModel.Focused)
                    {
                        _cmbModel.DroppedDown = true;
                        RestoreTypingCursor();
                    }
                }
                catch
                {
                }
            }));
        }
    }

    private void GuardTypingCursor(Control control)
        => control.TextChanged += (_, _) => RestoreTypingCursor();

    private static void RestoreTypingCursor()
    {
        if (Cursor.Current == null) Cursor.Current = Cursors.Default;
    }

    private void CmbModel_SelectionCommitted(object? sender, EventArgs e)
    {
        if (_suppressModelFilter || _suppressMenu || _catalog == null) return;
        if (_cmbModel.SelectedItem is not string name) return;
        CommitModelSelection(name);
    }

    private void CommitModelSelection(string name)
    {
        var series = _cmbSeries.SelectedItem as MenuNode;
        if (series != null && series.Children.Any(p => p.Name == name))
        {
            RestoreModelPool(name);
            AfterSelectionChanged();
            return;
        }
        var hit = _catalog?.FindByName(name);
        if (hit != null) ApplySelection(hit, SelectedId(_cmbOs));
        RestoreModelPool(name);
    }

    private void ReplaceModelItems(IEnumerable<string> items)
    {
        _cmbModel.BeginUpdate();
        try
        {
            _cmbModel.Items.Clear();
            foreach (var item in items) _cmbModel.Items.Add(item);
        }
        finally
        {
            _cmbModel.EndUpdate();
        }
    }

    private bool ModelItemsMatchPool()
    {
        if (_cmbModel.Items.Count != _modelPool.Count) return false;
        for (var i = 0; i < _modelPool.Count; i++)
        {
            if (!Equals(_cmbModel.Items[i], _modelPool[i])) return false;
        }
        return true;
    }

    private void RestoreModelPool(string? preferredText = null)
    {
        if (_suppressModelFilter || _suppressMenu) return;
        if (ModelItemsMatchPool()) return;

        var text = preferredText ?? _cmbModel.Text;
        _suppressModelFilter = true;
        try
        {
            ReplaceModelItems(_modelPool);
            var idx = _modelPool.IndexOf(text);
            if (idx >= 0)
            {
                _cmbModel.SelectedIndex = idx;
            }
            else
            {
                _cmbModel.Text = text;
                _cmbModel.SelectionStart = text.Length;
            }
        }
        finally
        {
            _suppressModelFilter = false;
        }
    }

    private void CmbModel_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter || _catalog == null) return;
        var text = _cmbModel.Text.Trim();
        if (text.Length == 0) return;
        var hit = _catalog.FindByName(text) ?? _catalog.Search(text).FirstOrDefault();
        if (hit == null) return;

        var series = _cmbSeries.SelectedItem as MenuNode;
        if (series != null && hit.Series.Id == series.Id)
        {
            RestoreModelPool();
            SelectModel(hit.Product.Name);
            AfterSelectionChanged();
        }
        else
        {
            ApplySelection(hit, SelectedId(_cmbOs));
        }
        e.SuppressKeyPress = true;
    }

    private void SelectModel(string name)
    {
        var idx = _modelPool.IndexOf(name);
        if (idx < 0) return;
        _suppressModelFilter = true;
        try
        {
            _cmbModel.SelectedIndex = idx;
        }
        finally
        {
            _suppressModelFilter = false;
        }
    }

    private void AttachEllipsisCombo(ComboBox combo)
    {
        _comboTips.Add(new ComboListTip(this, combo, _tips, v => S(v)));
    }

    private void ResetModelItems(List<string> items, string? text)
    {
        _suppressModelFilter = true;
        try
        {
            ReplaceModelItems(items);
            if (text != null)
            {
                _cmbModel.Text = text;
                _cmbModel.SelectionStart = _cmbModel.Text.Length;
            }
        }
        finally
        {
            _suppressModelFilter = false;
        }
    }

    private void DetectLocal()
    {
        var dev = LocalDevice.Detect();
        _device = dev;
        _detectedOsId = dev.OsId;
        _lblGpu.Text = dev.GpuName.Length > 0 ? dev.GpuName : "未检测到显卡";
        _lblOs.Text = dev.OsName;
        _lblDriver.Text = dev.DriverVersion.Length > 0 ? dev.DriverVersion : "—";
    }

    private async Task DetectLocalAndApplyAsync()
    {
        DetectLocal();
        if (_catalog == null) return;
        if (_device.Vendor != _vendor)
        {
            await SwitchVendorAsync(_device.Vendor);
            return;
        }
        SelectLocalGpuForVendor(_device.Vendor);
    }

    private (MenuNode Series, MenuNode Product)? ResolveSelection()
    {
        var text = _cmbModel.Text.Trim();
        if (text.Length == 0 || _catalog == null) return null;
        var series = _cmbSeries.SelectedItem as MenuNode;
        if (series != null)
        {
            var exact = series.Children.FirstOrDefault(x => string.Equals(x.Name, text, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return (series, exact);
        }
        var hit = _catalog.FindByName(text);
        if (hit != null) return (hit.Series, hit.Product);
        if (series != null)
        {
            var candidates = series.Children.Where(x => x.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (candidates.Count == 1) return (series, candidates[0]);
        }
        return null;
    }

    private void EnsureOsForSelection()
    {
        if (_vendor != VendorKind.Nvidia || _cmbOs.SelectedItem != null) return;
        var sel = ResolveSelection();
        if (sel == null) return;
        EnsureFilterDefaults();
        RunMenuUpdate(() => FillOsCombo(sel.Value.Series, null));
    }

    private sealed class QueryContext
    {
        public string Psid { get; init; } = "";
        public string Pfid { get; init; } = "";
        public string OsId { get; init; } = "";
        public string LangId { get; init; } = "";
        public string OsName { get; init; } = "";
        public bool Studio { get; init; }
        public bool Dch { get; init; }
        public bool Windows { get; init; }
        public string Label { get; init; } = "";
        public string Key { get; init; } = "";
    }

    private QueryContext? BuildQueryContext()
    {
        if (_cmbOs.SelectedItem is not MenuNode os) return null;
        if (_cmbLang.SelectedItem is not MenuNode lang) return null;
        var windows = VersionProbe.IsWindows(os.Name);
        var studio = _cmbType.SelectedIndex == 1;
        var dch = _cmbDch.SelectedIndex == 0 && windows;
        var resolved = ResolveSelection();
        var psid = resolved?.Series.Id ?? "";
        var pfid = resolved?.Product.Id ?? "";
        return new QueryContext
        {
            Psid = psid,
            Pfid = pfid,
            OsId = os.Id,
            LangId = lang.Id,
            OsName = os.Name,
            Studio = studio,
            Dch = dch,
            Windows = windows,
            Label = DriverEntry.BuildTypeLabel(studio, dch, windows),
            Key = psid.Length > 0 && pfid.Length > 0
                ? string.Join("|", "N", psid, pfid, os.Id, lang.Id, studio, dch)
                : ""
        };
    }

    private async Task QueryAsync()
    {
        if (_vendor == VendorKind.Amd)
        {
            await QueryAmdAsync();
            return;
        }

        EnsureOsForSelection();
        var ctx = BuildQueryContext();
        if (ctx == null || ctx.Key.Length == 0)
        {
            MessageBox.Show(this, "请先从列表中选择显卡型号", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            _cmbModel.Focus();
            return;
        }

        var cacheKey = ctx.Key;
        var seq = ++_querySeq;
        _queryCts?.Cancel();
        _queryCts?.Dispose();
        var cts = new CancellationTokenSource();
        _queryCts = cts;

        _btnQuery.Enabled = false;
        SetStatus("正在查询…");
        _statusRight.Text = "";
        _grid.Rows.Clear();
        _placeholderRow = null;
        _resultsKey = "";
        _emptyMessage = "没有匹配的结果";
        _allResults = new List<DriverEntry>();
        _filtered = new List<DriverEntry>();
        _visibleCount = 0;

        if (_resultCache.TryGetValue(cacheKey, out var cached))
        {
            _allResults = WithProbed(cached);
            _resultsKey = cacheKey;
            ApplyFilterAndReset();
            _btnQuery.Enabled = true;
            SetStatus(_allResults.Count == 0 ? "没有查询到驱动" : "查询完成");
            return;
        }

        Task<List<DriverEntry>> Lookup(int count) =>
            _nvidia.LookupAsync(ctx.Psid, ctx.Pfid, ctx.OsId, ctx.LangId, ctx.Studio, ctx.Dch, count, cts.Token, ctx.Windows);
        var quickTask = Lookup(QuickCount);
        var midTask = Lookup(MidCount);
        var fullTask = Lookup(FullCount);
        _ = midTask.ContinueWith(t => _ = t.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        _ = fullTask.ContinueWith(t => _ = t.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

        List<DriverEntry> quick;
        try
        {
            quick = await quickTask;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            cts.Cancel();
            if (seq != _querySeq) return;
            _btnQuery.Enabled = true;
            SetStatus("查询失败");
            MessageBox.Show(this, "查询失败：" + ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (seq != _querySeq) return;

        _allResults = quick;
        _resultsKey = cacheKey;
        ApplyFilterAndReset();
        _btnQuery.Enabled = true;

        if (quick.Count < QuickCount)
        {
            cts.Cancel();
            if (quick.Count == 0)
            {
                SetStatus("没有查询到驱动");
            }
            else
            {
                _resultCache[cacheKey] = quick.ToList();
                SetStatus("查询完成");
            }
            return;
        }

        SetStatus($"已显示 {quick.Count} 条，正在后台加载更多…");

        try
        {
            var mid = await midTask;
            if (seq != _querySeq) return;
            if (mid.Count > _allResults.Count)
            {
                MergeFullResults(mid);
                SetStatus($"已显示 {_allResults.Count} 条，正在后台加载更多…");
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch
        {
            if (seq != _querySeq) return;
        }

        if (seq != _querySeq) return;

        try
        {
            var full = await fullTask;
            if (seq != _querySeq) return;
            if (full.Count > 0) _resultCache[cacheKey] = full;
            if (full.Count > _allResults.Count) MergeFullResults(full);
            SetStatus("查询完成");
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            if (seq != _querySeq) return;
            SetStatus(_allResults.Count > quick.Count
                ? $"查询完成（仅加载到 {_allResults.Count} 条）"
                : "已加载部分结果（完整列表获取失败）");
        }
    }

    private async Task QueryAmdAsync()
    {
        var sel = ResolveSelection();
        if (sel == null || sel.Value.Product.Url.Length == 0)
        {
            MessageBox.Show(this, "请先从列表中选择显卡型号", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            _cmbModel.Focus();
            return;
        }
        var product = sel.Value.Product;
        EnsureFilterDefaults();
        var typeIdx = _cmbType.SelectedIndex;

        var seq = ++_querySeq;
        _queryCts?.Cancel();
        _queryCts?.Dispose();
        var cts = new CancellationTokenSource();
        _queryCts = cts;

        _btnQuery.Enabled = false;
        SetStatus("正在查询…");
        _statusRight.Text = "";
        _grid.Rows.Clear();
        _placeholderRow = null;
        _resultsKey = "";
        _emptyMessage = "没有匹配的结果";
        _allResults = new List<DriverEntry>();
        _filtered = new List<DriverEntry>();
        _visibleCount = 0;

        AmdProductPage page;
        try
        {
            page = await GetAmdPageAsync(product.Url).WaitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            if (seq != _querySeq) return;
            _btnQuery.Enabled = true;
            SetStatus("查询失败");
            MessageBox.Show(this, "查询失败：" + ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (seq != _querySeq) return;

        if (_amdOsForUrl != product.Url || _cmbOs.Items.Count == 0)
        {
            var keepOs = SelectedId(_cmbOs);
            _amdOsForUrl = product.Url;
            _amdOsSeq++;
            FillAmdOsCombo(page, keepOs, preferDetected: true);
        }

        if (page.Systems.Count == 0)
        {
            _btnQuery.Enabled = true;
            _emptyMessage = "该型号暂无驱动记录";
            ApplyFilterAndReset();
            SetStatus("该型号暂无驱动记录");
            return;
        }

        var osName = SelectedId(_cmbOs);
        var group = page.Systems.FirstOrDefault(s => s.Name == osName) ?? page.Systems.FirstOrDefault();
        if (group == null)
        {
            _btnQuery.Enabled = true;
            SetStatus("没有查询到驱动");
            return;
        }

        var key = string.Join("|", "A", product.Url, group.Name, typeIdx);
        List<DriverEntry> source;
        if (_resultCache.TryGetValue(key, out var cached))
        {
            source = cached.ToList();
        }
        else
        {
            IEnumerable<DriverEntry> query = group.Drivers;
            if (typeIdx == 1) query = query.Where(d => d.Status == DriverStatus.Recommended);
            else if (typeIdx == 2) query = query.Where(d => d.Status == DriverStatus.Optional);
            source = OrderVersions(query).ToList();
            _resultCache[key] = source.ToList();
        }

        _allResults = source;
        _resultsKey = key;
        _btnQuery.Enabled = true;

        if (source.Count == 0)
        {
            _emptyMessage = "没有符合条件的驱动";
            ApplyFilterAndReset();
            SetStatus("没有符合条件的驱动");
            return;
        }

        _emptyMessage = "没有匹配的结果";
        ApplyFilterAndReset();
        SetStatus("查询完成");
    }

    private bool IsNotebookSelection()
    {
        var model = _cmbModel.Text;
        var series = (_cmbSeries.SelectedItem as MenuNode)?.Name ?? "";
        var category = (_cmbCategory.SelectedItem as MenuNode)?.Name ?? "";
        return (model + " " + series + " " + category).Contains("notebook", StringComparison.OrdinalIgnoreCase)
               || model.Contains("laptop", StringComparison.OrdinalIgnoreCase);
    }

    private async Task ProbeVersionAsync()
    {
        if (_vendor == VendorKind.Amd)
        {
            _emptyMessage = "没有匹配的结果";
            ApplyFilterAndReset();
            SetStatus(_filtered.Count == 0 ? "没有匹配的结果" : $"筛选出 {_filtered.Count} 条");
            return;
        }
        if (_probing) return;
        var text = _txtVersion.Text.Trim();
        if (!VersionProbe.IsValidVersion(text))
        {
            SetStatus("请输入完整版本号，例如 552.22");
            _txtVersion.Focus();
            return;
        }

        EnsureOsForSelection();
        var ctx = BuildQueryContext();
        if (ctx == null) return;
        var probeLabel = DriverEntry.BuildTypeLabel(ctx.Studio, ctx.Dch, ctx.Windows, probed: true);

        if (_allResults.Any(d => string.Equals(d.Version, text, StringComparison.OrdinalIgnoreCase)
                                 && (d.IsProbed || d.Type == ctx.Label)))
        {
            _emptyMessage = "没有匹配的结果";
            ApplyFilterAndReset();
            SetStatus($"列表中找到 {text}");
            return;
        }

        var template = _resultsKey.Length > 0 && ctx.Key.Length > 0 && _resultsKey == ctx.Key
            ? _allResults.FirstOrDefault(d => d.Url.Length > 0 && !d.IsProbed)?.Url
            : null;

        var urls = VersionProbe.BuildCandidates(text, template, ctx.Studio, ctx.Dch, IsNotebookSelection(), ctx.OsName);
        if (urls.Count == 0)
        {
            SetStatus("当前选择无法搜索该版本");
            return;
        }

        _probing = true;
        _btnProbe.Enabled = false;
        SetStatus($"正在搜索 {text}…");
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        _probeCts = cts;
        try
        {
            var result = await _nvidia.ProbeAsync(text, urls, cts.Token);
            if (result == null)
            {
                _emptyMessage = $"未找到版本 {text}";
                ApplyFilterAndReset();
                var nonWindows = !VersionProbe.IsWindows(ctx.OsName);
                var hint = nonWindows && VersionProbe.NeedsFourParts(text)
                    ? "；Linux/FreeBSD 版本号需写全 4 段（如 550.54.14）"
                    : "";
                SetStatus($"NVIDIA 服务器未找到 {text}{hint}（已尝试 {urls.Count} 个地址）");
                return;
            }

            var entry = new DriverEntry
            {
                Version = text,
                Date = result.LastModified.HasValue
                    ? FormatDate(result.LastModified.Value.ToLocalTime())
                    : "",
                Type = probeLabel,
                Size = DownloadManager.FormatSize(result.SizeBytes),
                Url = result.Url,
                IsProbed = true
            };

            _allResults.RemoveAll(d => string.Equals(d.Version, text, StringComparison.OrdinalIgnoreCase)
                                      && d.IsProbed);
            _allResults.Add(entry);
            _allResults = OrderVersions(_allResults);

            _emptyMessage = "没有匹配的结果";
            if (_txtVersion.Text == text) ApplyFilterAndReset();
            else _txtVersion.Text = text;
            SetStatus($"已找到 {text}（{entry.Size}）");
        }
        catch (OperationCanceledException)
        {
            SetStatus($"搜索 {text} 超时");
        }
        catch (Exception ex)
        {
            SetStatus("搜索失败");
            MessageBox.Show(this, "搜索失败：" + ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _probing = false;
            _btnProbe.Enabled = true;
            if (ReferenceEquals(_probeCts, cts)) _probeCts = null;
            cts.Dispose();
        }
    }

    private List<DriverEntry> WithProbed(IEnumerable<DriverEntry> source)
    {
        var list = source.ToList();
        foreach (var probed in _allResults.Where(d => d.IsProbed))
        {
            if (!list.Any(d => string.Equals(d.Version, probed.Version, StringComparison.OrdinalIgnoreCase)
                               && d.IsProbed))
            {
                list.Add(probed);
            }
        }
        return OrderVersions(list);
    }

    private static List<DriverEntry> OrderVersions(IEnumerable<DriverEntry> list)
        => list.OrderByDescending(d => VersionKey(d.Version)).ToList();

    private static long VersionKey(string version)
    {
        var parts = version.Split('.');
        long key = 0;
        for (var i = 0; i < 4; i++)
        {
            long n = 0;
            if (i < parts.Length) long.TryParse(parts[i], out n);
            key = key * 1000 + Math.Clamp(n, 0, 999);
        }
        return key;
    }

    private static string FormatDate(DateTimeOffset date) => $"{date.Year}-{date.Month}-{date.Day}";

    private void MergeFullResults(List<DriverEntry> full)
    {
        full = WithProbed(full);
        var q = _txtVersion.Text.Trim();
        var filtered = q.Length == 0
            ? full.ToList()
            : full.Where(d => d.Version.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        var prefixSame = filtered.Count >= _visibleCount;
        for (var i = 0; prefixSame && i < _visibleCount; i++)
        {
            if (_filtered[i] != filtered[i]) prefixSame = false;
        }

        _allResults = full;
        if (prefixSame)
        {
            _filtered = filtered;
            if (_placeholderRow == null && _visibleCount < _filtered.Count) AppendNextPage();
            UpdateCountStatus();
            if (IsHandleCreated) BeginInvoke((Action)TryLoadMore);
        }
        else
        {
            ApplyFilterAndReset();
        }
    }

    private void ApplyFilterAndReset()
    {
        var q = _txtVersion.Text.Trim();
        _filtered = q.Length == 0
            ? _allResults.ToList()
            : _allResults.Where(d => d.Version.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        _visibleCount = 0;
        _grid.Rows.Clear();
        _placeholderRow = null;
        AppendNextPage();
        _grid.ClearSelection();
    }

    private void AppendNextPage()
    {
        if (_appending) return;
        _appending = true;
        try
        {
            _grid.SuspendLayout();
            RemovePlaceholder();

            if (_filtered.Count == 0)
            {
                if (_grid.Rows.Count == 0) AddMessageRow(_emptyMessage);
            }
            else
            {
                var next = Math.Min(_visibleCount + PageSize, _filtered.Count);
                for (var i = _visibleCount; i < next; i++) _grid.Rows.Add(CreateDataRow(_filtered[i]));
                _visibleCount = next;
                if (_visibleCount < _filtered.Count) AddPlaceholder();
            }
        }
        finally
        {
            _grid.ResumeLayout();
            _appending = false;
        }
        UpdateCountStatus();
    }

    private DataGridViewRow CreateDataRow(DriverEntry d)
    {
        var row = new DataGridViewRow { Height = S(32), Tag = d };
        row.CreateCells(_grid);
        row.Cells[0].Value = d.Version;
        row.Cells[1].Value = d.Date;
        row.Cells[2].Value = d.Type;
        row.Cells[3].Value = d.Size;
        if (d.DetailsUrl.Length == 0)
        {
            row.Cells[4] = new DataGridViewTextBoxCell { Value = "—" };
            row.Cells[4].Style.ForeColor = Muted;
            row.Cells[4].Style.SelectionForeColor = Muted;
        }
        if (d.Url.Length == 0)
        {
            row.Cells[5] = new DataGridViewTextBoxCell { Value = "—" };
            row.Cells[5].Style.ForeColor = Muted;
            row.Cells[5].Style.SelectionForeColor = Muted;
        }
        return row;
    }

    private void AddPlaceholder()
    {
        var row = new DataGridViewRow { Height = S(32) };
        row.CreateCells(_grid);
        row.Cells[4] = new DataGridViewTextBoxCell();
        row.Cells[5] = new DataGridViewTextBoxCell();
        row.Cells[0].Value = "↓ 继续滚动加载更多";
        row.DefaultCellStyle.ForeColor = Muted;
        row.DefaultCellStyle.Font = _italicSmallFont;
        row.DefaultCellStyle.SelectionBackColor = Theme.Window;
        row.DefaultCellStyle.SelectionForeColor = Muted;
        _grid.Rows.Add(row);
        _placeholderRow = row;
    }

    private void RemovePlaceholder()
    {
        if (_placeholderRow != null && _grid.Rows.Contains(_placeholderRow)) _grid.Rows.Remove(_placeholderRow);
        _placeholderRow = null;
    }

    private void AddMessageRow(string message)
    {
        var row = new DataGridViewRow { Height = S(32) };
        row.CreateCells(_grid);
        row.Cells[4] = new DataGridViewTextBoxCell();
        row.Cells[5] = new DataGridViewTextBoxCell();
        row.Cells[0].Value = message;
        row.DefaultCellStyle.ForeColor = Muted;
        _grid.Rows.Add(row);
    }

    private void TryLoadMore()
    {
        if (_appending || _placeholderRow == null) return;
        var first = _grid.FirstDisplayedScrollingRowIndex;
        if (first < 0) return;
        var last = first + _grid.DisplayedRowCount(false) - 1;
        var index = _grid.Rows.IndexOf(_placeholderRow);
        if (index < 0 || index > last) return;

        AppendNextPage();
        if (_placeholderRow != null && IsHandleCreated) BeginInvoke((Action)TryLoadMore);
    }

    private void Grid_CellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
        if (_grid.Rows[e.RowIndex].Tag is not DriverEntry entry) return;
        var column = _grid.Columns[e.ColumnIndex].Name;
        if (column == "colDetails") OpenUrl(entry.DetailsUrl);
        else if (column == "colDownload") StartDownloadAsync(entry);
    }

    private void StartDownloadAsync(DriverEntry entry)
    {
        if (entry.Url.Length == 0) return;

        var prefix = entry.Vendor == VendorKind.Amd ? "amd-driver-" : "nvidia-driver-";
        var fileName = prefix + entry.Version + ".exe";
        try
        {
            var name = Path.GetFileName(new Uri(entry.Url).LocalPath);
            if (name.Length > 0) fileName = name;
        }
        catch
        {
        }

        using var dlg = new SaveFileDialog
        {
            Title = "保存驱动程序",
            FileName = fileName,
            Filter = "驱动程序 (*.exe;*.msi;*.run;*.deb;*.rpm;*.zip;*.tar.xz)|*.exe;*.msi;*.run;*.deb;*.rpm;*.zip;*.tar.xz|所有文件 (*.*)|*.*",
            OverwritePrompt = true,
        };
        var downloads = _settings.DownloadDirectory;
        if (string.IsNullOrWhiteSpace(downloads) || !Directory.Exists(downloads))
        {
            downloads = AppSettings.DefaultDownloadDirectory;
        }
        if (Directory.Exists(downloads)) dlg.InitialDirectory = downloads;
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var path = dlg.FileName;
        var existing = _downloads.Snapshot().FirstOrDefault(t =>
            string.Equals(t.FilePath, path, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            OpenQueuePopup();
            SetStatus("该文件已在下载队列中");
            return;
        }

        var fallbackReferer = entry.Vendor == VendorKind.Amd
            ? "https://www.amd.com/"
            : "https://www.nvidia.cn/drivers/";
        var referer = string.IsNullOrWhiteSpace(entry.DetailsUrl) ? fallbackReferer : entry.DetailsUrl;
        _downloads.Enqueue(entry, path, referer);
        _baseStatus = $"已加入下载队列：{entry.Version}";
        UpdateDownloadUi();
    }

    private static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
        }
    }

    private void UpdateCountStatus()
    {
        _statusRight.Text = _filtered.Count > 0
            ? $"已显示 {Math.Min(_visibleCount, _filtered.Count)} / {_filtered.Count} 条"
            : "";
    }

    private void SetStatus(string text)
    {
        _baseStatus = text;
        if (_downloads.Snapshot().Count == 0) _statusLabel.Text = text;
    }
}
