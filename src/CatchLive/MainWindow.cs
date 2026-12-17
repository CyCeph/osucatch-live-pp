using System.Diagnostics;

namespace CatchLive;

/// <summary>
/// The window that stays open while osu!catch Live PP runs: a status line, which pp to use, and a tab
/// each for the pp card, the leaderboard layout, and the settings both share. Small enough to sit beside OBS.
/// </summary>
internal sealed class MainWindow : Form
{
    private static readonly Color back = Color.FromArgb(20, 21, 26), field = Color.FromArgb(34, 36, 44), panel = Color.FromArgb(28, 30, 37), line = Color.FromArgb(66, 70, 82),
        text = Color.FromArgb(244, 245, 247), muted = Color.FromArgb(162, 168, 181), good = Color.FromArgb(95, 211, 138), wait = Color.FromArgb(242, 184, 75), bad = Color.FromArgb(255, 125, 138), notLive = Color.FromArgb(255, 158, 100);
    private const int ContentWidth = 420;

    private readonly Server server;
    private readonly Settings settings;
    private readonly TableLayoutPanel root = column();
    private readonly Panel pageHost = new() { Margin = new Padding(0, 6, 0, 0) };
    private readonly List<(TabButton Button, TableLayoutPanel Page)> tabs = [];
    private readonly ToolTip tip = new();

    public MainWindow(Server server, Settings settings)
    {
        this.server = server;
        this.settings = settings;
        Text = "osu!catch Live PP";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = SystemFonts.MessageBoxFont!;
        BackColor = back;
        ForeColor = text;
        // Sizes below are for 100% scaling; Windows Forms scales them at ResumeLayout, once everything is in place.
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;

        root.Location = new Point(16, 14);
        root.Controls.Add(buildUpdateRow());
        root.Controls.Add(statusRow());
        root.Controls.Add(problem);
        root.Controls.Add(buildSetup());
        root.Controls.Add(buildPpMode());

        var tabRow = row();
        tabRow.Margin = new Padding(0, 8, 0, 0);
        tabRow.AccessibleRole = AccessibleRole.PageTabList;
        addTab(tabRow, "PP card", cardPage());
        addTab(tabRow, "Leaderboard", boardPage());
        addTab(tabRow, "Settings", settingsPage());
        root.Controls.Add(tabRow);
        root.Controls.Add(pageHost);
        pageHost.Width = ContentWidth;
        Controls.Add(root);
        tabs[0].Button.Checked = true;
        paintAccent();
        refreshStatus();
        ResumeLayout();

        server.Changed += () => ui(refreshStatus);
        server.Leaderboard.StatusChanged += () => ui(refreshScores);
        // Keeps "Updated 1 min ago" true while the window is open.
        var clock = new System.Windows.Forms.Timer { Interval = 5000, Enabled = true };
        clock.Tick += async (_, _) =>
        {
            refreshScores();
            // Many leave the app open for days, so it doesn't only look for a new version at the start.
            if (DateTime.UtcNow - lastCheck > TimeSpan.FromMinutes(30)) await checkForUpdate();
        };
        DpiChanged += (_, _) => BeginInvoke(refreshStatus);
        Shown += async (_, _) =>
        {
            // Nothing is focused until Tab is pressed, so the first button doesn't look special.
            ActiveControl = null;
            // The server started before this window could listen.
            refreshStatus();
            refreshScores();
            fit();
            await checkForUpdate();
        };
    }

    // ---- The tabs

    private TableLayoutPanel cardPage()
    {
        var page = column();
        page.Controls.Add(hint("Your live pp in a small card. For the top 100 too, use Leaderboard."));
        page.Controls.Add(obsSource("", 470, 200));

        page.Controls.Add(heading("Style"));
        var show = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        show.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        var title = check("Map title", () => settings.ShowTitle, v => settings.ShowTitle = v);
        var pp = check("Current pp", () => settings.ShowPp, v => settings.ShowPp = v);
        var graph = check("Difficulty graph", () => settings.ShowGraph, v => settings.ShowGraph = v);
        var fcPp = check("If FC pp", () => settings.ShowFcPp, v => settings.ShowFcPp = v);
        var stats = check("Stars, accuracy, misses, combo", () => settings.ShowStats, v => settings.ShowStats = v);
        show.Controls.AddRange([title, pp, graph, fcPp, stats]);
        show.SetColumnSpan(stats, 2);

        // Ready-made sets of those tickboxes, as small pictures; the tickboxes only show with Custom.
        var styles = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Margin = Padding.Empty };
        var now = new CardParts(settings.ShowTitle, settings.ShowGraph, settings.ShowPp, settings.ShowFcPp, settings.ShowStats);
        bool known = false;
        foreach (var (name, parts) in new (string, CardParts?)[]
        {
            ("Full", new(true, true, true, true, true)), ("No graph", new(true, false, true, true, true)), ("Pp and stats", new(false, false, true, true, true)),
            ("Pp / if FC", new(false, false, true, true, false)), ("Only pp", new(false, false, true, false, false)), ("Custom", null),
        })
        {
            var tile = new StyleTile(parts, () => ColorTranslator.FromHtml(settings.Accent)) { Text = name, Size = new Size(134, 76), Margin = new Padding(0, 0, 6, 6), Checked = parts == now || parts == null && !known };
            known |= parts == now;
            tiles.Add(tile);
            tile.CheckedChanged += (_, _) =>
            {
                if (!tile.Checked) return;
                show.Visible = parts == null;
                if (parts != null)
                {
                    // All of them first: each tickbox sends the settings on when it changes.
                    (settings.ShowTitle, settings.ShowGraph, settings.ShowPp, settings.ShowFcPp, settings.ShowStats) = parts;
                    (title.Checked, graph.Checked, pp.Checked, fcPp.Checked, stats.Checked) = parts;
                    changed();
                }
                fit();
            };
            styles.Controls.Add(tile);
        }
        show.Visible = !known;
        page.Controls.Add(styles);
        page.Controls.Add(show);

