using System.Drawing.Drawing2D;

namespace CatchLive;

/// <summary>The colours and controls every window of the app is made of.</summary>
internal static class Ui
{
    /// <summary>From the back forwards: the window, the column on the left, a group of settings, and a button or box in one.</summary>
    public static readonly Color back = Color.FromArgb(20, 21, 26), side = Color.FromArgb(26, 28, 34), panel = Color.FromArgb(30, 32, 39), field = Color.FromArgb(44, 47, 57), line = Color.FromArgb(66, 70, 82),
        text = Color.FromArgb(244, 245, 247), muted = Color.FromArgb(166, 172, 185), good = Color.FromArgb(95, 211, 138), wait = Color.FromArgb(242, 184, 75), bad = Color.FromArgb(255, 125, 138), notLive = Color.FromArgb(255, 158, 100);

    /// <summary>The overlay's accent colour, which marks what's chosen in the app too.</summary>
    public static Color Accent = text;

    /// <summary>How wide a page and everything in it is, and how wide a row in a <see cref="Group"/> is.</summary>
    public const int PageWidth = 470, RowWidth = PageWidth - 2 * 14;

    public static TableLayoutPanel column() => new() { ColumnCount = 1, AutoSize = true, Margin = Padding.Empty };

    public static FlowLayoutPanel row() => new() { AutoSize = true, WrapContents = false, Margin = Padding.Empty };

    public static TextLabel heading(string title) => new BoldLabel { Text = title, AutoSize = true, Margin = new Padding(0, 14, 0, 4) };

