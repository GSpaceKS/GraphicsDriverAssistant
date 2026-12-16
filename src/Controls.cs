using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace GraphicsDriverAssistant;

internal static class UiGfx
{
    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Max(0.1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

public sealed class FlatProgressBar : Control
{
    private double _value;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Value
    {
        get => _value;
        set
        {
            var v = Math.Clamp(value, 0, 1);
            if (Math.Abs(v - _value) > 0.0004)
            {
                _value = v;
                Invalidate();
            }
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color TrackColor { get; set; } = Theme.QueueTrack;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get; set; } = Theme.Accent;

    public FlatProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0, 0, Width, Height);
        using (var track = new SolidBrush(TrackColor))
        using (var path = UiGfx.RoundRect(rect, Height / 2f))
        {
            g.FillPath(track, path);
        }

        var w = (float)(Width * _value);
        if (w <= 0.5f) return;
        var fillRect = new RectangleF(0, 0, Math.Max(w, Height), Height);
        using var fill = new SolidBrush(FillColor);
        using var fillPath = UiGfx.RoundRect(fillRect, Height / 2f);
        g.FillPath(fill, fillPath);
    }
}

public sealed class ToggleSwitch : Control
{
    private bool _checked;

    public event EventHandler? CheckedChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        BackColor = Theme.Window;
        TabStop = true;
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        Focus();
        Checked = !Checked;
    }

    protected override bool IsInputKey(Keys keyData) => keyData == Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space)
        {
            Checked = !Checked;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
        var track = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using var path = UiGfx.RoundRect(track, (Height - 1f) / 2f);
        using var fill = new SolidBrush(_checked ? Theme.Accent : (Theme.IsDark ? Color.FromArgb(0x55, 0x55, 0x55) : Color.FromArgb(0xCD, 0xCD, 0xCD)));
        g.FillPath(fill, path);
        var pad = 2.5f;
        var knob = Height - pad * 2;
        var x = _checked ? Width - knob - pad : pad;
        using var knobBrush = new SolidBrush(Color.White);
        g.FillEllipse(knobBrush, x, pad, knob, knob);
    }
}

public sealed class DownloadCapsule : Control
{
    private readonly float _scale;
    private readonly Font _font;
    private string _label = "";
    private double _progress;
    private bool _active;
    private bool _expanded;

    public DownloadCapsule(float scale, Font font)
    {
        _scale = scale;
        _font = font;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        Cursor = Cursors.Hand;
        Height = Px(23);
        Width = Px(120);
    }

    private int Px(float v) => (int)Math.Round(v * _scale);

    public void SetState(string label, double progress, bool active, bool expanded)
    {
        var changed = label != _label || Math.Abs(progress - _progress) > 0.001 ||
                      active != _active || expanded != _expanded;
        _label = label;
        _progress = Math.Clamp(progress, 0, 1);
        _active = active;
        _expanded = expanded;
        var textWidth = TextRenderer.MeasureText(label, _font).Width;
        var width = Px(10) + Px(46) + Px(6) + textWidth + Px(4) + Px(12) + Px(8);
        if (Width != width) Width = width;
        if (changed) Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);

        var pill = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using (var path = UiGfx.RoundRect(pill, (Height - 1f) / 2f))
        using (var fill = new SolidBrush(Theme.InputBack))
        using (var border = new Pen(Theme.Border, 1f))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }

        float barX = Px(10), barW = Px(46), barH = Math.Max(3, Px(4));
        var barRect = new RectangleF(barX, (Height - barH) / 2f, barW, barH);
        using (var track = new SolidBrush(Theme.QueueTrack))
        using (var path = UiGfx.RoundRect(barRect, barH / 2f))
        {
            g.FillPath(track, path);
        }
        var fw = (float)(barW * _progress);
        if (fw > 0.5f)
        {
            using var fill = new SolidBrush(_active ? Theme.Accent : Theme.Muted);
            using var path = UiGfx.RoundRect(new RectangleF(barX, barRect.Y, Math.Max(fw, barH), barH), barH / 2f);
            g.FillPath(fill, path);
        }

        var textX = barX + barW + Px(6);
        var textY = (Height - _font.Height) / 2 - Px(1);
        TextRenderer.DrawText(g, _label, _font, new Point((int)textX, textY),
            Theme.Ink, BackColor, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

        var cx = Width - Px(13);
        var cy = Height / 2f;
        using var pen = new Pen(Theme.Muted, Math.Max(1f, 1.25f * _scale))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        if (_expanded)
        {
            g.DrawLines(pen, new[]
            {
                new PointF(cx - Px(4), cy - Px(1.5f)),
                new PointF(cx, cy + Px(2.5f)),
                new PointF(cx + Px(4), cy - Px(1.5f))
            });
        }
        else
        {
            g.DrawLines(pen, new[]
            {
                new PointF(cx - Px(4), cy + Px(2f)),
                new PointF(cx, cy - Px(2f)),
                new PointF(cx + Px(4), cy + Px(2f))
            });
        }
    }
}