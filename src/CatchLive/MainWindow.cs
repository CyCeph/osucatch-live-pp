using System.Diagnostics;

namespace CatchLive;

/// <summary>
/// The window that stays open while osu!catch Live PP runs: a status line, and a tab each for the pp card,
/// the leaderboard layout, and the settings both share. Small enough to sit beside OBS.
/// </summary>
internal sealed class MainWindow : Form
{
    private static readonly Color back = Color.FromArgb(20, 21, 26), field = Color.FromArgb(34, 36, 44), line = Color.FromArgb(66, 70, 82),
        text = Color.FromArgb(244, 245, 247), muted = Color.FromArgb(162, 168, 181), good = Color.FromArgb(95, 211, 138), wait = Color.FromArgb(242, 184, 75), bad = Color.FromArgb(255, 125, 138);
    private const int ContentWidth = 420;

    private readonly Server server;
    private readonly Settings settings;
    private readonly TableLayoutPanel root = column();
    private readonly Panel pageHost = new() { Margin = new Padding(0, 12, 0, 0) };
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
        root.Controls.Add(statusRow());
        root.Controls.Add(problem);
        root.Controls.Add(buildUpdateRow());
        root.Controls.Add(buildSetup());

        var tabRow = row();
        tabRow.Margin = new Padding(0, 12, 0, 0);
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
        showModeExtras();
        refreshStatus();
        ResumeLayout();

        server.Changed += () => ui(refreshStatus);
        server.Leaderboard.StatusChanged += () => ui(refreshScores);
        // Keeps "Updated 1 min ago" true while the window is open.
        var clock = new System.Windows.Forms.Timer { Interval = 5000, Enabled = true };
        clock.Tick += (_, _) => refreshScores();
        DpiChanged += (_, _) => BeginInvoke(refreshStatus);
        Shown += async (_, _) =>
        {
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
        page.Controls.Add(obsSource("", 470, 200));

        page.Controls.Add(heading("Show"));
        var show = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = Padding.Empty };
        show.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        show.Controls.Add(check("Map title", () => settings.ShowTitle, v => settings.ShowTitle = v));
        show.Controls.Add(check("Current pp", () => settings.ShowPp, v => settings.ShowPp = v));
        show.Controls.Add(check("Difficulty graph", () => settings.ShowGraph, v => settings.ShowGraph = v));
        show.Controls.Add(check("If FC pp", () => settings.ShowFcPp, v => settings.ShowFcPp = v));
        var stats = check("Stars, accuracy, misses, combo", () => settings.ShowStats, v => settings.ShowStats = v);
        show.Controls.Add(stats);
        show.SetColumnSpan(stats, 2);
        page.Controls.Add(show);

        var size = row();
        size.Margin = new Padding(0, 8, 0, 0);
        size.Controls.Add(label("Size (%)"));
        size.Controls.Add(number("Size in percent", 50, 300, settings.ScalePercent, v => settings.ScalePercent = v));
        page.Controls.Add(size);