    public static TextLabel label(string name) => new() { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 10, 0) };

    public static TextLabel hint(string words, Color? colour = null, int width = PageWidth) =>
        new() { Text = words, AutoSize = true, MaximumSize = new Size(width, 0), ForeColor = colour ?? muted, Margin = new Padding(0, 6, 0, 0) };

    public static PushButton button(string name, Action onClick)
    {
        var b = new PushButton { Text = name, Margin = new Padding(0, 0, 8, 0) };
        b.Click += (_, _) => onClick();
        return b;
    }

    /// <summary>A table with a fixed width: the first column takes what the others leave.</summary>
    public static TableLayoutPanel wide(int width, int columns)
    {
        var table = new TableLayoutPanel { ColumnCount = columns, AutoSize = true, Margin = Padding.Empty, MinimumSize = new Size(width, 0), MaximumSize = new Size(width, 0) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 1; i < columns; i++) table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return table;
    }

    /// <summary>A row in a <see cref="Group"/>: a name, what it does under it, and its controls at the right edge.</summary>
    public static TableLayoutPanel setting(string name, string? what, params Control[] controls)
    {
        var table = wide(RowWidth, 1 + controls.Length);
        table.MinimumSize = new Size(RowWidth, 32);
        var words = column();
        words.Anchor = AnchorStyles.Left;
        words.Controls.Add(new TextLabel { Text = name, AutoSize = true, Margin = Padding.Empty });
        if (what != null) words.Controls.Add(new TextLabel { Text = what, AutoSize = true, ForeColor = muted, Margin = new Padding(0, 1, 0, 0) });
        table.Controls.Add(words);
        foreach (var c in controls)
        {
            c.Anchor = AnchorStyles.Right;
            c.Margin = new Padding(8, 0, 0, 0);
            table.Controls.Add(c);
        }
        return table;
    }

    public static Color onTop(Color colour) => colour.R * 0.299 + colour.G * 0.587 + colour.B * 0.114 > 140 ? Color.Black : Color.White;

    /// <summary>The colour, or a lighter version of it when it's too dark to read as text on a button (4.5:1).</summary>
    public static Color readable(Color colour)
    {
        static double light(Color c)
        {
            static double part(int v) => v <= 10 ? v / 3294.6 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * part(c.R) + 0.7152 * part(c.G) + 0.0722 * part(c.B) + 0.05;
        }
        while (light(colour) / light(field) < 4.5)
            colour = Color.FromArgb(colour.R + (255 - colour.R + 9) / 10, colour.G + (255 - colour.G + 9) / 10, colour.B + (255 - colour.B + 9) / 10);
        return colour;
    }

    public static Color mix(Color a, Color b, float share) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * share), (int)(a.G + (b.G - a.G) * share), (int)(a.B + (b.B - a.B) * share));

    public static Color behind(Control c) => c.Parent?.BackColor ?? back;

    public static bool hovered(Control c) => c.ClientRectangle.Contains(c.PointToClient(Control.MousePosition));

    /// <summary>The corner is never more than half the shape: rounding for the screen's scaling can make it that, and the path then crosses itself.</summary>
    public static GraphicsPath rounded(RectangleF r, float corner)
    {
        // Nor is the shape empty, as it can be for a moment while the window is laid out: Windows throws on that.
        (r.Width, r.Height) = (Math.Max(r.Width, 1), Math.Max(r.Height, 1));
        float round = 2 * Math.Min(corner, Math.Min(r.Width, r.Height) / 2);
        var path = new GraphicsPath();
        path.AddRoundedRectangle(r, new SizeF(round, round));
        return path;
    }

    public static void fillRound(Graphics g, RectangleF r, float corner, Color fill)
    {
        using var path = rounded(r, corner);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
    }

    /// <summary>An outline inside the rectangle's edge.</summary>
    public static void drawRound(Graphics g, RectangleF r, float corner, Color colour, float thick)
    {
        r.Inflate(-thick / 2, -thick / 2);
        using var path = rounded(r, corner);
        using var pen = new Pen(colour, thick);
        g.DrawPath(pen, path);
    }

    public static void smooth(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
    }

    /// <summary>The arrow that says there's a list to open.</summary>
    public static void drawChevron(Graphics g, float x, float y, float u)
    {
        using var pen = new Pen(muted, 1.5f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(pen, [new PointF(x, y), new PointF(x + 4 * u, y + 4 * u), new PointF(x + 8 * u, y)]);
    }

    public static void drawTick(Graphics g, RectangleF box, Color colour)
    {
        using var pen = new Pen(colour, box.Width / 7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        PointF at(float x, float y) => new(box.X + box.Width * x, box.Y + box.Height * y);
        g.DrawLines(pen, [at(0.24f, 0.52f), at(0.43f, 0.71f), at(0.77f, 0.31f)]);
    }
}

/// <summary>A label whose text starts right at its edge. Windows' own leaves room beside it, so it never lines up with boxes and buttons.</summary>
internal class TextLabel : Label
{
    public TextLabel() => UseMnemonic = false;

    private const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    /// <summary>Also breaks a word that is too long for a line, like a file path.</summary>
    private const TextFormatFlags wrap = flags | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;

    public override Size GetPreferredSize(Size proposed)
    {
        var size = TextRenderer.MeasureText(Text, Font, new Size(MaximumSize.Width > 0 ? MaximumSize.Width : int.MaxValue, int.MaxValue), wrap);
        return new Size(size.Width + 1, size.Height);
    }

    protected override void OnPaint(PaintEventArgs e) =>
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, AutoSize ? wrap : flags | TextFormatFlags.EndEllipsis);
}

/// <summary>A label in the window's font, bold and maybe larger. Follows it when the window moves to a screen with another scaling.</summary>
internal sealed class BoldLabel(float scale = 1) : TextLabel
{
    protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); follow(); }
    protected override void OnParentFontChanged(EventArgs e) { base.OnParentFontChanged(e); follow(); }
    private void follow() { if (Parent != null) Font = new Font(Parent.Font.FontFamily, Parent.Font.Size * scale, FontStyle.Bold); }
}

/// <summary>Settings that belong together, on one rounded panel with a line between them.</summary>
internal sealed class Group : TableLayoutPanel
{
    /// <summary>Rows that belong to the one above them, without a line between.</summary>
    private readonly HashSet<Control> joined = [];

    public Group()
    {
        ColumnCount = 1;
        AutoSize = true;
        BackColor = Ui.panel;
        Padding = new Padding(14, 4, 14, 4);
        Margin = new Padding(0, 10, 0, 0);
        MinimumSize = MaximumSize = new Size(Ui.PageWidth, 0);
        DoubleBuffered = true;
    }

