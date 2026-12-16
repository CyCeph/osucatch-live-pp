using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CatchLive;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Numbers look the same on every PC. Not InvariantGlobalization: without language data, WinForms throws when the keyboard language changes.
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

        // osucatch-live-pp pp <file.osu> <mods> <300> <100> <50> <katu> <miss> <combo>: pp of a finished play, for checking against osu!.
        if (args.Length >= 9 && args[0] == "pp")
        {
            AttachConsole(-1);
            var map = new MapPp(File.ReadAllText(args[1]), MapPp.ParseMods(args[2]));
            int[] n = args[3..9].Select(int.Parse).ToArray();
            var live = map.Update(new Hits(n[0], n[1], n[2], n[3], n[4], n[5]));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"pp={live.Pp:F3} fcPp={live.FcPp:F3} ssPp={map.SsPp:F3} stars={live.Stars:F4} acc={live.Accuracy * 100:F2}"));
            return 0;
        }

        // osucatch-live-pp pp-rework <rework folder> <file.osu> <mods> <300> <100> <50> <katu> <miss> <combo>: the same with a rework calculator.
        if (args.Length >= 10 && args[0] == "pp-rework")
        {
            AttachConsole(-1);
            var rework = new ReworkCalculator(Reworks.All[0], Path.GetFullPath(args[1])).Load(File.ReadAllText(args[2]), args[3]);
            int[] n = args[4..10].Select(int.Parse).ToArray();
            var live = rework.Update(new Hits(n[0], n[1], n[2], n[3], n[4], n[5]));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"pp={live.Pp:F3} fcPp={live.FcPp:F3} ssPp={rework.SsPp:F3} stars={live.Stars:F4} acc={live.Accuracy * 100:F2}"));
            return 0;
        }

        // osucatch-live-pp board <beatmap id> <file.osu> [rework folder]: the top 100 worked out here next to osu!'s own pp, and how long it took.
        if (args.Length >= 3 && args[0] == "board")
        {
            AttachConsole(-1);
            var board = LeaderboardFeed.Read(int.Parse(args[1]), false).GetAwaiter().GetResult();
            var rows = new RowPp(File.ReadAllText(args[2]), args.Length > 3 ? new ReworkCalculator(Reworks.All[0], Path.GetFullPath(args[3])) : null);
            var time = System.Diagnostics.Stopwatch.StartNew();
            var priced = rows.Price(board.Scores, true);
            long first = time.ElapsedMilliseconds;
            time.Restart();
            rows.Price(board.Scores, true);
            foreach (var (osu, here) in board.Scores.Zip(priced))
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{osu.Username}	{string.Join(' ', osu.FullMods.Select(m => m.Acronym + m.Settings))}	{osu.Misses}	{osu.Pp:F2}	{here.Pp:F2}"));
            Console.WriteLine($"{priced.Length} rows, {rows.Combinations} mod combinations, {first} ms the first time, {time.ElapsedMilliseconds} ms after that");
            return 0;
        }

        // osucatch-live-pp --port <port>: a test copy beside the running one, which never saves settings.
        int? testPort = args.Length == 2 && args[0] == "--port" ? int.Parse(args[1]) : null;

        // One copy at a time: a second one would only fail to get the overlay port, so it shows the open window instead.
        using var single = new Mutex(false, @"Local\osucatch-live-pp");
        if (testPort == null && !acquire(single, args.Contains(UpdatedArg) ? 15000 : 0))
        {
            nint other = FindWindow(null, "osu!catch Live PP");
            if (other != 0)
            {
                if (IsIconic(other)) ShowWindow(other, 9); // SW_RESTORE
                SetForegroundWindow(other);
            }
            return 0;
        }

        Updater.CleanUp();
        var settings = Settings.Load();
        if (testPort != null) { settings.Port = testPort.Value; settings.ReadOnly = true; }
        else Reworks.CleanUp();
        var server = new Server(settings);
        Application.EnableVisualStyles();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetColorMode(SystemColorMode.Dark);
        Application.ThreadException += (_, e) =>
        {
            // Some regional languages (English in Norway) have no number WinForms can look up when the keyboard switches to them. Nothing here needs it.
            if (e.Exception is CultureNotFoundException) return;
            using var dialog = new ThreadExceptionDialog(e.Exception);
            if (dialog.ShowDialog() == DialogResult.Abort) Application.Exit();
        };
        // Opened straight from the zip, Windows runs a temporary copy that disappears, updates included.
        if (Path.GetDirectoryName(Environment.ProcessPath ?? "")!.StartsWith(Path.GetTempPath().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            MessageBox.Show("It looks like you opened osu!catch Live PP from inside the zip.\n\n" +
                "Close it, extract the zip first (right-click it, then Extract All...), and run osucatch-live-pp.exe from the extracted folder. " +
                "Otherwise Windows deletes this copy later, and updates won't stick.",
                "osu!catch Live PP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        var window = new MainWindow(server, settings);
        _ = Task.Run(server.Run);
        Application.Run(window);
        return 0;
    }

    public const string UpdatedArg = "--updated";

    private static bool acquire(Mutex mutex, int timeoutMs)
    {
        try { return mutex.WaitOne(timeoutMs); }
        catch (AbandonedMutexException) { return true; } // the previous copy crashed or was killed; the mutex is ours now
    }

    [DllImport("kernel32.dll")] private static extern bool AttachConsole(int processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string? className, string windowName);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
}
