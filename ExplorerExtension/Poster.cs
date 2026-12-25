using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Unimportable;

internal static class Poster
{
    internal static readonly Color Cream = Color.FromArgb(0xF8, 0xF5, 0xD4);
    internal static readonly Color Pink = Color.FromArgb(0xFF, 0x55, 0x88);
    internal static readonly Color Dark = Color.FromArgb(0x05, 0x04, 0x09);
    private static readonly PrivateFontCollection Fonts = new();
    private static readonly List<byte[]> Buffers = [];
    internal static readonly FontFamily Regular = LoadFace("Regular", "Londrina Solid");
    private static readonly FontFamily Black = LoadFace("Black", "Londrina Solid Black");

    [DllImport("gdi32.dll")]
    private static extern nint AddFontMemResourceEx(nint data, uint length, nint reserved, out uint count);

    private static FontFamily LoadFace(string weight, string name)
    {
        using var stream = typeof(Poster).Assembly.GetManifestResourceStream($"Fonts.LondrinaSolid-{weight}.ttf")
            ?? throw new InvalidDataException($"Missing font {name}.");
        var data = GC.AllocateArray<byte>(checked((int)stream.Length), pinned: true);
        stream.ReadExactly(data);
        Buffers.Add(data);
        var address = Marshal.UnsafeAddrOfPinnedArrayElement(data, 0);
        Fonts.AddMemoryFont(address, data.Length);
        if (AddFontMemResourceEx(address, (uint)data.Length, 0, out _) == 0)
            throw new InvalidDataException($"Could not load {name}.");
        return new FontFamily(name, Fonts);
    }

    internal static void Begin(Graphics g, float scale)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(scale, scale);
    }

    internal static void Shape(Graphics g, Color color, params PointF[] points)
    {
        using var brush = new SolidBrush(color);
        g.FillPolygon(brush, points);
    }

    internal static void Plus(Graphics g, float x, float y, float size)
    {
        using var pen = new Pen(Pink, size * .34f);
        g.DrawLine(pen, x - size / 2, y, x + size / 2, y);
        g.DrawLine(pen, x, y - size / 2, x, y + size / 2);
    }

    internal static void Text(Graphics g, string text, Color color, RectangleF area, bool heavy = true,
        bool center = true, bool stretch = false, float slant = 0, float stroke = 0, float spacing = 0, bool uniform = false)
    {
        if (string.IsNullOrEmpty(text))
            return;
        var face = heavy ? Black : Regular;
        using var outline = new GraphicsPath();
        using var format = StringFormat.GenericTypographic;
        if (spacing == 0)
            outline.AddString(text, face, 0, 80, Point.Empty, format);
        else
        {
            using var glyph = new GraphicsPath();
            var x = 0f;
            foreach (var c in text)
            {
                if (c == ' ')
                {
                    x += 20 + spacing;
                    continue;
                }
                glyph.Reset();
                glyph.AddString(c.ToString(), face, 0, 80, new PointF(x, 0), format);
                outline.AddPath(glyph, false);
                x = glyph.GetBounds().Right + (c == '/' ? 0 : spacing);
            }
        }
        var bounds = outline.GetBounds();
        if (bounds.Width == 0 || bounds.Height == 0)
            return;
        if (uniform)
        {
            using var sample = new GraphicsPath();
            sample.AddString("fg", face, 0, 80, Point.Empty, format);
            var metrics = sample.GetBounds();
            bounds.Y = metrics.Y;
            bounds.Height = metrics.Height;
        }
        var sy = area.Height / bounds.Height;
        var width = area.Width - slant * area.Height;
        var sx = stretch ? width / bounds.Width : Math.Min(width / bounds.Width, sy);
        if (!stretch)
            sy = Math.Min(sy, sx * 1.16f);
        var left = area.X + (center ? (width - bounds.Width * sx) / 2 : 0);
        var top = area.Y + (area.Height - bounds.Height * sy) / 2;
        using var transform = new Matrix(sx, 0, -slant * sy, sy,
            left - bounds.Left * sx + slant * bounds.Bottom * sy, top - bounds.Top * sy);
        outline.Transform(transform);
        if (stroke > 0)
        {
            using var pen = new Pen(color, stroke) { LineJoin = LineJoin.Round };
            g.DrawPath(pen, outline);
        }
        else
        {
            using var brush = new SolidBrush(color);
            g.FillPath(brush, outline);
        }
    }

    internal static void Indicator(Graphics g, float y, bool selected, bool highlighted)
    {
        var ink = highlighted ? Dark : Pink;
        using var ring = new Pen(ink, 2);
        using var brush = new SolidBrush(Cream);
        g.FillEllipse(brush, 12, y - 14, 28, 28);
        g.DrawEllipse(ring, 12, y - 14, 28, 28);
        if (!selected)
            return;
        using var tick = new Pen(ink, 3.3f);
        g.DrawLines(tick, new PointF[] { new(18.5f, y), new(24, y + 5.5f), new(33.5f, y - 5.5f) });
    }
}