    public void Add(Control c, bool join = false)
    {
        c.Margin = new Padding(0, join ? 0 : 8, 0, 8);
        if (join) joined.Add(c);
        Controls.Add(c);
        c.VisibleChanged += (_, _) => Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.behind(this));
        Ui.smooth(g);
        Ui.fillRound(g, ClientRectangle, LogicalToDeviceUnits(8), BackColor);
        if (ColumnCount > 1) return; // beside each other
        g.SmoothingMode = SmoothingMode.None;
        using var brush = new SolidBrush(Ui.mix(Ui.panel, Ui.line, 0.55f));
        bool first = true;
        foreach (Control c in Controls)
        {
            if (!c.Visible) continue;
            if (!first && !joined.Contains(c)) g.FillRectangle(brush, Padding.Left, c.Top - c.Margin.Top, Width - Padding.Horizontal, LogicalToDeviceUnits(1));
            first = false;
        }
    }
}

/// <summary>A line of text in a box as tall as the buttons beside it: to copy, or to change.</summary>
internal sealed class Field : Control
{
    public readonly TextBox Box;

    public Field(string words, string name, bool readOnly = false)
    {
        BackColor = Ui.back;
        Size = new Size(100, 30);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false); // the text inside is what gets the focus
        TabStop = false;
        Box = new TextBox { Text = words, ReadOnly = readOnly, TabStop = !readOnly, BackColor = Ui.back, ForeColor = Ui.text, BorderStyle = BorderStyle.None, AccessibleName = name };
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Box.SizeChanged += (_, _) => PerformLayout(); // its height follows the font, which it gets later
        VisibleChanged += (_, _) => PerformLayout(); // on a tab that wasn't open yet, that's not until it shows
        Layout += (_, _) => Box.SetBounds(LogicalToDeviceUnits(9), (Height - Box.Height) / 2, Width - LogicalToDeviceUnits(18), Box.Height);
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Box.Focus(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Ui.behind(this));
        Ui.smooth(e.Graphics);
        Ui.fillRound(e.Graphics, ClientRectangle, LogicalToDeviceUnits(6), BackColor);
        Ui.drawRound(e.Graphics, ClientRectangle, LogicalToDeviceUnits(6), Box.Focused ? Ui.text : Ui.line, LogicalToDeviceUnits(1));
    }
}

/// <summary>A button. The filled <see cref="Primary"/> one is the thing to do next.</summary>
internal class PushButton : Button
{
    private bool clicked, down;
    public bool Primary;
    /// <summary>Its own colour, for on the accent coloured bar.</summary>
    public Color? Fill;

    public PushButton()
    {
        AutoSize = true;
        FlatStyle = FlatStyle.Flat;
        ForeColor = Ui.text;
        Cursor = Cursors.Hand;
    }

    /// <summary>Focused without a click, so it needs to show where the keyboard is.</summary>
    protected bool KeyboardFocus => Focused && !clicked;

    public override Size GetPreferredSize(Size proposed)
    {
        var size = TextRenderer.MeasureText(Text, Font);
        return new Size(Math.Max(MinimumSize.Width, size.Width + LogicalToDeviceUnits(20)), LogicalToDeviceUnits(30));
    }

    protected override void OnGotFocus(EventArgs e) { clicked = MouseButtons != MouseButtons.None; base.OnGotFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e) { clicked = false; Invalidate(); base.OnKeyDown(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); }

