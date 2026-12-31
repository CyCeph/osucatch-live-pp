using System.Diagnostics;
using static CatchLive.Ui;

namespace CatchLive;

/// <summary>
/// The window that stays open while osu!catch Live PP runs. On the left what's going on: the connection, the map and which
/// pp the overlays show. On the right a tab each for the pp card, the leaderboard layout, and the settings both share.
/// Wide rather than tall, so it fits a small laptop's screen.
/// </summary>
internal sealed class MainWindow : Form
{
    private const int SideWidth = 268, SideInner = SideWidth - 2 * 16;

    private readonly Server server;
    private readonly Settings settings;
    private readonly Panel sidePanel = new() { BackColor = side, Dock = DockStyle.Left, Width = SideWidth };
    private readonly TableLayoutPanel status = column(), root = column();
    private readonly Panel pageHost = new() { Margin = new Padding(0, 6, 0, 0) };
    private readonly List<(TabButton Button, TableLayoutPanel Page)> tabs = [];
    private readonly ToolTip tip = new();
    private readonly PpWindow ppWindow;

    public MainWindow(Server server, Settings settings)
    {
        this.server = server;
        this.settings = settings;
        ppWindow = new PpWindow(server, settings);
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

        status.Location = new Point(16, 24); // level with the names of the tabs
        status.Controls.Add(statusRow(dot, state));
        status.Controls.Add(statusRow(obsDot, obsState));
        status.Controls.Add(problem);
        status.Controls.Add(buildMap());
        status.Controls.Add(buildSetup());
        status.Controls.Add(buildPpMode());
        sidePanel.Controls.Add(status);

        root.Location = new Point(SideWidth + 20, 12);
        root.Controls.Add(buildUpdateRow());
        var tabRow = row();
        tabRow.AccessibleRole = AccessibleRole.PageTabList;
        addTab(tabRow, "PP card", cardPage());
        addTab(tabRow, "Leaderboard", boardPage());
        addTab(tabRow, "Settings", settingsPage());
        root.Controls.Add(tabRow);
        root.Controls.Add(pageHost);
        pageHost.Width = PageWidth;
        // The tabs first, for the Tab key: the left column is mostly to look at.
        Controls.Add(root);
        Controls.Add(sidePanel);
        tabs[0].Button.Checked = true;
        paintAccent();
        refreshStatus();
        ResumeLayout();

        server.Changed += () => ui(() => { refreshStatus(); ppWindow.Apply(); refreshCovered(); });
        ppWindow.LocationChanged += (_, _) => refreshCovered();
        server.NowChanged += () => ui(ppWindow.Apply);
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
            ppWindow.Apply();
            refreshCovered();
            fit();
            await checkForUpdate();
        };
    }

    // ---- The tabs

    private readonly Label covered = hint("", wait, RowWidth);

    /// <summary>Says so when osu!'s fullscreen covers the pp window, and what to do about it.</summary>
    private void refreshCovered()
    {
        covered.Text = !ppWindow.Covered ? "" :
            "osu! is set to fullscreen, which covers this window. In osu!, open Options, Graphics, untick Fullscreen mode and pick your screen's own resolution."
            + (Screen.AllScreens.Length < 2 ? "" : settings.PpWindowLocked ? " Or unlock it and drag it to another monitor." : " Or drag it to another monitor.");
        covered.Visible = covered.Text != "";
    }

    private TableLayoutPanel cardPage()
    {
        var page = column();
        page.Controls.Add(obsSource("", 470, 200));

        page.Controls.Add(heading("Style"));
        var show = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Margin = new Padding(0, 0, 0, 8) };
        for (int i = 0; i < 3; i++) show.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160)); // under the pictures
        var title = check("Map title", () => settings.ShowTitle, v => settings.ShowTitle = v);
        var pp = check("Current pp", () => settings.ShowPp, v => settings.ShowPp = v);
        var graph = check("Difficulty graph", () => settings.ShowGraph, v => settings.ShowGraph = v);
        var fcPp = check("If FC pp", () => settings.ShowFcPp, v => settings.ShowFcPp = v);
        var stats = check("Stars, accuracy, misses, combo", () => settings.ShowStats, v => settings.ShowStats = v);
        show.Controls.AddRange([title, graph, pp, fcPp, stats]);
        show.SetColumnSpan(stats, 2);
        foreach (Control c in show.Controls) c.Margin = Padding.Empty;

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
            var tile = new StyleTile(parts) { Text = name, Size = new Size(150, 76), Margin = new Padding(0, 0, styles.Controls.Count % 3 < 2 ? 10 : 0, 10), Cursor = Cursors.Hand, Checked = parts == now || parts == null && !known };
            known |= parts == now;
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

        var group = new Group { Margin = Padding.Empty };
        group.Add(setting("Size", null, slider("Size in percent", 50, 300, settings.ScalePercent, v => settings.ScalePercent = v)));
        page.Controls.Add(group);

        page.Controls.Add(heading("On your own screen"));
        var own = new Group { Margin = Padding.Empty };
        own.Add(toggle("Show pp on top of osu!", () => settings.PpWindow, v => settings.PpWindow = v));
        own.Add(hint("Drag it where you want it.", width: RowWidth), join: true);
        own.Add(covered, join: true);
        own.Add(toggle("Lock it, so clicks go through to osu!", () => settings.PpWindowLocked, v => settings.PpWindowLocked = v));
        own.Add(setting("Size", null, slider("Pp window size in percent", 50, 300, settings.PpWindowScale, v => settings.PpWindowScale = v)));
        page.Controls.Add(own);
        return page;
    }

    private TableLayoutPanel boardPage()
    {
        var page = column();
        page.Controls.Add(hint("Includes the pp card, so OBS only needs this one."));
        page.Controls.Add(obsSource("leaderboard", 1920, 1080));

        var group = new Group();
        group.Add(setting("Layout", null, button("Edit layout", () => open($"http://localhost:{server.Port}/leaderboard?edit"))));
        group.Add(toggle("Fade out between plays", () => settings.LeaderboardFade, v => settings.LeaderboardFade = v));
        group.Add(toggle("Hide the player's existing score in replays", () => settings.HideReplayRow, v => settings.HideReplayRow = v));
        var results = toggle("Results screen after a play", () => settings.ShowResults, v => settings.ShowResults = v);
        (results.Bare, results.MinimumSize) = (true, Size.Empty);
        var resultsRow = setting(results.Text, null, button("Preview results", () => open($"http://localhost:{server.Port}/leaderboard?results")), results);
        // Its name switches it too, as on the rows without a button.
        foreach (Control words in resultsRow.Controls[0].Controls) words.Click += (_, _) => results.Checked = !results.Checked;
        group.Add(resultsRow);
        page.Controls.Add(group);

        var scores = new Group();
        addMods(scores);
        refreshButton = button("Refresh scores", server.Leaderboard.Refresh);
        var refreshRow = wide(RowWidth, 2);
        refreshButton.Margin = Padding.Empty;
        refreshRow.Controls.Add(scoresStatus);
        refreshRow.Controls.Add(refreshButton);
        scores.Add(refreshRow);
        page.Controls.Add(scores);

        server.LayoutEdited += m => ui(() =>
        {
            settings.Layout = m.Layout;
            (settings.ShowPlayer, settings.ShowCombo, settings.ShowTime, settings.ShowCounter, settings.ShowScore, settings.ShowInfo) = (m.ShowPlayer, m.ShowCombo, m.ShowTime, m.ShowCounter, m.ShowScore, m.ShowInfo);
            (settings.TimeStyle, settings.CounterStyle, settings.LeaderboardSort) = (m.TimeStyle!, m.CounterStyle!, m.Sort!);
            changed();
        });
        return page;
    }

    /// <summary>Which mods' scores the leaderboard has. Anything but all of them needs the player's own osu! key.</summary>
    private void addMods(Group group)
    {
        string[] ids = ["all", "play", "chosen"];
        var pick = list("Scores on the leaderboard", 170, "All mods", "Same mods as my play", "Only these mods");
        var chosen = row();
        if (server.Leaderboard.Key == null) settings.LeaderboardMods = "all";
        var note = hint("", width: RowWidth);
        Button keyButton = null!;
        void show()
        {
            pick.SelectedIndex = Math.Max(0, Array.IndexOf(ids, settings.LeaderboardMods));
            chosen.Visible = settings.LeaderboardMods == "chosen";
            bool hasKey = server.Leaderboard.Key != null;
            keyButton.Text = hasKey ? "Change osu! key" : "Add osu! key";
            note.Text = settings.LeaderboardMods switch
            {
                "chosen" => "Tick none for scores without mods.",
                "all" when !hasKey => "Picking mods needs your own free osu! key.",
                _ => "",
            };
            note.Visible = note.Text != "";
            fit();
        }
        bool askKey()
        {
            using var window = new KeyWindow(server.Leaderboard.Key);
            if (window.ShowDialog(this) != DialogResult.OK) return false;
            server.Leaderboard.Key = window.Key;
            if (window.Key == null) settings.LeaderboardMods = "all";
            changed();
            return window.Key != null;
        }
        keyButton = button("Add osu! key", () => { askKey(); show(); });
        pick.SelectionChangeCommitted += (_, _) =>
        {
            string id = ids[pick.SelectedIndex];
            if (id == "all" || server.Leaderboard.Key != null || askKey()) settings.LeaderboardMods = id;
            changed();
            show();
        };

        var boxes = new Dictionary<string, CheckBox>();
        foreach (string mod in (string[])["HD", "HR", "EZ", "DT", "HT", "FL"])
        {
            var c = check(mod, () => settings.ChosenMods.Contains(mod), on =>
            {
                // osu! doesn't allow these together.
                if (on && mod switch { "HR" => "EZ", "EZ" => "HR", "DT" => "HT", "HT" => "DT", _ => null } is { } other) boxes[other].Checked = false;
                settings.ChosenMods = [.. boxes.Where(b => b.Value.Checked).Select(b => b.Key)];
            });
            c.Margin = new Padding(0, 0, 16, 0);
            boxes[mod] = c;
            chosen.Controls.Add(c);
        }

        group.Add(setting("Scores", null, pick, keyButton));
        group.Add(note, join: true);
        group.Add(chosen, join: true);
        show();
    }

    private TableLayoutPanel settingsPage()
    {
        var page = column();
        page.Controls.Add(sample);

        var swatch = new PushButton { Text = "Change", Fill = ColorTranslator.FromHtml(settings.Accent), AccessibleName = "Accent colour", MinimumSize = new Size(90, 0) };
        void setAccent(Color colour)
        {
            swatch.Fill = colour;
            settings.Accent = $"#{colour.R:x2}{colour.G:x2}{colour.B:x2}";
            paintAccent();
        }
        swatch.Click += (_, _) =>
        {
            using var dialog = new ColorDialog { Color = Accent, FullOpen = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            setAccent(dialog.Color);
            changed();
        };
        var opacity = slider("Background opacity in percent", 0, 100, settings.BackgroundOpacity, v => settings.BackgroundOpacity = v);
        var theme = list("Theme", 200, [.. Settings.Themes.Select(t => t.Name)]);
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
        string[] fonts = ["Theme's own", .. Fonts.Installed()];
        var font = list("Font", 200, fonts);
        font.DropDownWidth = 260;
        font.SelectedIndex = Math.Max(0, Array.IndexOf(fonts, settings.Font));
        font.SelectedIndexChanged += (_, _) => { settings.Font = font.SelectedIndex == 0 ? "" : fonts[font.SelectedIndex]; changed(); };
        var look = new Group();
        look.Add(setting("Theme", null, theme));
        look.Add(setting("Accent colour", null, swatch));
        look.Add(setting("Background opacity", null, opacity));
        look.Add(setting("Font", null, font));
        page.Controls.Add(look);

        var app = new Group();
        var version = wide(RowWidth, 2);
        var check = button("Check for updates", async () => await checkForUpdate());
        check.Margin = Padding.Empty;
        version.Controls.Add(versionNote);
        version.Controls.Add(check);
        app.Add(version);
        app.Add(setting("Port", "After changing it, restart the app and copy the new link into OBS.", number("Port", 1024, 65535, () => settings.Port, v => settings.Port = v)));
        page.Controls.Add(app);
        return page;
    }

    /// <summary>What to fill in when adding the overlay to OBS, under the names OBS uses, and a preview in the browser.</summary>
    private Control obsSource(string path, int width, int height)
    {
        string url = $"http://localhost:{server.Port}/{path}";
        var box = new Group { Padding = new Padding(14, 6, 14, 6) };
        var top = wide(RowWidth, 2);
        top.Controls.Add(new BoldLabel { Text = "Add it to OBS", AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty });
        var here = new TextLabel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        obsStates.Add((here, path != ""));
        top.Controls.Add(here);
        box.Add(top);

        var how = hint("Sources, +, Browser. Paste this as the URL:", width: RowWidth);
        box.Add(how, join: true);

        var link = wide(RowWidth, 3);
        link.Controls.Add(new Field(url, "URL for OBS", readOnly: true) { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty });
        PushButton copy = null!;
        copy = button("Copy link", async () =>
        {
            Clipboard.SetText(url);
            copy.Text = "Copied";
            await Task.Delay(1500);
            if (!copy.IsDisposed) copy.Text = "Copy link";
        });
        var preview = button("Preview", () => open(url + "?demo"));
        // The same width, so the row doesn't jump when Copy says "Copied".
        copy.MinimumSize = preview.MinimumSize = new Size(88, 0);
        copy.Margin = preview.Margin = new Padding(8, 0, 0, 0);
        tip.SetToolTip(preview, "Opens in your browser, with a pretend play over the selected map");
        copyButtons.Add(copy);
        link.Controls.Add(copy);
        link.Controls.Add(preview);
        box.Add(link, join: true);

        var size = row();
        size.Controls.Add(label("Width"));
        size.Controls.Add(new BoldLabel { Text = $"{width}", AutoSize = true, Margin = Padding.Empty });
        size.Controls.Add(label("Height"));
        size.Controls.Add(new BoldLabel { Text = $"{height}", AutoSize = true, Margin = Padding.Empty });
        foreach (Control c in size.Controls) if (c is not BoldLabel) (c.ForeColor, c.Margin) = (muted, new Padding(c == size.Controls[0] ? 0 : 5, 0, 5, 0));
        box.Add(size, join: true);
        return box;
    }

    private void addTab(Control tabRow, string name, TableLayoutPanel page)
    {
        var tab = new TabButton { Text = name, Size = new Size(tabs.Count == 1 ? 158 : 156, 38) };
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
        int margin = root.Left - sidePanel.Width, pages = tabs.Max(t => t.Page.GetPreferredSize(Size.Empty).Height), width = tabs[0].Button.Parent!.Width;
        var screen = Screen.FromControl(this).WorkingArea;
        // What's above the pages, and the most that leaves for them. On a small screen they scroll, with the bar in the margin.
        int above = root.Top + pageHost.Top, room = screen.Height - (Height - ClientSize.Height) - above - margin;
        bool scroll = pages > room;
        pageHost.AutoScroll = scroll;
        pageHost.Size = new Size(width + (scroll ? SystemInformation.VerticalScrollBarWidth : 0), scroll ? room : pages);
        int before = Height;
        ClientSize = new Size(root.Left + width + margin, Math.Max(above + pageHost.Height, status.Top + status.GetPreferredSize(Size.Empty).Height) + margin);
        // It grows downwards, for example for the new version bar, and shouldn't end up behind the taskbar.
        if (Height > before && Bottom > screen.Bottom && WindowState == FormWindowState.Normal) Top = Math.Max(screen.Top, screen.Bottom - Height);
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

    // ---- The left column: connection, map, problems and setup steps

    private readonly Label dot = statusDot(), obsDot = statusDot();
    private readonly Label state = new BoldLabel { AutoSize = true, MaximumSize = new Size(SideInner - 14, 0), Margin = Padding.Empty };
    private readonly Label obsState = new TextLabel { AutoSize = true, Margin = Padding.Empty };
    private readonly Label mapTitle = new BoldLabel(1.2f) { AutoEllipsis = true, Size = new Size(SideInner, 22), Margin = Padding.Empty };
    private readonly Label mapArtist = mapDetail(), mapVersion = mapDetail();
    private readonly Label mapStars = new BoldLabel { AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
    private readonly TableLayoutPanel mapBox = new() { ColumnCount = 1, AutoSize = true, Margin = new Padding(0, 10, 0, 0), MinimumSize = new Size(SideInner, 80) };
    private readonly Label problem = hint("", bad, SideInner);
    private string? busy;
    private readonly List<PushButton> copyButtons = [];
    private readonly List<(Label Label, bool Leaderboard)> obsStates = [];

    private static Label statusDot() => new TextLabel { Text = "●", AutoSize = true, Margin = new Padding(0, 0, 6, 0), AccessibleRole = AccessibleRole.Graphic };

    private static Label mapDetail() => new TextLabel() { AutoEllipsis = true, Size = new Size(SideInner, 18), Margin = Padding.Empty, ForeColor = muted };

    private static Control statusRow(Label dot, Label words)
    {
        var line = row();
        line.Margin = new Padding(0, 0, 0, 4);
        line.Controls.AddRange([dot, words]);
        return line;
    }

    /// <summary>The selected map, on four lines that are always there, so nothing under them moves when the map changes.</summary>
    private Control buildMap()
    {
        mapBox.Controls.AddRange([mapTitle, mapArtist, mapVersion, mapStars]);
        return mapBox;
    }

    private void setBusy(string? what)
    {
        busy = what;
        refreshStatus();
    }

    private void refreshStatus()
    {
        var map = server.MapLoaded ? server.Map : null;
        dot.ForeColor = server.Problem != null ? bad : busy != null || !server.OsuFound ? wait : good;
        bool stopped = server.Problem != null && !server.OsuFound;
        state.Text = busy ?? (stopped ? "Not running" : server.OsuFound ? "Connected to osu!" : "Waiting for osu!");
        mapBox.Visible = !stopped;
        mapTitle.Text = map?.Title ?? "No map yet";
        mapTitle.ForeColor = map != null ? text : muted;
        // While the setup steps show, they say what to do next.
        mapArtist.Text = map?.Artist ?? (!seenInObs ? "" : server.OsuFound ? "Pick any catch map in osu!." : "Start osu!.");
        mapVersion.Text = map == null ? "" : $"[{map.Version}]";
        mapStars.Text = map == null ? "" : $"{map.Stars:F2}★ {map.Mods}".Trim();
        foreach (var l in (Label[])[mapTitle, mapArtist, mapVersion]) tip.SetToolTip(l, map == null ? null : $"{map.Artist} - {map.Title} [{map.Version}]");
        problem.Text = server.Problem ?? (server.OsuFound ? server.MapProblem : null) ?? "";
        problem.Visible = problem.Text != "";
        refreshButton.Enabled = map != null;
        // Said here for both overlays, since a tab only knows its own.
        bool card = server.InObs(false), board = server.InObs(true);
        obsState.Text = card && board ? "Both overlays open in OBS" : card ? "PP card open in OBS" : board ? "Leaderboard open in OBS" : "No overlay open in OBS";
        obsState.ForeColor = card || board ? text : muted;
        obsDot.ForeColor = card || board ? good : muted;
        foreach (var (label, leaderboard) in obsStates)
        {
            bool open = server.InObs(leaderboard);
            (label.Text, label.ForeColor) = open ? ("● Open in OBS", good) : ("", muted);
        }
        // Set here rather than once: Windows Forms doesn't rescale it when the window changes screens.
        updateButton.Font = new Font(Font, FontStyle.Bold);
        refreshSetup();
        paintCopy();
        fit();
    }

    private void refreshScores() => scoresStatus.Text = server.Leaderboard.Status;

    private readonly TableLayoutPanel setup = new() { ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 14, 0, 0) };
    private readonly (StepMark Mark, Label Text)[] setupSteps = [.. Enumerable.Range(1, 3).Select(i => (
        new StepMark { Number = i, Size = new Size(20, 20), Margin = new Padding(7, 3, 6, 3) },
        new TextLabel { AutoSize = true, Margin = new Padding(0, 5, 0, 3), MaximumSize = new Size(SideInner - 33, 0) }))];
    private bool seenInObs;

    private Control buildSetup()
    {
        var name = heading("Get started");
        name.Margin = new Padding(0, 0, 0, 4);
        setup.Controls.Add(name);
        setup.SetColumnSpan(name, 2);
        foreach (var (mark, step) in setupSteps) { setup.Controls.Add(mark); setup.Controls.Add(step); }
        return setup;
    }

    /// <summary>The steps tick themselves off, and are gone for good once either overlay has been open in OBS.</summary>
    private void refreshSetup()
    {
        seenInObs |= server.ObsOverlays > 0;
        setup.Visible = !seenInObs && server.Problem == null;
        if (seenInObs) return;

        const string addToObs = "Choose PP card or Leaderboard, and add its link to OBS.";
        (bool Done, string Text)[] steps =
        [
            (server.OsuFound, server.OsuFound ? "osu! is running" : "Start osu! (stable or lazer)."),
            (server.MapLoaded, server.MapLoaded ? "A map is selected" : "Pick any catch map in osu!."),
            (false, server.BrowserOverlays > 0 ? "Open in a browser, but not in OBS yet. " + addToObs : addToObs),
        ];
        int next = Array.FindIndex(steps, s => !s.Done);
        for (int i = 0; i < steps.Length; i++)
        {
            var (mark, label) = setupSteps[i];
            mark.Show(steps[i].Done, i == next);
            label.Text = steps[i].Text;
            label.ForeColor = steps[i].Done ? muted : text;
            // Only the first missing step is in bold, so it's clear what to do next.
            label.Font = i == next ? new Font(Font, FontStyle.Bold) : Font;
        }
    }

    // ---- Updates

    private readonly Group updateRow = new() { ColumnCount = 2, Visible = false, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(14, 8, 10, 8) };
    private readonly Label updateLabel = new BoldLabel { AutoSize = true, Margin = Padding.Empty };
    private readonly Label updateNote = new TextLabel() { AutoSize = true, MaximumSize = new Size(290, 0), Margin = new Padding(0, 2, 0, 0) };
    private readonly PushButton updateButton = button("Update now", () => { });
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

    // ---- Which pp: beside every tab, since the leaderboard layout shows the pp card too

    private readonly Dictionary<string, ReworkCalculator> loadedReworks = new();
    private readonly List<(ChoiceButton Button, Func<Rework?> Rework)> modeButtons = [];
    private readonly ContextMenuStrip otherReworks = new();
    private Rework? mode;
    private bool switching; // clicks wait for a download to finish

    private Control buildPpMode()
    {
        var box = column();
        box.Margin = new Padding(0, 14, 0, 0);
        var name = heading("Calculate with");
        name.Margin = new Padding(0, 0, 0, 4);
        box.Controls.Add(name);
        void add(Func<Rework?> rework, Action click)
        {
            var b = new ChoiceButton { MinimumSize = new Size(SideInner, 0), Margin = new Padding(0, 0, 0, 2) };
            b.Click += (_, _) => click();
            modeButtons.Add((b, rework));
            box.Controls.Add(b);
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
        modeButtons[^1].Button.Menu = true;
        foreach (var rework in Reworks.All.Where(r => !r.Confirmed))
            otherReworks.Items.Add(new ToolStripMenuItem(rework.Description, null, (_, _) => pick(rework)) { Tag = rework });

        compare = toggle("Compare with live pp", () => settings.CompareLive, v => settings.CompareLive = v);
        compare.MinimumSize = new Size(SideInner - 33 - 10, 0);
        compare.Margin = new Padding(33, 8, 0, 0); // under the names above, up to where their arrow ends
        box.Controls.Add(compare);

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
        for (int i = 0; i < modeButtons.Count; i++)
        {
            var (b, get) = modeButtons[i];
            bool other = i == modeButtons.Count - 1;
            var rework = get();
            bool on = other ? rework != null : rework == mode, missing = rework != null && !Reworks.IsDownloaded(rework);
            b.Chosen = on;
            b.Extra = missing ? "Download" : "";
            b.Note = rework switch
            {
                null => "",
                { Confirmed: true } => "Not live yet",
                { Historical: true } => "How pp used to work",
                _ => "A proposal, not osu!'s pp",
            };
            b.Text = rework?.ShortName ?? (other ? "Other reworks" : "Live pp"); // after the note: this is what makes it measure its height again
            b.NoteColour = on && rework != null ? notLive : muted;
            b.AccessibleName = b.Text + (on ? ", selected" : missing ? ", needs a download" : "");
            b.AccessibleDescription = b.Note;
            tip.SetToolTip(b, missing ? "Asks before downloading its calculator, the first time" : rework?.Description);
            b.Invalidate();
        }
        foreach (ToolStripMenuItem item in otherReworks.Items)
        {
            var rework = (Rework)item.Tag!;
            item.Checked = rework == mode;
            item.ShortcutKeyDisplayString = Reworks.IsDownloaded(rework) ? "" : "↓ download";
        }
        compare.Visible = mode != null;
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

    private Toggle compare = null!;
    private PushButton refreshButton = null!;
    private readonly Label scoresStatus = new TextLabel() { AutoSize = true, MaximumSize = new Size(RowWidth - 130, 0), ForeColor = muted, Anchor = AnchorStyles.Left, Margin = Padding.Empty };

    // ---- Helpers

    private void ui(Action action)
    {
        if (IsHandleCreated) BeginInvoke(action);
    }

    private void changed(bool publish = true)
    {
        settings.Save();
        sample.Show(settings);
        ppWindow.Apply();
        refreshCovered();
        if (publish) server.PublishSettings();
    }

    internal static void open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    /// <summary>The overlay's accent colour marks what's chosen here too, and fills the Copy button and the new version bar.</summary>
    private void paintAccent()
    {
        Accent = ColorTranslator.FromHtml(settings.Accent);
        updateRow.BackColor = Accent;
        updateLabel.ForeColor = updateNote.ForeColor = onTop(Accent);
        updateButton.Fill = onTop(Accent) == Color.Black ? back : Color.White;
        sample.Show(settings);
        paintCopy();
        showMode();
        Invalidate(true);
    }

    /// <summary>Copy stands out until an overlay is in OBS; after that it's a button like the others.</summary>
    private void paintCopy()
    {
        foreach (var b in copyButtons)
        {
            b.Primary = !seenInObs;
            b.Invalidate();
        }
    }

    private static ComboBox list(string name, int width, params string[] items)
    {
        var box = new DropDown { Width = width, AccessibleName = name };
        box.Items.AddRange(items);
        return box;
    }

    private AccentCheck check(string name, Func<bool> get, Action<bool> set) => bind(new AccentCheck { Text = name }, get, set);

    private Toggle toggle(string name, Func<bool> get, Action<bool> set) => bind(new Toggle { Text = name, MinimumSize = new Size(RowWidth, 0) }, get, set);

    private T bind<T>(T box, Func<bool> get, Action<bool> set) where T : CheckBox
    {
        box.Checked = get();
        box.CheckedChanged += (_, _) => { set(box.Checked); changed(); };
        return box;
    }

    private Slider slider(string name, int min, int max, int value, Action<int> set)
    {
        var s = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Size = new Size(260, 26), AccessibleName = name };
        s.ValueChanged += (_, _) => { set(s.Value); changed(); };
        return s;
    }

    /// <summary>A whole number to type. Kept as soon as it's one that works; anything else goes back when leaving the box.</summary>
    private Field number(string name, int min, int max, Func<int> get, Action<int> set)
    {
        var f = new Field($"{get()}", name) { Width = 90 };
        f.Box.MaxLength = $"{max}".Length;
        f.Box.KeyPress += (_, e) => e.Handled = !char.IsControl(e.KeyChar) && !char.IsAsciiDigit(e.KeyChar);
        f.Box.TextChanged += (_, _) =>
        {
            if (!int.TryParse(f.Box.Text, out int v) || v < min || v > max || v == get()) return;
            set(v);
            changed(publish: false);
        };
        f.Box.Leave += (_, _) => f.Box.Text = $"{get()}";
        return f;
    }

    private readonly Sample sample = new() { Size = new Size(PageWidth, 118), Margin = new Padding(0, 10, 0, 0), AccessibleName = "Example of the look", AccessibleRole = AccessibleRole.Graphic };

    /// <summary>Theme, accent, opacity and font on a small made-up pp card, so they can be picked without OBS or the browser.</summary>
    private sealed class Sample : Control
    {
        private bool track;
        private int opacity;
        private string font = "";

        public Sample()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }

        public void Show(Settings s)
        {
            (track, opacity) = (s.Theme == "track", s.BackgroundOpacity);
            font = Fonts.Overlay(s);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float u = DeviceDpi / 96f;
            g.Clear(behind(this));
            smooth(g);
            // Something bright behind the card, as a game would be, so the opacity shows.
            using (var path = rounded(ClientRectangle, 8 * u))
            {
                using var sky = new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle, Color.FromArgb(92, 116, 158), Color.FromArgb(158, 112, 138), 20f);
                g.FillPath(sky, path);
            }
            var card = new RectangleF(75 * u, 14 * u, 320 * u, 90 * u);
            fillRound(g, card, 10 * u, Color.FromArgb(opacity * 255 / 100, track ? Color.FromArgb(18, 18, 20) : Color.FromArgb(14, 15, 20)));
            Color quiet = Color.FromArgb(154, 160, 173);
            using var small = new Font(font, 8.5f, FontStyle.Bold);
            using var big = new Font(font, 20f, FontStyle.Bold);
            using var white = new SolidBrush(Color.White);
            using var grey = new SolidBrush(quiet);
            using var accent = new SolidBrush(Accent);
            using var right = new StringFormat { Alignment = StringAlignment.Far };
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            float l = card.X + 12 * u, r = card.Right - 12 * u;
            g.DrawString("Artist - Title", small, white, l - 2 * u, card.Y + 8 * u);
            g.DrawString("HDDT", small, accent, r + 2 * u, card.Y + 8 * u, right);
            var graph = Enumerable.Range(0, 60).Select(i => new PointF(l + i * (r - l) / 59, card.Y + (39 - 8 * MathF.Sin(i * 0.42f) * MathF.Cos(i * 0.13f)) * u)).ToArray();
            using (var ahead = new Pen(Color.FromArgb(90, 255, 255, 255), 1.5f * u)) g.DrawCurve(ahead, graph[35..]);
            using (var played = new Pen(Accent, 1.5f * u)) g.DrawCurve(played, graph[..36]);
            g.DrawString("451pp", big, white, l - 4 * u, card.Bottom - 38 * u);
            g.DrawString("if FC 480pp", small, grey, r + 2 * u, card.Bottom - 26 * u, right);
        }
    }

    private sealed record CardParts(bool Title, bool Graph, bool Pp, bool FcPp, bool Stats);

    /// <summary>One style of the pp card, as a small picture to click. Without parts it's the one for choosing them yourself.</summary>
    private sealed class StyleTile(CardParts? parts) : RadioButton
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float u = DeviceDpi / 96f;
            bool hover = ClientRectangle.Contains(PointToClient(MousePosition));
            g.Clear(behind(this));
            smooth(g);
            fillRound(g, ClientRectangle, 6 * u, hover || Checked ? field : mix(panel, field, 0.35f));
            var colour = readable(Accent);
            float left = (Width / u - 134) / 2; // the pictures are drawn 134 wide
            using var small = new Font(Font.FontFamily, 7f, FontStyle.Bold);
            using var big = new Font(Font.FontFamily, 11f, FontStyle.Bold);
            using var quiet = new SolidBrush(muted);
            void words(string s, Font font, Color c, float x, float y) => TextRenderer.DrawText(g, s, font, new Point((int)((x + left) * u), (int)(y * u)), c, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            void bar(float x, float y, float w) => g.FillRectangle(quiet, (x + left) * u, y * u, w * u, 2 * u);
            void card(float x, float y, float w, float h) => fillRound(g, new RectangleF((x + left) * u, y * u, w * u, h * u), 4 * u, back);
            if (parts == null)
            {
                for (int i = 0; i < 3; i++)
                {
                    using var edge = new Pen(i == 1 ? muted : colour, 1.4f * u);
                    g.DrawRectangle(edge, (42 + left) * u, (10 + i * 13) * u, 8 * u, 8 * u);
                    bar(56, 13 + i * 13, i == 1 ? 24 : 34);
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
                if (parts.Title) { bar(21, y, 52); y += 7; }
                if (parts.Graph)
                {
                    using var pen = new Pen(colour, 1.4f * u);
                    g.DrawCurve(pen, Enumerable.Range(0, 24).Select(i => new PointF((21 + left + i * 4) * u, (y + 6 - 5 * MathF.Sin(i * 0.9f) * MathF.Cos(i * 0.31f)) * u)).ToArray());
                    y += 15;
                }
                words("451pp", small, text, 21, y);
                bar(78, y + 2, 35);
                bar(66, y + 8, 47);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, (int)(54 * u), Width, (int)(20 * u)), Checked ? colour : text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            bool focus = Focused && ShowFocusCues;
            if (Checked || hover || focus) drawRound(g, ClientRectangle, 6 * u, focus ? text : Checked ? colour : line, (Checked || focus ? 2 : 1) * u);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    }

}
