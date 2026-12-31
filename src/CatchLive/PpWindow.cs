using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace CatchLive;

/// <summary>What the pp window shows. Between plays there's only the SS pp. The label says when the numbers aren't the pp osu! gives.</summary>
internal sealed record PpNow(bool Playing, int Pp, int FcPp, string Label, PpMap Map, int Time, string Stars, string Accuracy, int Misses, int Combo);

internal sealed record PpMap(string Title, string Version, string Mods, double[] Strains, double FirstObjectTime, double SectionMs);

/// <summary>
/// The pp card on top of osu!, on the player's own screen, in the style picked for the card. It never takes the keyboard from the game, and
/// locked, clicks go through it. Windows blends it with what's behind (a layered window), so it can be see-through
/// with sharp text; it's only drawn again when something on it changes.
/// </summary>
internal sealed class PpWindow : Form
{
    private readonly Server server;
    private readonly Settings settings;
    private (PpNow?, bool, bool, bool, bool, bool, string, string, string, int, int, bool, int)? drawn;
    private bool? locked; // as Windows has it
    private Point? grabbed; // where in the window it's being dragged by

    public PpWindow(Server server, Settings settings)
    {
        this.server = server;
        this.settings = settings;
        Text = "osu!catch pp";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Cursor = Cursors.SizeAll;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x8 | 0x80 | 0x8000000; // layered, topmost, not in Alt+Tab, never active
            if (settings?.PpWindowLocked == true) p.ExStyle |= 0x20; // clicks go through
            return p;
        }
    }

    /// <summary>Shows, hides, locks and redraws it to match the settings and the latest numbers.</summary>
    public void Apply()
    {
        // Locked, it's gone while osu! is closed. Otherwise it stays, to be put in place.
        bool show = settings.PpWindow && (server.OsuFound || !settings.PpWindowLocked);
        if (!show)
        {
            if (Visible) Hide();
            return;
        }
        if (locked != settings.PpWindowLocked)
        {
            locked = settings.PpWindowLocked;
            UpdateStyles();
        }
        if (!Visible)
        {
            Location = start();
            drawn = null;
            Show();
        }
        draw();
    }

    /// <summary>Whether osu! is in fullscreen on the same monitor, so this can't be seen during a play.</summary>
    public bool Covered => Visible && server.FullscreenOsu != 0 && Screen.FromHandle(server.FullscreenOsu).Equals(Screen.FromControl(this));

    /// <summary>Where it was left, or near the top of the main screen if that place is on no screen now.</summary>
    private Point start()
    {
        if (settings is { PpWindowX: { } x, PpWindowY: { } y } && Screen.AllScreens.Any(s => s.Bounds.Contains(x + 20, y + 20))) return new Point(x, y);
        var main = Screen.PrimaryScreen!.Bounds;
        return new Point(main.X + main.Width / 4, main.Y + main.Height / 20);
    }

    /// <summary>The same card as wwwroot/index.html draws for OBS: sizes and places are from there.</summary>
    private void draw()
    {
        var now = server.Now;
        // Without a map there's nothing for the other pieces to show.
        bool title = settings.ShowTitle && now != null, graph = settings.ShowGraph && now != null, stats = settings.ShowStats && now != null;
        bool fc = settings.ShowFcPp && now is { Playing: true }, pp = settings.ShowPp || !(title || graph || stats || fc);
        // Not drawn again for what doesn't show.
        if (now != null && !graph) now = now with { Time = 0 };
        if (now != null && !stats) now = now with { Stars = "", Accuracy = "", Misses = 0, Combo = 0 };
        var look = (now, title, graph, pp, fc, stats, settings.Theme, settings.Font, settings.Accent, settings.BackgroundOpacity, settings.PpWindowScale, settings.PpWindowLocked, DeviceDpi);
        if (look == drawn) return;
        drawn = look;

        float u = DeviceDpi / 96f * settings.PpWindowScale / 100;
        string family = Fonts.Overlay(settings);
        Font font(float size, FontStyle style = FontStyle.Bold) => new(family, size * u, style, GraphicsUnit.Pixel);
        int number = now == null ? 0 : now.Playing ? now.Pp : now.FcPp;
        using Font big = font(number >= 100000 ? 33 : 44), middle = font(22), unit = font(18), fcFont = font(15), name = font(14), diff = font(14, FontStyle.Regular),
            stat = font(13), statUnit = font(13, FontStyle.Regular), small = font(12, FontStyle.Regular), modFont = font(12);
        Color white = settings.Theme == "track" ? Color.White : Ui.text, quiet = Color.FromArgb(154, 160, 173), accent = ColorTranslator.FromHtml(settings.Accent);

        // Only pp, or "451pp /480pp": as small as what's in it. The rest is a full card, with if FC at the right.
        bool mini = pp && !title && !graph && !stats;
        List<(string Words, Font Font, Color Colour)> left = [], right = [], numbers = [];
        if (pp) left.AddRange([(now == null ? "-" : $"{number}", big, white), (now is { Playing: false } ? " pp SS" : " pp", unit, quiet)]);
        if (fc && mini) left.Add(($" /{now!.FcPp}pp", middle, quiet));
        else if (fc) right.AddRange([("IF FC  ", small, quiet), ($"{now!.FcPp}pp", fcFont, white)]);
        if (stats)
            numbers.AddRange([("\u2605 ", statUnit, quiet), (now!.Stars, stat, white), ("    " + now.Accuracy, stat, white), ("%", statUnit, quiet),
                ($"    {now.Misses}", stat, now.Misses == 0 ? Color.FromArgb(142, 232, 166) : Color.FromArgb(255, 107, 122)), (" miss", statUnit, quiet),
                ($"    {now.Combo}", stat, white), ("x", statUnit, quiet)]);
        string label = now?.Label ?? "";

        using var format = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter };
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
        using var measure = Graphics.FromHwnd(0);
        measure.TextRenderingHint = TextRenderingHint.AntiAlias;
        float width(string words, Font f) => measure.MeasureString(words, f, PointF.Empty, format).Width;
        float total(List<(string Words, Font Font, Color)> parts) => parts.Sum(p => width(p.Words, p.Font));
        static float ascent(Font f) => f.Size * f.FontFamily.GetCellAscent(f.Style) / f.FontFamily.GetEmHeight(f.Style);

        float side = 16 * u, top = 14 * u, graphTop = top + (title ? 28 * u : 0);
        float row = graph ? graphTop + 76 * u : graphTop, baseline = row + 33 * u;
        var size = new Size((int)Math.Ceiling(mini ? Math.Max(130 * u, Math.Max(total(left), width(label, small)) + 2 * side) : 440 * u), (int)Math.Ceiling(row + (label == "" ? 46 : 64) * u));

        using var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(picture))
        {
            Ui.smooth(g);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            void words(string text, Font f, Color colour, float x, float line, float most = 0)
            {
                using var brush = new SolidBrush(colour);
                if (most > 0) g.DrawString(text, f, brush, new RectangleF(x, line - ascent(f), most, f.Height * 1.2f), format);
                else g.DrawString(text, f, brush, x, line - ascent(f), format);
            }
            void run(List<(string Words, Font Font, Color Colour)> parts, float x, float line)
            {
                foreach (var (text, f, colour) in parts)
                {
                    words(text, f, colour, x, line);
                    x += width(text, f);
                }
            }

            var box = new RectangleF(0, 0, size.Width, size.Height);
            // Windows sends clicks on fully see-through pixels to what's behind, so there's always a trace to drag it by.
            int alpha = Math.Max(settings.PpWindowLocked ? 0 : 1, settings.BackgroundOpacity * 255 / 100);
            Ui.fillRound(g, box, 14 * u, Color.FromArgb(alpha, settings.Theme == "track" ? Color.FromArgb(26, 26, 29) : Color.FromArgb(14, 15, 20)));
            if (settings.BackgroundOpacity > 0) Ui.drawRound(g, box, 14 * u, Color.FromArgb(22, 255, 255, 255), Math.Max(1, u));

            float end = size.Width - side;
            if (title)
            {
                float line = top + 14 * u, mods = width(now!.Map.Mods, modFont), room = end - side - (mods > 0 ? mods + 12 * u : 0);
                words(now.Map.Mods, modFont, accent, end - mods, line);
                // Both a long title and a long difficulty name keep a readable part.
                float version = Math.Min(width(now.Map.Version, diff), Math.Max(room * 0.4f, room - width(now.Map.Title, name))), song = Math.Min(width(now.Map.Title, name), room - version);
                words(now.Map.Title, name, white, side, line, song + 1);
                words(now.Map.Version, diff, quiet, side + song, line, version + 1);
            }
            if (graph) drawGraph(g, now!, new RectangleF(side, graphTop, end - side, 64 * u), white, accent, u);
            run(left, side, baseline);
            run(right, end - total(right), stats ? baseline - 22 * u : baseline);
            run(numbers, end - total(numbers), baseline);
            words(label, small, quiet, side, row + 53 * u);
        }
        put(picture);
    }

    /// <summary>The map's difficulty, filled in up to where the music is.</summary>
    private static void drawGraph(Graphics g, PpNow now, RectangleF area, Color white, Color accent, float u)
    {
        var map = now.Map;
        if (map.Strains.Length < 2) return;
        // A light moving average so single spikes don't dominate the shape.
        var heights = map.Strains.Select((_, i) => map.Strains[Math.Max(0, i - 2)..Math.Min(map.Strains.Length, i + 3)].Average()).ToArray();
        double max = heights.Max() is > 0 and var m ? m : 1;
        var line = heights.Select((h, i) => new PointF(area.X + area.Width * i / (heights.Length - 1), area.Bottom - (float)(h / max) * (area.Height - 4 * u))).ToArray();
        PointF[] shape = [new(area.X, area.Bottom), .. line, new(area.Right, area.Bottom)];
        using (var ahead = new SolidBrush(Color.FromArgb(41, 255, 255, 255))) g.FillPolygon(ahead, shape);

        double start = Math.Floor(map.FirstObjectTime / map.SectionMs) * map.SectionMs;
        float played = (float)Math.Clamp((now.Time - start) / (map.SectionMs * (heights.Length - 1)), 0, 1);
        if (played <= 0) return;
        float x = area.X + area.Width * played;
        var state = g.Save();
        g.SetClip(new RectangleF(area.X, area.Y - 2 * u, area.Width * played, area.Height + 2 * u));
        using (var fill = new SolidBrush(Color.FromArgb(56, accent))) g.FillPolygon(fill, shape);
        using (var edge = new Pen(accent, 1.5f * u) { LineJoin = LineJoin.Round }) g.DrawLines(edge, line);
        g.Restore(state);
        if (played >= 1) return;
        using var cursor = new Pen(Color.FromArgb(230, white), 1.5f * u);
        g.DrawLine(cursor, x, area.Y, x, area.Bottom);
    }

    /// <summary>Hands the picture to Windows.</summary>
    private void put(Bitmap picture)
    {
        // Windows would do this too, but without telling the form, which then drags the window with its old size.
        Size = picture.Size;
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = picture.GetHbitmap(Color.FromArgb(0)), before = SelectObject(memory, bitmap);
        try
        {
            var size = picture.Size;
            var from = Point.Empty;
            var blend = new Blend { Alpha = 255, Format = 1 }; // each pixel its own opacity
            UpdateLayeredWindow(Handle, screen, 0, ref size, memory, ref from, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(memory, before);
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    // Dragged by hand: Windows' own way of moving a window would make it the active one.
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) grabbed = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (grabbed is { } at) Location = new Point(Left + e.X - at.X, Top + e.Y - at.Y);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (grabbed == null || e.Button != MouseButtons.Left) return;
        grabbed = null;
        (settings.PpWindowX, settings.PpWindowY) = (Left, Top);
        settings.Save();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        e.Cancel = true; // it draws itself at the new size
        BeginInvoke(Apply);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = 3; return; } // WM_MOUSEACTIVATE: MA_NOACTIVATE
        base.WndProc(ref m);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blend { public byte Op, Flags, Alpha, Format; }

    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(nint window, nint screen, nint position, ref Size size, nint source, ref Point from, int key, ref Blend blend, int flags);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint thing);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint thing);
}