    /// <summary>The colour, a bit lighter (or darker, when it's light already) under the mouse and more so when pressed.</summary>
    protected Color React(Color colour)
    {
        float share = !Enabled || !Ui.hovered(this) ? 0 : down ? 0.22f : 0.1f;
        return Ui.mix(colour, Ui.onTop(colour), share);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.behind(this));
        Ui.smooth(g);
        var fill = !Enabled ? Ui.mix(Ui.behind(this), Ui.field, 0.5f) : Fill ?? (Primary ? Ui.Accent : Ui.field);
        float corner = LogicalToDeviceUnits(6);
        Ui.fillRound(g, ClientRectangle, corner, React(fill));
        if (KeyboardFocus)
        {
            Ui.drawRound(g, ClientRectangle, corner, Ui.text, LogicalToDeviceUnits(2));
            // A second line in the button's own dark, so it shows on a light accent too.
            var inside = (RectangleF)ClientRectangle;
            inside.Inflate(-LogicalToDeviceUnits(2), -LogicalToDeviceUnits(2));
            Ui.drawRound(g, inside, corner - LogicalToDeviceUnits(2), Ui.back, LogicalToDeviceUnits(1));
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, !Enabled ? Ui.muted : Fill == null && !Primary ? Ui.text : Ui.onTop(fill), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>One of a few things to choose from, with a line about it. A button, since choosing it can ask or fail first.</summary>
internal sealed class ChoiceButton : PushButton
{
    public bool Chosen, Menu;
    public string Note = "", Extra = "";
    public Color NoteColour = Ui.muted;

    /// <summary>Lower without a note.</summary>
    public override Size GetPreferredSize(Size proposed) => new(MinimumSize.Width, LogicalToDeviceUnits(Note == "" ? 32 : 50));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int u(int v) => LogicalToDeviceUnits(v);
        g.Clear(Ui.behind(this));
        Ui.smooth(g);
        var accent = Ui.readable(Ui.Accent);
        var fill = React(Chosen ? Ui.field : Ui.behind(this));
        Ui.fillRound(g, ClientRectangle, u(6), fill);
        if (KeyboardFocus) Ui.drawRound(g, ClientRectangle, u(6), Ui.text, u(2));

        var ring = new RectangleF(u(10), u(9), u(14), u(14));
        Ui.drawRound(g, ring, u(7), Chosen ? accent : Ui.muted, LogicalToDeviceUnits(1) * 1.5f);
        if (Chosen)
        {
            using var dot = new SolidBrush(accent);
            g.FillEllipse(dot, RectangleF.Inflate(ring, -u(4), -u(4)));
        }
        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        int left = u(33), right = Width - u(10);
        if (Menu)
        {
            Ui.drawChevron(g, right - u(9), u(14), u(1));
            right -= u(18);
        }
        if (Extra != "")
        {
            int width = TextRenderer.MeasureText(g, Extra, Font, Size, flags).Width;
            TextRenderer.DrawText(g, Extra, Font, new Rectangle(right - width, u(7), width, u(18)), Ui.muted, flags);
            right -= width + u(8);
        }
        using var bold = new Font(Font, Chosen ? FontStyle.Bold : FontStyle.Regular);
        TextRenderer.DrawText(g, Text, bold, new Rectangle(left, u(7), right - left, u(18)), Ui.text, flags);
        TextRenderer.DrawText(g, Note, Font, new Rectangle(left, u(25), Width - left - u(6), u(18)), NoteColour, flags);
    }
}

/// <summary>An on/off switch that is the whole row, so clicking its name works too. Or only the switch, with <see cref="Bare"/>.</summary>
internal sealed class Toggle : CheckBox
{
    public bool Bare;

    public Toggle() => (AutoSize, Cursor) = (true, Cursors.Hand);

    public override Size GetPreferredSize(Size proposed) =>
        Bare ? new Size(LogicalToDeviceUnits(38), LogicalToDeviceUnits(22)) : new Size(MinimumSize.Width, LogicalToDeviceUnits(24));

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int u(int v) => LogicalToDeviceUnits(v);
        g.Clear(Ui.behind(this));
        Ui.smooth(g);
        var track = new RectangleF(Width - u(38), (Height - u(20)) / 2, u(38), u(20));
        bool hover = Ui.hovered(this);
        var fill = Checked ? Ui.Accent : Ui.field;
        Ui.fillRound(g, track, u(10), hover ? Ui.mix(fill, Ui.onTop(fill), 0.1f) : fill);
        // The outline keeps it visible when the accent is as dark as the panel.
        bool focus = Focused && ShowFocusCues;
        Ui.drawRound(g, track, u(10), focus ? Ui.text : Checked ? Ui.readable(Ui.Accent) : Ui.muted, u(focus ? 2 : 1));
        using (var knob = new SolidBrush(Checked ? Ui.onTop(Ui.Accent) : Ui.text))
            g.FillEllipse(knob, Checked ? track.Right - u(16) : track.X + u(4), track.Y + u(4), u(12), u(12));
        if (Bare) return;
        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width - u(48), Height), Ui.text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>A checkbox in the accent colour, like the rest of the window; Windows always draws its own in blue.</summary>
internal sealed class AccentCheck : CheckBox
{
    public AccentCheck() => (AutoSize, Cursor) = (true, Cursors.Hand);