        var size = row();
        size.Margin = new Padding(0, 8, 0, 0);
        size.Controls.Add(label("Size (%)"));
        size.Controls.Add(number("Size in percent", 50, 300, settings.ScalePercent, v => settings.ScalePercent = v));
        page.Controls.Add(size);
        return page;
    }

    private TableLayoutPanel boardPage()
    {
        var page = column();
        page.Controls.Add(hint("The map's top 100 and the pp card in one. The only link you need."));
        page.Controls.Add(obsSource("leaderboard", 1920, 1080));

        var layoutRow = row();
        layoutRow.Margin = new Padding(0, 9, 0, 0);
        layoutRow.Controls.Add(button("Edit layout", () => open($"http://localhost:{server.Port}/leaderboard?edit")));
        layoutRow.Controls.Add(label("Choose what's on screen, move it and style it."));
        page.Controls.Add(layoutRow);

        var fade = check("Fade out between plays", () => settings.LeaderboardFade, v => settings.LeaderboardFade = v);
        fade.Margin = new Padding(0, 4, 0, 3);
        page.Controls.Add(fade);
        page.Controls.Add(check("Hide the current play from the leaderboard in replays", () => settings.HideReplayRow, v => settings.HideReplayRow = v));
        var resultsRow = row();
        var resultsCheck = check("Results screen after a play, over osu!'s own", () => settings.ShowResults, v => settings.ShowResults = v);
        resultsCheck.Anchor = AnchorStyles.Left;
        resultsCheck.Margin = new Padding(0, 0, 8, 0);
        resultsRow.Controls.Add(resultsCheck);
        resultsRow.Controls.Add(button("Preview results", () => open($"http://localhost:{server.Port}/leaderboard?results")));
        page.Controls.Add(resultsRow);
        server.LayoutEdited += m => ui(() =>
        {
            settings.Layout = m.Layout;
            (settings.ShowPlayer, settings.ShowCombo, settings.ShowTime, settings.ShowCounter, settings.ShowScore, settings.ShowInfo) = (m.ShowPlayer, m.ShowCombo, m.ShowTime, m.ShowCounter, m.ShowScore, m.ShowInfo);
            (settings.TimeStyle, settings.CounterStyle, settings.LeaderboardSort) = (m.TimeStyle!, m.CounterStyle!, m.Sort!);
            changed();
        });

        var scores = row();
        scores.Margin = new Padding(0, 6, 0, 0);
        refreshButton = button("Refresh scores", server.Leaderboard.Refresh);
        scores.Controls.Add(refreshButton);
        scores.Controls.Add(scoresStatus);
        page.Controls.Add(scores);
        return page;
    }

    private TableLayoutPanel settingsPage()
    {
        var page = column();
        page.Controls.Add(hint("These apply to both overlays, except where the layout editor gives a part its own."));
        var look = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        look.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));

        var swatch = new Button { Size = new Size(90, 26), FlatStyle = FlatStyle.Flat, BackColor = ColorTranslator.FromHtml(settings.Accent), AccessibleName = "Accent colour", Margin = new Padding(0, 3, 0, 3) };
        focusBorder(swatch);
        void setAccent(Color colour)
        {
            swatch.BackColor = swatch.FlatAppearance.MouseOverBackColor = swatch.FlatAppearance.MouseDownBackColor = colour;
            settings.Accent = $"#{colour.R:x2}{colour.G:x2}{colour.B:x2}";
            paintAccent();
        }
        swatch.FlatAppearance.MouseOverBackColor = swatch.FlatAppearance.MouseDownBackColor = swatch.BackColor;
        swatch.Click += (_, _) =>
        {
            using var dialog = new ColorDialog { Color = swatch.BackColor, FullOpen = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            setAccent(dialog.Color);
            changed();
        };
        var opacity = number("Background opacity in percent", 0, 100, settings.BackgroundOpacity, v => settings.BackgroundOpacity = v);
        var theme = list("Theme", 170, [.. Settings.Themes.Select(t => t.Name)]);
        theme.SelectedIndex = Math.Max(0, Array.FindIndex(Settings.Themes, t => t.Id == settings.Theme));
        theme.SelectedIndexChanged += (_, _) =>
        {
            var t = Settings.Themes[theme.SelectedIndex];
            if (t.Id == settings.Theme) return;
            // Picking a theme also resets the accent and opacity to the theme's own; both can be changed after.
            settings.Theme = t.Id;
            setAccent(ColorTranslator.FromHtml(t.Accent));
            opacity.Value = t.Opacity;
            changed();
        };
        addRow(look, "Theme", theme);
        string[] fonts = ["Theme's own", .. Fonts.Installed()];
        var font = list("Font", 170, fonts);
        font.DropDownWidth = 260;
        font.SelectedIndex = Math.Max(0, Array.IndexOf(fonts, settings.Font));
        font.SelectedIndexChanged += (_, _) => { settings.Font = font.SelectedIndex == 0 ? "" : fonts[font.SelectedIndex]; changed(); };
        addRow(look, "Font", font);
        addRow(look, "Accent colour", swatch);
        addRow(look, "Background opacity (%)", opacity);
        page.Controls.Add(look);

        page.Controls.Add(heading("Version"));
        var version = row();
        version.Controls.Add(button("Check for updates", async () => await checkForUpdate()));
        version.Controls.Add(versionNote);
        page.Controls.Add(version);

        page.Controls.Add(heading("Advanced"));
        var port = row();
        port.Controls.Add(label("Port"));
        port.Controls.Add(number("Port", 1024, 65535, settings.Port, v => settings.Port = v, publish: false));
        page.Controls.Add(port);
        page.Controls.Add(hint("Restart the app after changing the port, then copy the new URL into OBS."));
        return page;
    }

    /// <summary>What to fill in when adding the overlay to OBS, under the names OBS uses, and a preview in the browser.</summary>
    private Control obsSource(string path, int width, int height)
    {
        string url = $"http://localhost:{server.Port}/{path}";
        var box = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, BackColor = panel, Padding = new Padding(10, 8, 10, 8), Margin = new Padding(0, 8, 0, 0), MinimumSize = new Size(ContentWidth, 0), MaximumSize = new Size(ContentWidth, 0) };
        box.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        box.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var how = new BoldLabel { Text = "In OBS: Sources, +, Browser. Then fill in:", AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
        box.Controls.Add(how);
        box.SetColumnSpan(how, 3);
        box.Controls.Add(label("URL"));
        box.Controls.Add(new TextBox
        {
            Text = url, ReadOnly = true, TabStop = false, BackColor = field, ForeColor = text, Anchor = AnchorStyles.Left | AnchorStyles.Right,
            BorderStyle = BorderStyle.FixedSingle, AccessibleName = "URL for OBS", Margin = new Padding(0, 0, 8, 0),
        });
        Button copy = null!;
        copy = button("Copy", async () =>
        {
            Clipboard.SetText(url);
            copy.Text = "Copied";
            await Task.Delay(1500);
            if (!copy.IsDisposed) copy.Text = "Copy";
        });
        var preview = button("Preview", () => open(url + "?demo"));
        // Fixed, so the row always fits and doesn't jump when Copy says "Copied".
        copy.AutoSize = preview.AutoSize = false;
        copy.Size = preview.Size = new Size(90, 27);
        copy.Padding = preview.Padding = Padding.Empty;
        copy.Margin = preview.Margin = new Padding(0, 2, 0, 2);
        copy.AccessibleName = "Copy URL";
        copyButtons.Add(copy);
        box.Controls.Add(copy);
        box.Controls.Add(label("Width"));
        var size = row();
        size.Anchor = AnchorStyles.Left;
        size.Controls.Add(new BoldLabel { Text = $"{width}", AutoSize = true, Margin = new Padding(0, 0, 16, 0) });
        size.Controls.Add(label("Height"));
        size.Controls.Add(new BoldLabel { Text = $"{height}", AutoSize = true, Margin = Padding.Empty });
        box.Controls.Add(size);
        box.Controls.Add(preview);
        return box;
    }

    private void addTab(Control tabRow, string name, TableLayoutPanel page)
    {
        var tab = new TabButton { Text = name };
        tab.CheckedChanged += (_, _) => page.Visible = tab.Checked;
        page.Visible = false;
        page.SizeChanged += (_, _) => fit();
        pageHost.Controls.Add(page);
        tabRow.Controls.Add(tab);
        tabs.Add((tab, page));
    }

    /// <summary>Every tab gets the height of the tallest one, so the window doesn't jump when switching.</summary>
    private void fit()
    {
        if (tabs.Count < 3) return;
        pageHost.Height = tabs.Max(t => t.Page.GetPreferredSize(Size.Empty).Height);
        var size = root.GetPreferredSize(Size.Empty);
        ClientSize = new Size(root.Left * 2 + size.Width, root.Top + size.Height + root.Left);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (keys is not ((Keys.Control | Keys.Tab) or (Keys.Control | Keys.Shift | Keys.Tab))) return base.ProcessCmdKey(ref msg, keys);
        int step = (keys & Keys.Shift) != 0 ? tabs.Count - 1 : 1;
        var next = tabs[(tabs.FindIndex(t => t.Button.Checked) + step) % tabs.Count].Button;
        next.Checked = true;
        next.Focus();
        return true;
    }

    // ---- Status line, problems and setup steps

    private readonly Label dot = new() { Text = "●", AutoSize = true, Margin = new Padding(0, 0, 2, 0), AccessibleRole = AccessibleRole.Graphic };
    private readonly Label state = new BoldLabel { AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
    private readonly Label mapName = new() { AutoEllipsis = true, Dock = DockStyle.Fill, Margin = Padding.Empty, UseMnemonic = false };
    private readonly Label mapStars = new BoldLabel { AutoSize = true, Margin = new Padding(8, 0, 0, 0) };
    private readonly Label problem = hint("", bad);
    private string? busy;
    private readonly List<Button> copyButtons = [];

    private Control statusRow()
    {
        var line = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, Size = new Size(ContentWidth, 20), Margin = Padding.Empty };
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        line.Controls.AddRange([dot, state, mapName, mapStars]);
        return line;
    }

    private void setBusy(string? what)
    {
        busy = what;
        refreshStatus();
    }

    private void refreshStatus()
    {
        var map = server.MapLoaded ? server.Map : null;
        dot.ForeColor = server.Problem != null ? bad : busy != null ? wait : map != null ? good : wait;
        bool stopped = server.Problem != null && !server.OsuFound;
        state.Text = busy ?? (stopped ? "Not running" : server.OsuFound ? "Connected" : "Waiting for osu!");
        // While the setup steps show, they say what to do next.
        mapName.Text = stopped ? "" : map?.Name ?? (!seenInObs && server.Problem == null ? "" : server.OsuFound ? "Pick any catch map in osu!." : "Start osu!stable (not lazer).");
        mapName.ForeColor = map != null ? text : muted;
        mapStars.Text = map == null ? "" : $"{map.Mods} {map.Stars:F2}★".Trim();
        tip.SetToolTip(mapName, map?.Name);
        problem.Text = server.Problem ?? (server.OsuFound ? server.MapProblem : null) ?? "";
        problem.Visible = problem.Text != "";
        refreshButton.Enabled = map != null;
        // Set here rather than once: Windows Forms doesn't rescale it when the window changes screens.
        updateButton.Font = new Font(Font, FontStyle.Bold);
        refreshSetup();
        paintCopy();
        fit();
    }

    private void refreshScores() => scoresStatus.Text = server.Leaderboard.Status;

    private readonly TableLayoutPanel setup = new() { ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
    private readonly (Label Mark, Label Text)[] setupSteps = [.. Enumerable.Range(0, 3).Select(_ => (
        new Label { AutoSize = true, Margin = new Padding(0, 2, 4, 2) },
        new Label { AutoSize = true, Margin = new Padding(0, 2, 0, 2), MaximumSize = new Size(ContentWidth - 24, 0) }))];
    private bool seenInObs;

    private Control buildSetup()
    {
        foreach (var (mark, step) in setupSteps) { setup.Controls.Add(mark); setup.Controls.Add(step); }
        return setup;
    }

    /// <summary>The steps tick themselves off, and are gone for good once either overlay has been open in OBS.</summary>
    private void refreshSetup()
    {
        seenInObs |= server.ObsOverlays > 0;
        setup.Visible = !seenInObs && server.Problem == null;
        if (seenInObs) return;

        const string addToObs = "Pick a tab below, PP card or Leaderboard, and add its link to OBS.";
        (bool Done, string Text)[] steps =
        [
            (server.OsuFound, server.OsuFound ? "osu! is running" : "Start osu! (osu!stable, not lazer)."),
            (server.MapLoaded, server.MapLoaded ? "A map is selected" : "Pick any catch map in osu!."),
            (false, server.BrowserOverlays > 0 ? "Open in a browser, but not in OBS yet. " + addToObs : addToObs),
        ];
        int next = Array.FindIndex(steps, s => !s.Done);
        for (int i = 0; i < steps.Length; i++)
        {
            var (mark, label) = setupSteps[i];
            mark.Text = steps[i].Done ? "✓" : $"{i + 1}.";
            mark.ForeColor = steps[i].Done ? good : text;
            label.Text = steps[i].Text;
            label.ForeColor = steps[i].Done ? muted : text;
            // Only the first missing step is in bold, so it's clear what to do next.
            mark.Font = label.Font = i == next ? new Font(Font, FontStyle.Bold) : Font;
        }
    }

    // ---- Updates

    private readonly TableLayoutPanel updateRow = new() { ColumnCount = 2, RowCount = 1, AutoSize = true, Visible = false, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(12, 8, 8, 8), MinimumSize = new Size(ContentWidth, 0), MaximumSize = new Size(ContentWidth, 0) };
    private readonly Label updateLabel = new BoldLabel { AutoSize = true, Margin = Padding.Empty };
    private readonly Label updateNote = new() { AutoSize = true, MaximumSize = new Size(270, 0), Margin = new Padding(0, 2, 0, 0), UseMnemonic = false };
    private readonly Button updateButton = button("Update now", () => { });
    private readonly Label versionNote = label($"You have v{Reworks.AppVersion}.");

    private Control buildUpdateRow()
    {
        updateRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        updateRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var words = column();
        words.Anchor = AnchorStyles.Left;
        words.Controls.Add(updateLabel);
        words.Controls.Add(updateNote);
        updateRow.Controls.Add(words);
        updateRow.Controls.Add(updateButton);
        updateButton.Margin = Padding.Empty;
        updateButton.Anchor = AnchorStyles.Right;
        updateButton.Click += async (_, _) => await installUpdate();
        return updateRow;
    }

    private UpdateInfo? update;
    private DateTime lastCheck;
    private bool installing;

    private async Task checkForUpdate()
    {
        lastCheck = DateTime.UtcNow;
        UpdateInfo? found;
        try { found = await Updater.Check(); }
        catch
        {
            versionNote.Text = "Couldn't reach GitHub. Try again later.";
            return;
        }
        if (installing || IsDisposed) return;
        versionNote.Text = found == null ? $"v{Reworks.AppVersion} is the newest version." : $"You have v{Reworks.AppVersion}. v{found.Version} is out.";
        if (found == null || found == update) return;
        update = found;
        updateLabel.Text = $"New version: v{update.Version}";
        // A build run from source can't replace itself: point to the download instead.
        updateNote.Text = Updater.CanSelfUpdate ? $"Downloads {update.Size / 1048576.0:F0} MB, then the app restarts." : "Get it from the download page.";
        updateButton.Text = Updater.CanSelfUpdate ? "Update now" : "Open download page";
        updateRow.Visible = true;
        fit();
    }

    private async Task installUpdate()
    {
        if (update == null) return;
        if (!Updater.CanSelfUpdate)
        {
            Process.Start(new ProcessStartInfo("https://github.com/CyCeph/osucatch-live-pp/releases/latest") { UseShellExecute = true });
            return;
        }
        installing = true;
        updateButton.Visible = false;
        updateNote.Text = "The app restarts when it's done.";
        try
        {
            await Updater.Install(update, new Progress<int>(p => updateLabel.Text = $"Downloading v{update.Version}... {p}%"));
            Environment.Exit(0);
        }
        catch (Exception e)
        {
            installing = false;
            updateLabel.Text = "The update didn't work";
            updateNote.Text = e.Message;
            updateButton.Text = "Try again";
            updateButton.Visible = true;
            fit();
        }
    }

    // ---- Which pp: on every tab, since the leaderboard layout shows the pp card too

    private readonly Dictionary<string, ReworkCalculator> loadedReworks = new();
    private readonly List<(Button Button, Func<Rework?> Rework)> modeButtons = [];
    private readonly ContextMenuStrip otherReworks = new();
    private Rework? mode;
    private bool switching; // clicks wait for a download to finish

    private Control buildPpMode()
    {
        var box = column();
        box.Margin = new Padding(0, 12, 0, 0);
        var buttons = row();
        var name = label("Calculate with");
        name.Margin = new Padding(0, 0, 4, 0);
        buttons.Controls.Add(name);
        void add(Func<Rework?> rework, Action click)
        {
            var b = button("", click);
            b.Padding = Padding.Empty;
            b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            b.Margin = new Padding(0, 1, modeButtons.Count < 2 ? 4 : 0, 0);
            modeButtons.Add((b, rework));
            buttons.Controls.Add(b);
        }
        var next = Reworks.All.First(r => r.Confirmed);
        add(() => null, () => pick(null));
        add(() => next, () => pick(next));
        // The menu's rework shows on the button once it's picked.
        add(() => mode is { Confirmed: false } ? mode : null, () =>
        {
            var b = modeButtons[^1].Button;
            otherReworks.Show(b, 0, b.Height);
        });
        foreach (var rework in Reworks.All.Where(r => !r.Confirmed))
            otherReworks.Items.Add(new ToolStripMenuItem(rework.Description, null, (_, _) => pick(rework)) { Tag = rework });
        box.Controls.Add(buttons);

        compare = check("Compare with live pp", () => settings.CompareLive, v => settings.CompareLive = v);
        compare.Margin = new Padding(6, 0, 0, 0);
        compare.Anchor = AnchorStyles.Left;
        // Always there, so nothing below moves when the pp changes.
        var note = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Size = new Size(ContentWidth, 24), Margin = new Padding(0, 5, 0, 0) };
        note.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        note.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        note.Controls.AddRange([modeNote, compare]);
        box.Controls.Add(note);

        var saved = Reworks.Find(settings.PpMode);
        if (saved == null) settings.PpMode = "live";
        else if (Reworks.IsDownloaded(saved)) use(saved);
        // Picked before, but this version has a newer calculator for it: get it and carry on.
        else Shown += async (_, _) =>
        {
            switching = true;
            setBusy($"Getting the new {saved.ShortName} calculator...");
            try { await Reworks.Download(saved); }
            catch { } // offline: live pp for now, and another try at the next start
            setBusy(null);
            if (Reworks.IsDownloaded(saved)) use(saved);
            switching = false;
            showMode();
        };
        return box;
    }

    /// <summary>Switches the overlays to a rework's pp, or live pp for null. False when its calculator doesn't load.</summary>
    private bool use(Rework? rework)
    {
        var calculator = rework == null ? null : tryLoad(rework);
        if (rework != null && calculator == null) return false;
        server.SetRework(calculator);
        mode = rework;
        return true;
    }

    private async void pick(Rework? rework)
    {
        if (switching || rework == mode) return;
        switching = true;
        try
        {
            if (rework != null && !Reworks.IsDownloaded(rework) && !await download(rework)) return;
            if (!use(rework)) return;
            settings.PpMode = rework?.Id ?? "live";
            changed(publish: false);
        }
        finally
        {
            switching = false;
            showMode();
        }
    }

    private void showMode()
    {
        var accent = ColorTranslator.FromHtml(settings.Accent);
        for (int i = 0; i < modeButtons.Count; i++)
        {
            var (b, get) = modeButtons[i];
            bool other = i == modeButtons.Count - 1;
            var rework = get();
            bool on = other ? rework != null : rework == mode, missing = rework != null && !Reworks.IsDownloaded(rework);
            string name = rework?.ShortName ?? (other ? "Other reworks" : "Live pp");
            b.Text = name + (missing ? " ↓" : "") + (other ? " ▾" : "");
            b.AccessibleName = name + (on ? ", selected" : missing ? ", needs a download" : "");
            tip.SetToolTip(b, missing ? "Asks before downloading its calculator, the first time" : rework?.Description ?? (other ? null : "osu!'s current pp"));
            // Outlined, not filled: the filled buttons are the ones to press.
            var chosen = readable(accent);
            b.ForeColor = on ? chosen : text;
            b.Tag = on ? chosen : null;
            b.Invalidate();
        }
        foreach (ToolStripMenuItem item in otherReworks.Items)
        {
            var rework = (Rework)item.Tag!;
            item.Checked = rework == mode;
            item.ShortcutKeyDisplayString = Reworks.IsDownloaded(rework) ? "" : "↓ download";
        }
        compare.Visible = mode != null;
        modeNote.Text = mode switch
        {
            null => "The pp osu! gives you today.",
            { Confirmed: true } => "⚠ Coming in osu!'s next pp update, not live yet.",
            { Historical: true } => "⚠ How pp worked before May 2020.",
            _ => "⚠ A proposal, not osu!'s current pp.",
        };
        modeNote.ForeColor = mode == null ? muted : notLive;
    }

    private async Task<bool> download(Rework rework)
    {
        setBusy("Checking the download...");
        long? size = await Reworks.DownloadSize(rework);
        setBusy(null);
        if (size == null)
        {
            MessageBox.Show(this, $"The calculator for \"{rework.Description}\" can't be downloaded right now. Check your internet connection and try again in a while.",
                "osu!catch Live PP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        var answer = MessageBox.Show(this,
            $"Download the calculator for \"{rework.Description}\" ({size.Value / 1048576.0:F1} MB) from this app's GitHub page?\n\nIt isn't osu!'s current pp: {(rework.Historical ? "it's how pp used to be" : rework.Confirmed ? "it's what osu! has confirmed for its next pp update, so far" : "it's a proposed pp rework")}.",
            "osu!catch Live PP", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return false;

        setBusy($"Downloading {rework.ShortName}...");
        try
        {
            await Reworks.Download(rework);
            return true;
        }
        catch (Exception e)
        {
            MessageBox.Show(this, $"The download failed: {e.Message}", "osu!catch Live PP", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        finally { setBusy(null); }
    }

    private ReworkCalculator? tryLoad(Rework rework)
    {
        if (loadedReworks.TryGetValue(rework.Id, out var loaded)) return loaded;
        try
        {
            return loadedReworks[rework.Id] = new ReworkCalculator(rework, Reworks.Folder(rework));
        }
        catch (Exception e)
        {
            MessageBox.Show(this, $"The calculator for \"{rework.Description}\" can't be loaded: {e.Message}", "osu!catch Live PP", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }
    }

    private CheckBox compare = null!;
    private readonly Label modeNote = label("");
    private Button refreshButton = null!;
    private readonly Label scoresStatus = new() { AutoSize = true, MaximumSize = new Size(ContentWidth - 130, 0), ForeColor = muted, Anchor = AnchorStyles.Left, Margin = new Padding(6, 0, 0, 0) };

    // ---- Helpers

    private void ui(Action action)
    {
        if (IsHandleCreated) BeginInvoke(action);
    }

    private void changed(bool publish = true)
    {
        settings.Save();
        if (publish) server.PublishSettings();
    }

    private static void open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    /// <summary>The overlay's accent colour marks what's chosen here too, and fills the Copy button and the new version bar.</summary>
    private void paintAccent()
    {
        var accent = ColorTranslator.FromHtml(settings.Accent);
        foreach (var (tab, _) in tabs) { tab.Accent = readable(accent); tab.Invalidate(); }
        updateRow.BackColor = accent;
        updateLabel.ForeColor = updateNote.ForeColor = onTop(accent);
        paintButton(updateButton, onTop(accent) == Color.Black ? back : Color.White);
        paintCopy();
        foreach (var c in checks) c.Invalidate();
        foreach (var t in tiles) t.Invalidate();
        showMode();
    }

    /// <summary>Copy stands out until the overlay is in OBS; after that it's a button like the others.</summary>
    private void paintCopy()
    {
        foreach (var b in copyButtons) paintButton(b, seenInObs ? field : ColorTranslator.FromHtml(settings.Accent));
    }

    private static void paintButton(Button b, Color colour)
    {
        b.BackColor = b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = colour;
        b.ForeColor = onTop(colour);
    }

    private static Color onTop(Color colour) => colour.R * 0.299 + colour.G * 0.587 + colour.B * 0.114 > 140 ? Color.Black : Color.White;

    /// <summary>The colour, or a lighter version of it when it's too dark to read as text on a button (4.5:1).</summary>
    private static Color readable(Color colour)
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

    private static TableLayoutPanel column() => new() { ColumnCount = 1, AutoSize = true, Margin = Padding.Empty };

    private static FlowLayoutPanel row() => new() { AutoSize = true, WrapContents = false, Margin = Padding.Empty };

    private static Label heading(string title) => new BoldLabel { Text = title, AutoSize = true, Margin = new Padding(0, 14, 0, 2) };

    private static Label label(string name) => new() { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 10, 0) };

    private static Label hint(string words, Color? colour = null) =>
        new() { Text = words, AutoSize = true, MaximumSize = new Size(ContentWidth, 0), ForeColor = colour ?? muted, Margin = new Padding(0, 6, 0, 0), UseMnemonic = false };

    private static Button button(string name, Action onClick)
    {
        var b = new FlatButton { Text = name, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = field, ForeColor = text, Padding = new Padding(4, 0, 4, 0), Margin = new Padding(0, 1, 6, 0), MinimumSize = new Size(0, 27) };
        focusBorder(b);
        b.Click += (_, _) => onClick();
        return b;
    }

    private static void focusBorder(Button b)
    {
        b.FlatAppearance.BorderColor = line;
        b.GotFocus += (_, _) => b.FlatAppearance.BorderColor = text;
        b.LostFocus += (_, _) => b.FlatAppearance.BorderColor = line;
        // The chosen pp's outline, drawn here because Windows paints every border in its own grey.
        // Keyboard focus gets a second one inside it.
        b.Paint += (_, e) =>
        {
            if (b.Tag is not Color chosen) return;
            float px = b.DeviceDpi / 96f;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            void outline(Color colour, float inset, float thick, float corner)
            {
                using var pen = new Pen(colour, thick);
                using var path = new System.Drawing.Drawing2D.GraphicsPath();
                path.AddRoundedRectangle(new RectangleF(inset, inset, b.Width - 2 * inset, b.Height - 2 * inset), new SizeF(corner, corner));
                e.Graphics.DrawPath(pen, path);
            }
            // Half the pen's width in, and over Windows' own border.
            outline(chosen, 1.25f * px, 2.5f * px, 5 * px);
            if (b is FlatButton { KeyboardFocus: true }) outline(text, 4 * px, px, 3 * px);
        };
        // Windows Forms writes a disabled button's name in near black, unreadable on this background.
        b.Paint += (_, e) =>
        {
            if (b.Enabled) return;
            var inside = Rectangle.Inflate(b.ClientRectangle, -2, -2);
            using var brush = new SolidBrush(b.BackColor);
            e.Graphics.FillRectangle(brush, inside);
            TextRenderer.DrawText(e.Graphics, b.Text, b.Font, inside, muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };
    }

    private static ComboBox list(string name, int width, params string[] items)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, AccessibleName = name, Margin = new Padding(0, 3, 0, 3) };
        box.Items.AddRange(items);
        return box;
    }

    private readonly List<CheckBox> checks = [];

    private CheckBox check(string name, Func<bool> get, Action<bool> set)
    {
        var c = new AccentCheck(() => ColorTranslator.FromHtml(settings.Accent)) { Text = name, Checked = get(), AutoSize = true, Margin = new Padding(0, 3, 0, 3) };
        checks.Add(c);
        c.CheckedChanged += (_, _) => { set(c.Checked); changed(); };
        return c;
    }

    private NumericUpDown number(string name, int min, int max, int value, Action<int> set, bool publish = true)
    {
        var n = new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 90, AccessibleName = name, Margin = new Padding(0, 3, 0, 3) };
        n.ValueChanged += (_, _) => { set((int)n.Value); changed(publish); };
        return n;
    }

    private static void addRow(TableLayoutPanel table, string name, Control control)
    {
        table.Controls.Add(label(name));
        table.Controls.Add(control);
    }

    private sealed class FlatButton : Button
    {
        private bool clicked;
        /// <summary>Focused without a click, so it needs to show where the keyboard is.</summary>
        public bool KeyboardFocus => Focused && !clicked;
        protected override void OnGotFocus(EventArgs e) { clicked = MouseButtons != MouseButtons.None; base.OnGotFocus(e); }
    }

    /// <summary>A label in the window's font, bold. Follows it when the window moves to a screen with another scaling.</summary>
    private sealed class BoldLabel : Label
    {
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); follow(); }
        protected override void OnParentFontChanged(EventArgs e) { base.OnParentFontChanged(e); follow(); }
        private void follow() { if (Parent != null) Font = new Font(Parent.Font, FontStyle.Bold); }
    }

    private readonly List<StyleTile> tiles = [];
    private sealed record CardParts(bool Title, bool Graph, bool Pp, bool FcPp, bool Stats);

    /// <summary>One style of the pp card, as a small picture to click. Without parts it's the one for choosing them yourself.</summary>
    private sealed class StyleTile(CardParts? parts, Func<Color> accent) : RadioButton
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float u = DeviceDpi / 96f;
            bool hover = ClientRectangle.Contains(PointToClient(MousePosition));
            g.Clear(hover || Checked ? ControlPaint.Light(field, 0.1f) : field);
            var colour = readable(accent());
            using var small = new Font(Font.FontFamily, 7f, FontStyle.Bold);
            using var big = new Font(Font.FontFamily, 11f, FontStyle.Bold);
            using var quiet = new SolidBrush(muted);
            void words(string s, Font font, Color c, float x, float y) => TextRenderer.DrawText(g, s, font, new Point((int)(x * u), (int)(y * u)), c, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            void line(float x, float y, float w) => g.FillRectangle(quiet, x * u, y * u, w * u, 2 * u);
            void card(float x, float y, float w, float h) { using var fill = new SolidBrush(back); g.FillRectangle(fill, x * u, y * u, w * u, h * u); }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (parts == null)
            {
                for (int i = 0; i < 3; i++)
                {
                    using var edge = new Pen(i == 1 ? muted : colour, 1.4f * u);
                    g.DrawRectangle(edge, 42 * u, (10 + i * 13) * u, 8 * u, 8 * u);
                    line(56, 13 + i * 13, i == 1 ? 24 : 34);
                }
            }
            else if (!parts.Stats)
            {
                int w = parts.FcPp ? 100 : 54, x = (134 - w) / 2;
                card(x, 14, w, 28);
                words("451pp", big, text, x + 6, 18);
                if (parts.FcPp) words("/480pp", small, muted, x + 52, 24);
            }
            else
            {
                int h = parts.Graph ? 44 : parts.Title ? 31 : 22, y = 6 + (44 - h) / 2;
                card(15, y, 104, h);
                y += 5;
                if (parts.Title) { line(21, y, 52); y += 7; }
                if (parts.Graph)
                {
                    using var pen = new Pen(colour, 1.4f * u);
                    g.DrawCurve(pen, Enumerable.Range(0, 24).Select(i => new PointF((21 + i * 4) * u, (y + 6 - 5 * MathF.Sin(i * 0.9f) * MathF.Cos(i * 0.31f)) * u)).ToArray());
                    y += 15;
                }
                words("451pp", small, text, 21, y);
                line(78, y + 2, 35);
                line(66, y + 8, 47);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, (int)(54 * u), Width, (int)(20 * u)), Checked ? colour : text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            if (Checked || hover || Focused && ShowFocusCues)
            {
                int thick = Checked ? (int)MathF.Round(2 * u) : 1;
                ControlPaint.DrawBorder(g, ClientRectangle, Checked ? colour : muted, thick, ButtonBorderStyle.Solid, Checked ? colour : muted, thick, ButtonBorderStyle.Solid, Checked ? colour : muted, thick, ButtonBorderStyle.Solid, Checked ? colour : muted, thick, ButtonBorderStyle.Solid);
            }
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4), text, field);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    }

    /// <summary>A checkbox in the accent colour, like the rest of the window; Windows always draws its own in blue.</summary>
    private sealed class AccentCheck(Func<Color> accent) : CheckBox
    {
        public override Size GetPreferredSize(Size proposed)
        {
            var size = TextRenderer.MeasureText(Text, Font);
            return new Size(size.Width + LogicalToDeviceUnits(18), size.Height + LogicalToDeviceUnits(4));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? back);
            int side = LogicalToDeviceUnits(13);
            var box = new Rectangle(0, (Height - side) / 2, side, side);
            bool hover = ClientRectangle.Contains(PointToClient(MousePosition));
            using var fill = new SolidBrush(Checked ? accent() : field);
            using var edge = new Pen(Checked ? accent() : hover ? text : muted);
            g.FillRectangle(fill, box);
            g.DrawRectangle(edge, box);
            if (Checked)
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var tick = new Pen(onTop(accent()), side / 7f);
                PointF at(float x, float y) => new(box.X + side * x, box.Y + side * y);
                g.DrawLines(tick, [at(0.22f, 0.52f), at(0.43f, 0.73f), at(0.8f, 0.28f)]);
            }
            var words = new Rectangle(LogicalToDeviceUnits(18), 0, Width - LogicalToDeviceUnits(18), Height);
            TextRenderer.DrawText(g, Text, Font, words, text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, words, text, back);
        }
    }

    /// <summary>A tab header: a radio button, so Tab reaches the open tab and the arrow keys switch.</summary>
    private sealed class TabButton : RadioButton
    {
        public Color Accent;

        public TabButton()
        {
            AutoSize = true;
            Margin = new Padding(0, 0, 4, 0);
            AccessibleRole = AccessibleRole.PageTab;
            Cursor = Cursors.Hand;
        }

        public override Size GetPreferredSize(Size proposed)
        {
            var size = TextRenderer.MeasureText(Text, Font);
            return new Size(size.Width + LogicalToDeviceUnits(20), size.Height + LogicalToDeviceUnits(14));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            bool hover = ClientRectangle.Contains(PointToClient(MousePosition));
            g.Clear(back);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Checked || hover ? text : muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            int bar = LogicalToDeviceUnits(Checked ? 3 : 1);
            using var brush = new SolidBrush(Checked ? Accent : line);
            g.FillRectangle(brush, 0, Height - bar, Width, bar);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -2, -4), text, back);
        }
    }
}
