using System.Diagnostics;

namespace CatchLive;

/// <summary>The window that stays open while osu!catch Live PP runs: connection status, the overlay URL, and the overlay settings.</summary>
internal sealed class MainWindow : Form
{
    private readonly Server server;
    private readonly Settings settings;
    private readonly Label status = new() { AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont!.FontFamily, 11, FontStyle.Bold), Text = "Starting..." };
    private readonly Label mapLabel = new() { AutoSize = true, MaximumSize = new Size(420, 0), ForeColor = SystemColors.GrayText, Text = "No map yet" };

    public MainWindow(Server server, Settings settings)
    {
        this.server = server;
        this.settings = settings;
        Text = "osu!catch Live PP";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        StartPosition = FormStartPosition.CenterScreen;
        Font = SystemFonts.MessageBoxFont!;

        var root = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(16), WrapContents = false };
        Controls.Add(root);
        root.Controls.Add(status);
        root.Controls.Add(mapLabel);
        root.Controls.Add(updateRow);
        updateRow.Controls.Add(updateLabel);
        updateRow.Controls.Add(updateButton);
        updateButton.Click += async (_, _) => await installUpdate();
        Shown += async (_, _) => await checkForUpdate();

        root.Controls.Add(setupPanel);
        server.SetupChanged += () => ui(updateSetup);
        updateSetup();

        string url = $"http://localhost:{server.Port}/";
        root.Controls.Add(heading("Add this as a Browser Source in OBS (470 x 200)"));
        var urlRow = row();
        urlRow.Controls.Add(new TextBox { Text = url, ReadOnly = true, Width = 220, TabStop = false });
        urlRow.Controls.Add(button("Copy", () => Clipboard.SetText(url)));
        urlRow.Controls.Add(button("Preview", () => Process.Start(new ProcessStartInfo(url + "?demo") { UseShellExecute = true })));
        root.Controls.Add(urlRow);

        root.Controls.Add(heading("Or the leaderboard layout, with the pp card (1920 x 1080)"));
        var boardRow = row();
        boardRow.Controls.Add(new TextBox { Text = url + "leaderboard", ReadOnly = true, Width = 220, TabStop = false });
        boardRow.Controls.Add(button("Copy", () => Clipboard.SetText(url + "leaderboard")));
        boardRow.Controls.Add(button("Preview", () => Process.Start(new ProcessStartInfo(url + "leaderboard?demo") { UseShellExecute = true })));
        boardRow.Controls.Add(button("Refresh scores", server.Leaderboard.Refresh));
        root.Controls.Add(boardRow);
        var boardStatus = new Label { AutoSize = true, MaximumSize = new Size(420, 0), ForeColor = SystemColors.GrayText, Text = "No scores read for this map yet." };
        root.Controls.Add(boardStatus);
        var sortRow = row();
        sortRow.Controls.Add(new Label { Text = "Sort by", AutoSize = true, Margin = new Padding(0, 7, 6, 0) });
        var sort = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
        sort.Items.AddRange(["pp", "score"]);
        sort.SelectedIndex = settings.LeaderboardSort == "score" ? 1 : 0;
        sort.SelectedIndexChanged += (_, _) => { settings.LeaderboardSort = (string)sort.SelectedItem!; changed(); };
        sortRow.Controls.Add(sort);
        var fade = check("Fade out between plays", () => settings.LeaderboardFade, v => settings.LeaderboardFade = v);
        fade.Margin = new Padding(16, 6, 0, 0);
        sortRow.Controls.Add(fade);
        root.Controls.Add(sortRow);
        server.Leaderboard.StatusChanged += text => ui(() => boardStatus.Text = text);

        root.Controls.Add(heading("Show"));
        root.Controls.Add(check("Map title", () => settings.ShowTitle, v => settings.ShowTitle = v));
        root.Controls.Add(check("Difficulty graph", () => settings.ShowGraph, v => settings.ShowGraph = v));
        root.Controls.Add(check("Current pp", () => settings.ShowPp, v => settings.ShowPp = v));
        root.Controls.Add(check("If FC pp", () => settings.ShowFcPp, v => settings.ShowFcPp = v));
        root.Controls.Add(check("Stars, accuracy, misses, combo", () => settings.ShowStats, v => settings.ShowStats = v));

        root.Controls.Add(heading("PP mode"));
        var ppMode = ppModeBox();
        root.Controls.Add(ppMode);
        var compare = check("Compare with live pp", () => settings.CompareLive, v => settings.CompareLive = v);
        compare.Enabled = ppMode.SelectedIndex != 0;
        ppMode.SelectedIndexChanged += (_, _) => compare.Enabled = ppMode.SelectedIndex != 0;
        root.Controls.Add(compare);
        root.Controls.Add(new Label
        {
            Text = "Anything but Live isn't osu!'s current pp. The overlay labels it so viewers can tell.",
            AutoSize = true, MaximumSize = new Size(420, 0), ForeColor = SystemColors.GrayText,
        });

        root.Controls.Add(heading("Look"));
        var look = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
        var swatch = new Button { Width = 80, Height = 26, FlatStyle = FlatStyle.Flat, BackColor = ColorTranslator.FromHtml(settings.Accent) };
        swatch.Click += (_, _) =>
        {
            using var dialog = new ColorDialog { Color = swatch.BackColor, FullOpen = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            swatch.BackColor = dialog.Color;
            settings.Accent = $"#{dialog.Color.R:x2}{dialog.Color.G:x2}{dialog.Color.B:x2}";
            changed();
        };
        var opacity = number(0, 100, settings.BackgroundOpacity, v => settings.BackgroundOpacity = v);
        var theme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        foreach (var t in Settings.Themes) theme.Items.Add(t.Name);
        theme.SelectedIndex = Math.Max(0, Array.FindIndex(Settings.Themes, t => t.Id == settings.Theme));
        theme.SelectedIndexChanged += (_, _) =>
        {
            var t = Settings.Themes[theme.SelectedIndex];
            if (t.Id == settings.Theme) return;
            // Picking a theme also resets the accent and opacity to the theme's own; both can be changed after.
            settings.Theme = t.Id;
            settings.Accent = t.Accent;
            swatch.BackColor = ColorTranslator.FromHtml(t.Accent);
            opacity.Value = t.Opacity;
            changed();
        };
        addRow(look, "Theme", theme);
        addRow(look, "Accent colour", swatch);
        addRow(look, "Size (%)", number(50, 300, settings.ScalePercent, v => settings.ScalePercent = v));
        addRow(look, "Background opacity (%)", opacity);
        addRow(look, "Port (restart to apply)", number(1024, 65535, settings.Port, v => settings.Port = v, publish: false));
        root.Controls.Add(look);

        server.StatusChanged += text => ui(() => status.Text = lastStatus = text);
        server.MapChanged += text => ui(() => mapLabel.Text = text);
    }

    // Setup checklist: ticks itself off, and says exactly what to do for the first step that's missing.
    private readonly TableLayoutPanel setupPanel = new() { ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
    private readonly (Label Mark, Label Text)[] setupSteps = [.. Enumerable.Range(0, 3).Select(_ => (
        new Label { AutoSize = true, Margin = new Padding(0, 2, 4, 2), Font = new Font(SystemFonts.MessageBoxFont!, FontStyle.Bold) },
        new Label { AutoSize = true, Margin = new Padding(0, 2, 0, 2), MaximumSize = new Size(400, 0) }))];

    private void updateSetup()
    {
        if (setupPanel.Controls.Count == 0)
            foreach (var (mark, text) in setupSteps) { setupPanel.Controls.Add(mark); setupPanel.Controls.Add(text); }

        (bool Done, string DoneText, string Todo)[] steps =
        [
            (server.OsuFound, "osu! is running", "Start osu! (osu!stable, not lazer)."),
            (server.MapLoaded, "A map is selected", "Pick any catch map in osu!."),
            (server.ObsOverlays > 0, "The overlay is in OBS",
                server.BrowserOverlays > 0
                    ? "Open in a browser, but not in OBS yet. In OBS: Sources, +, Browser, paste the URL below, Width 470, Height 200."
                    : "Add it to OBS: Sources, +, Browser, paste the URL below, Width 470, Height 200."),
        ];
        bool allDone = steps.All(st => st.Done);
        for (int i = 0; i < steps.Length; i++)
        {
            var (mark, text) = setupSteps[i];
            var st = steps[i];
            // Once everything is set up, only the last line stays: a quiet "all set".
            bool visible = !allDone || i == steps.Length - 1;
            mark.Visible = text.Visible = visible;
            mark.Text = st.Done ? "\u2713" : $"{i + 1}.";
            mark.ForeColor = st.Done ? Color.SeaGreen : SystemColors.ControlText;
            text.Text = allDone ? "All set: the overlay is live in OBS." : st.Done ? st.DoneText : st.Todo;
            text.ForeColor = st.Done ? SystemColors.GrayText : SystemColors.ControlText;
            // Only the first missing step is in bold, so it's clear what to do next.
            bool next = !st.Done && steps.Take(i).All(p => p.Done);
            text.Font = new Font(SystemFonts.MessageBoxFont!, next ? FontStyle.Bold : FontStyle.Regular);
        }
    }

    private readonly FlowLayoutPanel updateRow = new() { AutoSize = true, WrapContents = false, Visible = false, Margin = new Padding(0, 8, 0, 0) };
    private readonly Label updateLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 8, 0), Font = new Font(SystemFonts.MessageBoxFont!, FontStyle.Bold) };
    private readonly Button updateButton = new() { Text = "Update", AutoSize = true };
    private UpdateInfo? update;

    private async Task checkForUpdate()
    {
        update = await Updater.Check();
        if (update == null) return;
        updateLabel.Text = $"Update available: v{update.Version}";
        // A build run from source can't replace itself: point to the download instead.
        updateButton.Text = Updater.CanSelfUpdate ? $"Update ({update.Size / 1048576.0:F0} MB)" : "Open download page";
        updateRow.Visible = true;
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
    private string lastStatus = "Starting...";

    private ComboBox ppModeBox()
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 400 };
        box.Items.Add("Live (osu!'s current pp)");
        foreach (var r in Reworks.All) box.Items.Add($"{(r.Historical ? "Historical" : "Proposed")}: {r.Description}");

        int current = 0;
        var saved = Reworks.Find(settings.PpMode);
        if (saved != null && Reworks.IsDownloaded(saved) && tryLoad(saved) is { } calc)
        {
            server.SetRework(calc);
            current = Array.IndexOf(Reworks.All, saved) + 1;
        }
        else if (settings.PpMode != "live")
        {
            settings.PpMode = "live";
            settings.Save();
        }
        box.SelectedIndex = current;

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
                busy = false;
            }
        };
        return box;
    }

    private async Task<bool> download(Rework rework)
    {
        status.Text = "Checking the download...";
        long? size = await Reworks.DownloadSize(rework);
        status.Text = lastStatus;
        if (size == null)
        {
            MessageBox.Show(this, $"The calculator for \"{rework.Description}\" can't be downloaded right now. Check your internet connection, or it may not be built for version {Reworks.AppVersion} yet.",
                "osu!catch Live PP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        var answer = MessageBox.Show(this,
            $"Download the calculator for \"{rework.Description}\" ({size.Value / 1048576.0:F1} MB) from this app's GitHub page?\n\nIt isn't osu!'s current pp: {(rework.Historical ? "it's how pp used to be" : "it's a proposed pp rework")}.",
            "osu!catch Live PP", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return false;

        status.Text = "Downloading...";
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
        finally { status.Text = lastStatus; }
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

    private void ui(Action action)
    {
        if (IsHandleCreated) BeginInvoke(action);
    }

    private void changed(bool publish = true)
    {
        settings.Save();
        if (publish) server.PublishSettings();
    }

    private static Label heading(string text) =>
        new() { Text = text, AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont!, FontStyle.Bold), Margin = new Padding(0, 14, 0, 4) };

    private static FlowLayoutPanel row() => new() { AutoSize = true, WrapContents = false, Margin = Padding.Empty };

    private static Button button(string text, Action onClick)
    {
        var b = new Button { Text = text, AutoSize = true };
        b.Click += (_, _) => onClick();
        return b;
    }

    private CheckBox check(string text, Func<bool> get, Action<bool> set)
    {
        var c = new CheckBox { Text = text, Checked = get(), AutoSize = true };
        c.CheckedChanged += (_, _) => { set(c.Checked); changed(); };
        return c;
    }

    private NumericUpDown number(int min, int max, int value, Action<int> set, bool publish = true)
    {
        var n = new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 80 };
        n.ValueChanged += (_, _) => { set((int)n.Value); changed(publish); };
        return n;
    }

    private static void addRow(TableLayoutPanel table, string label, Control control)
    {
        table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 16, 6) });
        table.Controls.Add(control);
    }
}