    public override Size GetPreferredSize(Size proposed)
    {
        var size = TextRenderer.MeasureText(Text, Font);
        return new Size(size.Width + LogicalToDeviceUnits(22), size.Height + LogicalToDeviceUnits(8));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.behind(this));
        Ui.smooth(g);
        int side = LogicalToDeviceUnits(16);
        var box = new RectangleF(0, (Height - side) / 2, side, side);
        Ui.fillRound(g, box, LogicalToDeviceUnits(4), Checked ? Ui.Accent : Ui.field);
        Ui.drawRound(g, box, LogicalToDeviceUnits(4), Checked ? Ui.readable(Ui.Accent) : Ui.hovered(this) ? Ui.text : Ui.muted, LogicalToDeviceUnits(1));
        if (Checked) Ui.drawTick(g, box, Ui.onTop(Ui.Accent));
        var words = new Rectangle(LogicalToDeviceUnits(20), 0, Width - LogicalToDeviceUnits(20), Height);
        TextRenderer.DrawText(g, Text, Font, words, Ui.text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) Ui.drawRound(g, ClientRectangle, LogicalToDeviceUnits(4), Ui.text, LogicalToDeviceUnits(1));
    }
}

/// <summary>A list to pick from, drawn like the buttons.</summary>
internal sealed class DropDown : ComboBox
{
    public DropDown()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 24;
        FlatStyle = FlatStyle.Flat;
        (BackColor, ForeColor) = (Ui.field, Ui.text);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    /// <summary>Makes the closed list as tall as a button. Set per screen: Windows Forms doesn't scale it.</summary>
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); grow(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); grow(); }

    private void grow()
    {
        ItemHeight = LogicalToDeviceUnits(24);
        Parent?.PerformLayout(); // or it stays where the lower one was
    }

    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    // A setting shouldn't change because the mouse was over it.
    protected override void OnMouseWheel(MouseEventArgs e) { if (!DroppedDown) ((HandledMouseEventArgs)e).Handled = true; else base.OnMouseWheel(e); }

    private const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int u(int v) => LogicalToDeviceUnits(v);
        g.Clear(Ui.behind(this));
        Ui.smooth(g);
        Ui.fillRound(g, ClientRectangle, u(6), Ui.hovered(this) ? Ui.mix(Ui.field, Color.White, 0.1f) : Ui.field);
        if (Focused && ShowFocusCues) Ui.drawRound(g, ClientRectangle, u(6), Ui.text, u(2));
        Ui.drawChevron(g, Width - u(19), Height / 2f - u(2), u(1));
        TextRenderer.DrawText(g, Text, Font, new Rectangle(u(10), 0, Width - u(34), Height), Ui.text, flags);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        bool on = (e.State & DrawItemState.Selected) != 0;
        using var brush = new SolidBrush(on ? Ui.mix(Ui.field, Color.White, 0.14f) : Ui.field);
        e.Graphics.FillRectangle(brush, e.Bounds);
        var words = e.Bounds;
        words.X += LogicalToDeviceUnits(9);
        words.Width -= LogicalToDeviceUnits(9);
        TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, words, Ui.text, flags);
    }
}

/// <summary>A percentage to drag. Windows' own slider underneath, for the keyboard and screen readers, drawn to match the rest.</summary>
internal sealed class Slider : TrackBar
{
    /// <summary>Dragging goes in steps of this; the arrow keys go one at a time.</summary>
    private const int step = 5;

