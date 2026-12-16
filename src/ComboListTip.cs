using System.Runtime.InteropServices;

namespace GraphicsDriverAssistant;

internal sealed class ComboListTip
{
    private readonly Control _owner;
    private readonly ComboBox _combo;
    private readonly ToolTip _tips;
    private readonly Func<int, int> _px;
    private ListHook? _hook;
    private IntPtr _listHwnd;
    private int _tipIndex = -1;
    private bool _tracking;

    public ComboListTip(Control owner, ComboBox combo, ToolTip tips, Func<int, int> px)
    {
        _owner = owner;
        _combo = combo;
        _tips = tips;
        _px = px;
        combo.DropDownWidth = combo.Width;
        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.ItemHeight = combo.Font.Height + px(4);
        combo.DrawItem += OnDrawItem;
        if (combo.DropDownStyle == ComboBoxStyle.DropDown)
        {
            combo.HandleCreated += (_, _) => ApplyEditMargin();
            if (combo.IsHandleCreated) ApplyEditMargin();
        }
        combo.DropDown += (_, _) => OnDropDown();
        combo.DropDownClosed += (_, _) =>
        {
            HideTip();
            Unhook();
        };
    }

    private void OnDrawItem(object? sender, DrawItemEventArgs e)
    {
        var back = _combo.BackColor;
        var fore = _combo.ForeColor;
        var hasItem = e.Index >= 0 && e.Index < _combo.Items.Count;
        if (hasItem)
        {
            var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected
                           && (e.State & DrawItemState.ComboBoxEdit) == 0;
            if (selected)
            {
                back = Theme.SelectionBack;
                fore = Theme.Ink;
            }
        }
        using (var brush = new SolidBrush(back))
        {
            e.Graphics.FillRectangle(brush, e.Bounds);
        }
        if (!hasItem) return;
        var pad = _px(4);
        var rect = new Rectangle(e.Bounds.X + pad, e.Bounds.Y, Math.Max(0, e.Bounds.Width - pad * 2), e.Bounds.Height);
        var text = _combo.Items[e.Index]?.ToString() ?? "";
        TextRenderer.DrawText(e.Graphics, text, _combo.Font, rect, fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }

    private void ApplyEditMargin()
    {
        try
        {
            var info = new COMBOBOXINFO { cbSize = Marshal.SizeOf<COMBOBOXINFO>() };
            SendMessageInfo(_combo.Handle, CB_GETCOMBOBOXINFO, IntPtr.Zero, ref info);
            if (info.hwndItem == IntPtr.Zero) return;
            SendMessage(info.hwndItem, EM_SETMARGINS, (IntPtr)EC_LEFTMARGIN, (IntPtr)Math.Max(1, _px(7)));
        }
        catch
        {
        }
    }

    private void OnDropDown()
    {
        _tipIndex = -1;
        _tracking = false;
        Attach();
        if (_listHwnd == IntPtr.Zero && _owner.IsHandleCreated)
        {
            _owner.BeginInvoke((Action)(() =>
            {
                if (_combo.DroppedDown) Attach();
            }));
        }
    }

    private void Attach()
    {
        try
        {
            var info = new COMBOBOXINFO { cbSize = Marshal.SizeOf<COMBOBOXINFO>() };
            SendMessageInfo(_combo.Handle, CB_GETCOMBOBOXINFO, IntPtr.Zero, ref info);
            if (info.hwndList == IntPtr.Zero) return;
            if (_hook != null && _hook.Handle == info.hwndList) return;
            try { _hook?.ReleaseHandle(); } catch { }
            _hook = new ListHook(this);
            _hook.AssignHandle(info.hwndList);
            _listHwnd = info.hwndList;
        }
        catch
        {
            _hook = null;
            _listHwnd = IntPtr.Zero;
        }
    }

    private void Unhook()
    {
        _tracking = false;
        _tipIndex = -1;
        try { _hook?.ReleaseHandle(); } catch { }
        _hook = null;
        _listHwnd = IntPtr.Zero;
    }

    private void HideTip()
    {
        _tipIndex = -1;
        if (_hook != null)
        {
            try { _tips.Hide(_hook); } catch { }
        }
    }

    private void OnListMouseMove(IntPtr lParam)
    {
        if (_listHwnd == IntPtr.Zero) return;
        if (!_tracking)
        {
            var tme = new TRACKMOUSEEVENT
            {
                cbSize = Marshal.SizeOf<TRACKMOUSEEVENT>(),
                dwFlags = 2,
                hwndTrack = _listHwnd,
            };
            TrackMouseEvent(ref tme);
            _tracking = true;
        }

        var res = SendMessage(_listHwnd, LB_ITEMFROMPOINT, IntPtr.Zero, lParam);
        var idx = (int)(res.ToInt64() & 0xFFFF);
        var outside = ((res.ToInt64() >> 16) & 0xFFFF) != 0;
        if (outside || idx < 0 || idx >= _combo.Items.Count)
        {
            HideTip();
            return;
        }

        var text = _combo.Items[idx]?.ToString() ?? "";
        if (!IsTruncated(text))
        {
            HideTip();
            return;
        }
        if (idx == _tipIndex) return;

        HideTip();
        _tipIndex = idx;

        var raw = lParam.ToInt64();
        var pt = new Point((short)(raw & 0xFFFF), (short)((raw >> 16) & 0xFFFF));
        ClientToScreen(_listHwnd, ref pt);
        pt = _owner.PointToClient(pt);
        _tips.Show(text, _owner, new Point(pt.X + _px(14), pt.Y + _px(24)), 60000);
    }

    private bool IsTruncated(string text)
    {
        if (_listHwnd == IntPtr.Zero) return false;
        if (!GetClientRect(_listHwnd, out var rc)) return false;
        var avail = rc.Right - rc.Left - _px(10);
        var size = TextRenderer.MeasureText(text, _combo.Font, new Size(8192, 1024),
            TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        return size.Width > avail;
    }

    private sealed class ListHook : NativeWindow
    {
        private readonly ComboListTip _tip;

        public ListHook(ComboListTip tip) => _tip = tip;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0200)
            {
                _tip.OnListMouseMove(m.LParam);
            }
            else if (m.Msg == 0x02A3)
            {
                _tip.HideTip();
            }
            base.WndProc(ref m);
        }
    }

    private const int CB_GETCOMBOBOXINFO = 0x0164;
    private const int LB_ITEMFROMPOINT = 0x01A9;
    private const int EM_SETMARGINS = 0x00D3;
    private const int EC_LEFTMARGIN = 0x0001;

    [StructLayout(LayoutKind.Sequential)]
    private struct COMBOBOXINFO
    {
        public int cbSize;
        public RECT rcItem;
        public RECT rcButton;
        public int stateButton;
        public IntPtr hwndCombo;
        public IntPtr hwndItem;
        public IntPtr hwndList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TRACKMOUSEEVENT
    {
        public int cbSize;
        public int dwFlags;
        public IntPtr hwndTrack;
        public int dwHoverTime;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessageInfo(IntPtr hWnd, int msg, IntPtr wParam, ref COMBOBOXINFO lParam);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref Point pt);

    [DllImport("user32.dll")]
    private static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT tme);
}