        page.Controls.Add(heading("PP mode"));
        var mode = ppModeBox();
        mode.Width = ContentWidth;
        mode.Margin = new Padding(0, 2, 0, 0);
        page.Controls.Add(mode);
        compare = check("Compare with live pp", () => settings.CompareLive, v => settings.CompareLive = v);
        compare.Margin = new Padding(0, 8, 0, 0);
        page.Controls.Add(compare);
        page.Controls.Add(modeWarning);
        return page;
    }

    private TableLayoutPanel boardPage()
    {
        var page = column();
        page.Controls.Add(obsSource("leaderboard", 1920, 1080));
        page.Controls.Add(hint("The map's top 100 with your play climbing it. It includes the pp card, so you only need this one."));

        var layoutRow = row();
        layoutRow.Margin = new Padding(0, 10, 0, 0);
        layoutRow.Controls.Add(button("Edit layout", () => open($"http://localhost:{server.Port}/leaderboard?edit")));
        layoutRow.Controls.Add(label("Move, resize or hide each part, in your browser."));
        page.Controls.Add(layoutRow);

        var sortRow = row();
        sortRow.Margin = new Padding(0, 14, 0, 0);
        sortRow.Controls.Add(label("Sort by"));
        var sort = list("Sort by", 90, "pp", "score");
        sort.SelectedIndex = settings.LeaderboardSort == "score" ? 1 : 0;
        sort.SelectedIndexChanged += (_, _) => { settings.LeaderboardSort = (string)sort.SelectedItem!; changed(); };
        sortRow.Controls.Add(sort);
        page.Controls.Add(sortRow);

        var fade = check("Fade out between plays", () => settings.LeaderboardFade, v => settings.LeaderboardFade = v);
        fade.Margin = new Padding(0, 10, 0, 0);
        page.Controls.Add(fade);
        var player = check("Player card: picture, flag, world and country rank", () => settings.ShowPlayer, v => settings.ShowPlayer = v);
        page.Controls.Add(player);
        var resultsRow = row();
        var resultsCheck = check("Results screen after a play, over osu!'s own", () => settings.ShowResults, v => settings.ShowResults = v);
        resultsRow.Controls.Add(resultsCheck);
        resultsRow.Controls.Add(button("Preview", () => open($"http://localhost:{server.Port}/leaderboard?results")));
        page.Controls.Add(resultsRow);
        server.LayoutEdited += (layout, showPlayer) => ui(() =>
        {
            settings.Layout = layout;
            settings.ShowPlayer = showPlayer;
            player.Checked = showPlayer;
            changed();
        });

        var scores = row();
        scores.Margin = new Padding(0, 14, 0, 0);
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

        page.Controls.Add(heading("Advanced"));
        var port = row();
        port.Controls.Add(label("Port"));
        port.Controls.Add(number("Port", 1024, 65535, settings.Port, v => settings.Port = v, publish: false));
        page.Controls.Add(port);
        page.Controls.Add(hint("Restart the app after changing the port, then copy the new URL into OBS."));
        return page;
    }

    /// <summary>The URL to paste into OBS, the size to type there, and a preview in the browser.</summary>
    private Control obsSource(string path, int width, int height)
    {
        string url = $"http://localhost:{server.Port}/{path}";
        var box = column();
        box.Controls.Add(new BoldLabel { Text = $"OBS Browser Source, {width} x {height}", AutoSize = true, Margin = Padding.Empty });
        var urlRow = row();
        urlRow.Margin = new Padding(0, 4, 0, 0);
        urlRow.Controls.Add(new TextBox
        {
            Text = url, ReadOnly = true, Width = 254, TabStop = false, BackColor = field, ForeColor = text,
            BorderStyle = BorderStyle.FixedSingle, AccessibleName = "URL for OBS", Margin = new Padding(0, 3, 8, 0),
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
        copy.Size = preview.Size = new Size(76, 27);
        copy.Padding = preview.Padding = Padding.Empty;
        urlRow.Controls.Add(copy);
        urlRow.Controls.Add(preview);
        box.Controls.Add(urlRow);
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
        dot.ForeColor = server.Problem != null ? bad : map != null ? good : wait;
        bool stopped = server.Problem != null && !server.OsuFound;
        state.Text = busy ?? (stopped ? "Not running" : server.OsuFound ? "Connected" : "Waiting for osu!");
        mapName.Text = stopped ? "" : map?.Name ?? (server.OsuFound ? "Pick any catch map in osu!." : "Start osu!stable (not lazer).");
        mapName.ForeColor = map != null ? text : muted;
        mapStars.Text = map == null ? "" : $"{map.Mods} {map.Stars:F2}★".Trim();
        tip.SetToolTip(mapName, map?.Name);
        problem.Text = server.Problem ?? (server.OsuFound ? server.MapProblem : null) ?? "";
        problem.Visible = problem.Text != "";
        refreshButton.Enabled = map != null;
        // Set here rather than once: Windows Forms doesn't rescale it when the window changes screens.
        updateButton.Font = new Font(Font, FontStyle.Bold);
        refreshSetup();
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

        const string addToObs = "In OBS: Sources, +, Browser. Paste the URL from the PP card or Leaderboard tab, and set the size shown there.";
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

    private readonly TableLayoutPanel updateRow = new() { ColumnCount = 2, RowCount = 1, AutoSize = true, Visible = false, Margin = new Padding(0, 10, 0, 0), Padding = new Padding(10, 6, 6, 6), BackColor = field, MinimumSize = new Size(ContentWidth, 0), MaximumSize = new Size(ContentWidth, 0) };
    private readonly Label updateLabel = new BoldLabel { AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty };
    private readonly Button updateButton = button("Update", () => { });

    private Control buildUpdateRow()
    {
        updateRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        updateRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        updateRow.Controls.Add(updateLabel);
        updateRow.Controls.Add(updateButton);
        updateButton.Margin = Padding.Empty;
        updateButton.Click += async (_, _) => await installUpdate();
        return updateRow;
    }

    private UpdateInfo? update;

    private async Task checkForUpdate()
    {
        update = await Updater.Check();
        if (update == null) return;
        updateLabel.Text = $"Update available: v{update.Version}";
        // A build run from source can't replace itself: point to the download instead.
        updateButton.Text = Updater.CanSelfUpdate ? $"Update ({update.Size / 1048576.0:F0} MB)" : "Open download page";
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
        updateButton.Enabled = false;
        try
        {
            await Updater.Install(update, new Progress<int>(p => updateLabel.Text = $"Downloading v{update.Version}... {p}%"));
            Environment.Exit(0);
        }
        catch (Exception e)
        {
            updateLabel.Text = $"Update failed: {e.Message}";
            updateButton.Enabled = true;
        }
    }

    private readonly Dictionary<string, ReworkCalculator> loadedReworks = new();

    private ComboBox ppModeBox()
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "PP mode" };
        box.Items.Add("Live (osu!'s current pp)");
        foreach (var r in Reworks.All) box.Items.Add($"{(r.Historical ? "Historical" : "Proposed")}: {r.Description}");

        int current = 0;
        var saved = Reworks.Find(settings.PpMode);
        if (saved != null && Reworks.IsDownloaded(saved) && tryLoad(saved) is { } calc)
        {
            server.SetRework(calc);
            current = Array.IndexOf(Reworks.All, saved) + 1;
        }
        else if (saved == null) settings.PpMode = "live";
        box.SelectedIndex = current;

        // The mode was picked before, but this version has a newer calculator for it: get it and carry on.
        if (saved != null && current == 0) Shown += async (_, _) =>
        {
            box.Enabled = false;
            setBusy($"Getting the new {saved.ShortName} calculator...");
            try { await Reworks.Download(saved); }
            catch { } // offline: live pp for now, and another try at the next start
            setBusy(null);
            box.Enabled = true;
            if (Reworks.IsDownloaded(saved)) box.SelectedIndex = Array.IndexOf(Reworks.All, saved) + 1;
        };

        bool busy = false;
        box.SelectedIndexChanged += async (_, _) =>
        {
            if (busy || box.SelectedIndex == current) return;
            busy = true;
            box.Enabled = false;
            try
            {
                if (box.SelectedIndex == 0)
                {
                    server.SetRework(null);
                    settings.PpMode = "live";
                }
                else
                {
                    var rework = Reworks.All[box.SelectedIndex - 1];
                    if (!Reworks.IsDownloaded(rework) && !await download(rework))
                    {
                        box.SelectedIndex = current;
                        return;
                    }
                    if (tryLoad(rework) is not { } calc)
                    {
                        box.SelectedIndex = current;
                        return;
                    }
                    server.SetRework(calc);
                    settings.PpMode = rework.Id;
                }
                current = box.SelectedIndex;
                changed(publish: false);
            }
            finally
            {
                box.Enabled = true;
                showModeExtras();
                busy = false;
            }
        };
        return box;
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
            $"Download the calculator for \"{rework.Description}\" ({size.Value / 1048576.0:F1} MB) from this app's GitHub page?\n\nIt isn't osu!'s current pp: {(rework.Historical ? "it's how pp used to be" : "it's a proposed pp rework")}.",
            "osu!catch Live PP", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return false;

        setBusy("Downloading...");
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
    private Button refreshButton = null!;
    private readonly Label scoresStatus = new() { AutoSize = true, MaximumSize = new Size(ContentWidth - 130, 0), ForeColor = muted, Anchor = AnchorStyles.Left, Margin = new Padding(6, 0, 0, 0) };
    private readonly Label modeWarning = hint("This isn't osu!'s current pp. The overlay labels it so viewers can tell. Leaderboard rows always show osu!'s real pp.", wait);

    private void showModeExtras() => compare.Visible = modeWarning.Visible = settings.PpMode != "live";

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

    /// <summary>The overlay's accent colour marks the open tab and the Update button here too.</summary>
    private void paintAccent()
    {
        var accent = ColorTranslator.FromHtml(settings.Accent);
        foreach (var (tab, _) in tabs) { tab.Accent = accent; tab.Invalidate(); }
        updateButton.BackColor = updateButton.FlatAppearance.MouseOverBackColor = updateButton.FlatAppearance.MouseDownBackColor = accent;
        updateButton.ForeColor = accent.R * 0.299 + accent.G * 0.587 + accent.B * 0.114 > 140 ? Color.Black : Color.White;
    }

    private static TableLayoutPanel column() => new() { ColumnCount = 1, AutoSize = true, Margin = Padding.Empty };

    private static FlowLayoutPanel row() => new() { AutoSize = true, WrapContents = false, Margin = Padding.Empty };

    private static Label heading(string title) => new BoldLabel { Text = title, AutoSize = true, Margin = new Padding(0, 14, 0, 2) };

    private static Label label(string name) => new() { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 10, 0) };

    private static Label hint(string words, Color? colour = null) =>
        new() { Text = words, AutoSize = true, MaximumSize = new Size(ContentWidth, 0), ForeColor = colour ?? muted, Margin = new Padding(0, 6, 0, 0), UseMnemonic = false };

    private static Button button(string name, Action onClick)
    {
        var b = new Button { Text = name, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = field, ForeColor = text, Padding = new Padding(4, 0, 4, 0), Margin = new Padding(0, 1, 6, 0), MinimumSize = new Size(0, 27) };
        focusBorder(b);
        b.Click += (_, _) => onClick();
        return b;
    }

    private static void focusBorder(Button b)
    {
        b.FlatAppearance.BorderColor = line;
        b.GotFocus += (_, _) => b.FlatAppearance.BorderColor = text;
        b.LostFocus += (_, _) => b.FlatAppearance.BorderColor = line;
    }

    private static ComboBox list(string name, int width, params string[] items)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, AccessibleName = name, Margin = new Padding(0, 3, 0, 3) };
        box.Items.AddRange(items);
        return box;
    }

    private CheckBox check(string name, Func<bool> get, Action<bool> set)
    {
        var c = new CheckBox { Text = name, Checked = get(), AutoSize = true, Margin = new Padding(0, 3, 0, 3) };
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

    /// <summary>A label in the window's font, bold. Follows it when the window moves to a screen with another scaling.</summary>
    private sealed class BoldLabel : Label
    {
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); follow(); }
        protected override void OnParentFontChanged(EventArgs e) { base.OnParentFontChanged(e); follow(); }
        private void follow() { if (Parent != null) Font = new Font(Parent.Font, FontStyle.Bold); }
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