internal sealed class PosterButton : Button
{
    private readonly bool close;
    private bool hover;
    private bool down;

    internal PosterButton(string title, bool close = false)
    {
        this.close = close;
        Text = title;
        AccessibleName = title;
        Cursor = Cursors.Hand;
        BackColor = Poster.Cream;
        ForeColor = Poster.Pink;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        TabStop = !close;
        DoubleBuffered = true;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = e.Button == MouseButtons.Left; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Poster.Cream);
        var scale = DeviceDpi / 96f;
        Poster.Begin(g, scale);
        var w = Width / scale;
        var h = Height / scale;
        var active = Enabled && (hover || down);
        if (close)
        {
            if (active)
            {
                using var background = new SolidBrush(Poster.Dark);
                g.FillRectangle(background, 2, 2, w - 4, h - 4);
            }
            using var pen = new Pen(active && !down ? Poster.Cream : Poster.Pink, 2.8f);
            g.DrawLine(pen, w / 2 - 6, h / 2 - 6, w / 2 + 6, h / 2 + 6);
            g.DrawLine(pen, w / 2 + 6, h / 2 - 6, w / 2 - 6, h / 2 + 6);
            return;
        }

        var ink = Focused && ShowFocusCues ? Poster.Dark : Poster.Pink;
        if (active)
        {
            using var fill = new SolidBrush(Poster.Dark);
            g.FillRectangle(fill, 3, 3, w - 6, h - 6);
            ink = down ? Poster.Pink : Poster.Cream;
        }
        var label = "// " + Text.ToLowerInvariant() + (Text.EndsWith('…') ? "" : ".");
        var height = h > 42 ? 23 : 17;
        Poster.Text(g, label, ink, new(12, (h - height) / 2, w - 24, height), false, spacing: 7);
    }
}

internal sealed class ArchiveToggle : CheckBox
{
    private bool hover;

    internal ArchiveToggle(string label, bool enabled)
    {
        Text = label;
        AccessibleName = Text;
        AutoSize = false;
        Appearance = Appearance.Button;
        FlatStyle = FlatStyle.Flat;
        BackColor = Poster.Cream;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        Checked = enabled;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Poster.Cream);
        var scale = DeviceDpi / 96f;
        Poster.Begin(g, scale);
        var w = Width / scale;
        var mid = Height / scale / 2;
        Poster.Indicator(g, mid, Checked, hover || Focused && ShowFocusCues);
        Poster.Text(g, Text, Poster.Pink, new(54, mid - 8, w - 56, 20), false, false, spacing: 3);
    }
}

internal sealed class MenuChoice : RadioButton
{
    private readonly string detail;
    private bool hover;

    internal MenuChoice(string title, string detail)
    {
        Text = title;
        this.detail = detail;
        AccessibleName = title + ". " + detail;
        Appearance = Appearance.Button;
        FlatStyle = FlatStyle.Flat;
        BackColor = Poster.Cream;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Poster.Cream);
        var scale = DeviceDpi / 96f;
        Poster.Begin(g, scale);
        var w = Width / scale;
        var h = Height / scale;
        var active = Enabled && (hover || Focused && ShowFocusCues);
        var ink = active ? Poster.Dark : Checked ? Poster.Cream : Poster.Pink;
        using var shape = new GraphicsPath();
        var d = h - 6;
        shape.AddArc(3, 3, d, d, 90, 180);
        shape.AddArc(w - d - 3, 3, d, d, 270, 90);
        shape.AddLine(w - 3, h / 2, w - 3, h - 3);
        shape.CloseFigure();
        using var fill = new SolidBrush(Checked ? Poster.Pink : Poster.Cream);
        using var edge = new Pen(Poster.Pink, 2);
        g.FillPath(fill, shape);
        g.DrawPath(edge, shape);
        Poster.Indicator(g, h / 2, Checked, active);
        Poster.Text(g, Text, ink, new(54, 14, w - 78, 20), center: false, slant: .18f, spacing: 4);
        Poster.Text(g, detail, ink, new(54, 41, w - 66, 15), false, false, spacing: 3);
    }
}
