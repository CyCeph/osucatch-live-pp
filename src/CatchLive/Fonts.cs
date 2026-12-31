using System.Runtime.InteropServices;

namespace CatchLive;

/// <summary>The fonts installed on this PC. .NET's own list leaves out OpenType (.otf) fonts, so this asks Windows.</summary>
internal static class Fonts
{
    public static string[] Installed()
    {
        var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        nint dc = GetDC(0);
        var search = new LogFont { Script = 1, FaceName = "" }; // every character set
        // Type 1 is the old bitmap fonts, which browsers can't show; "@" names are sideways versions.
        EnumFontFamiliesExW(dc, ref search, (ref LogFont font, nint _, uint type, nint _) =>
        {
            if (type != 1 && font.FaceName is [not '@', ..]) names.Add(font.FaceName);
            return 1;
        }, 0, 0);
        ReleaseDC(0, dc);
        return [.. names];
    }

    /// <summary>The overlays' font, for drawing in the app. They get Exo from the web, so it's rarely installed here.</summary>
    public static string Overlay(Settings s)
    {
        string font = s.Font != "" ? s.Font : s.Theme == "track" ? "Exo" : "Segoe UI";
        using var found = new Font(font, 9);
        return found.Name == font ? font : "Segoe UI";
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct LogFont
    {
        public int Height, Width, Escapement, Orientation, Weight;
        public byte Italic, Underline, StrikeOut, Script, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FaceName;
    }

    private delegate int FontFound(ref LogFont font, nint metrics, uint type, nint parameter);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern int EnumFontFamiliesExW(nint dc, ref LogFont search, FontFound found, nint parameter, uint flags);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
}