    public Slider()
    {
        AutoSize = false;
        TickStyle = TickStyle.None;
        SmallChange = 1;
        LargeChange = 10;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.UserMouse | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    private int knob => LogicalToDeviceUnits(16);
    private int track => Width - LogicalToDeviceUnits(48); // the number is beside it

    protected override void OnValueChanged(EventArgs e) { base.OnValueChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }

    /// <summary>Up is more: Windows' slider has it the other way round, made for a volume control standing up.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int by = e.KeyCode switch { Keys.Up => SmallChange, Keys.Down => -SmallChange, Keys.PageUp => LargeChange, Keys.PageDown => -LargeChange, _ => 0 };
        if (by == 0) return;
        Value = Math.Clamp(Value + by, Minimum, Maximum);
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        drag(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left && Capture) drag(e.X);
    }

    /// <summary>Not with the wheel: the window has other things to scroll past, and a setting shouldn't change by accident.</summary>
    protected override void OnMouseWheel(MouseEventArgs e) => ((HandledMouseEventArgs)e).Handled = true;

    private void drag(int x)
    {
        double share = Math.Clamp((x - knob / 2.0) / (track - knob), 0, 1);
        Value = Math.Clamp((int)Math.Round((Minimum + share * (Maximum - Minimum)) / step) * step, Minimum, Maximum);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.behind(this));
        Ui.smooth(g);
        int u(int v) => LogicalToDeviceUnits(v);
        float at = (track - knob) * (Value - Minimum) / (float)(Maximum - Minimum), y = Height / 2f;
        var accent = Ui.readable(Ui.Accent);
        Ui.fillRound(g, new RectangleF(0, y - u(2), track, u(4)), u(2), Ui.line);
        Ui.fillRound(g, new RectangleF(0, y - u(2), at + knob / 2f, u(4)), u(2), accent);
        using (var brush = new SolidBrush(Ui.hovered(this) ? Ui.mix(accent, Color.White, 0.25f) : accent)) g.FillEllipse(brush, at, y - knob / 2f, knob, knob);
        if (Focused && ShowFocusCues) Ui.drawRound(g, new RectangleF(at, y - knob / 2f, knob, knob), knob / 2f, Ui.text, u(2));
        TextRenderer.DrawText(g, $"{Value}%", Font, new Rectangle(Width - u(48), 0, u(48), Height), Ui.text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

/// <summary>A tab header: a radio button, so Tab reaches the open tab and the arrow keys switch.</summary>
internal sealed class TabButton : RadioButton
{
    public TabButton()
    {
        AutoSize = false;
        Margin = Padding.Empty;
        AccessibleRole = AccessibleRole.PageTab;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int u(int v) => LogicalToDeviceUnits(v);
        g.Clear(Ui.behind(this));
        Ui.smooth(g);
        using var font = new Font(Font, Checked ? FontStyle.Bold : FontStyle.Regular);
        TextRenderer.DrawText(g, Text, font, ClientRectangle, Checked || Ui.hovered(this) ? Ui.text : Ui.muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        var bar = new RectangleF(0, Height - u(Checked ? 3 : 1), Width, u(Checked ? 3 : 1));
        using var brush = new SolidBrush(Checked ? Ui.readable(Ui.Accent) : Ui.line);
        g.FillRectangle(brush, bar);
        if (Focused && ShowFocusCues) Ui.drawRound(g, new RectangleF(u(2), u(2), Width - u(4), Height - u(8)), u(5), Ui.text, u(2));
    }
}

/// <summary>A step of the setup: its number, or a tick once it's done.</summary>
internal sealed class StepMark : Control
{
    private bool done, next;
    public int Number;

    public StepMark()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
    }

    public void Show(bool isDone, bool isNext)
    {
        (done, next) = (isDone, isNext);
        AccessibleName = done ? "Done" : $"Step {Number}";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.behind(this));
        Ui.smooth(g);
        var fill = done ? Ui.good : next ? Ui.Accent : Ui.field;
        Ui.fillRound(g, ClientRectangle, Width / 2f, fill);
        if (done) Ui.drawTick(g, ClientRectangle, Color.Black);
        else TextRenderer.DrawText(g, $"{Number}", Font, ClientRectangle, Ui.onTop(fill), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
