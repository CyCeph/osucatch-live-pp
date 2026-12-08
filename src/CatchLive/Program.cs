using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CatchLive;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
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

        Updater.CleanUp();
        var settings = Settings.Load();
        var server = new Server(settings);
        Application.EnableVisualStyles();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.SetCompatibleTextRenderingDefault(false);
        var window = new MainWindow(server, settings);
        _ = Task.Run(server.Run);
        Application.Run(window);
        return 0;
    }

    [DllImport("kernel32.dll")] private static extern bool AttachConsole(int processId);
}
