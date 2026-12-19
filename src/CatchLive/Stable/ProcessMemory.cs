using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace CatchLive.Stable;

/// <summary>Read-only access to another process's memory (32-bit pointers, as osu!stable is a 32-bit process).</summary>
public sealed class ProcessMemory : IDisposable
{
    private const uint PROCESS_VM_READ = 0x0010, PROCESS_QUERY_INFORMATION = 0x0400;
    private const uint MEM_COMMIT = 0x1000, PAGE_GUARD = 0x100, PAGE_NOACCESS = 0x01;
    private const uint PAGE_WRITECOMBINE = 0x400; // graphics memory: no code in it, and reading it takes over 10 seconds

    private readonly IntPtr handle;
    public Process Process { get; }

    public ProcessMemory(Process process)
    {
        Process = process;
        handle = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, process.Id);
        if (handle == IntPtr.Zero) throw new InvalidOperationException($"can't open process {process.Id}");
    }

    public bool HasExited => Process.HasExited;

    public byte[]? Read(long address, int size)
    {
        if (address <= 0 || size <= 0) return null;
        var buffer = new byte[size];
        return ReadProcessMemory(handle, (IntPtr)address, buffer, size, out var read) && read == size ? buffer : null;
    }

    public int? Int(long address) => Read(address, 4) is { } b ? BitConverter.ToInt32(b) : null;
    public uint Ptr(long address) => Read(address, 4) is { } b ? BitConverter.ToUInt32(b) : 0;
    public ushort? UShort(long address) => Read(address, 2) is { } b ? BitConverter.ToUInt16(b) : null;
    public float? Float(long address) => Read(address, 4) is { } b ? BitConverter.ToSingle(b) : null;
    public double? Double(long address) => Read(address, 8) is { } b ? BitConverter.ToDouble(b) : null;

    /// <summary>A .NET string the field at <paramref name="address"/> points to: length at +4, UTF-16 chars from +8.</summary>
    public string? String(long address)
    {
        uint obj = Ptr(address);
        if (obj == 0) return null;
        int? length = Int(obj + 4);
        if (length is not (>= 0 and <= 4096)) return null;
        return length == 0 ? "" : Read(obj + 8, length.Value * 2) is { } b ? Encoding.Unicode.GetString(b) : null;
    }

    /// <summary>
    /// Finds a byte pattern ("8B 45 ?? 89") in the process's committed memory and returns its address.
    /// osu!stable's code is JIT-compiled at runtime, so this is how fixed spots in it are found.
    /// </summary>
    public long Scan(string pattern)
    {
        var parts = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var bytes = parts.Select(p => p == "??" ? (byte)0 : Convert.ToByte(p, 16)).ToArray();
        var mask = parts.Select(p => p != "??").ToArray();

        long address = 0;
        while (address < 0x7FFF0000 && VirtualQueryEx(handle, (IntPtr)address, out var info, (uint)Marshal.SizeOf<MEMORY_BASIC_INFORMATION>()) != 0)
        {
            long size = (long)info.RegionSize;
            if (info.State == MEM_COMMIT && (info.Protect & (PAGE_GUARD | PAGE_NOACCESS | PAGE_WRITECOMBINE)) == 0 && size < 256 * 1024 * 1024)
            {
                var region = Read((long)info.BaseAddress, (int)size);
                if (region != null)
                {
                    int at = find(region, bytes, mask);
                    if (at >= 0) return (long)info.BaseAddress + at;
                }
            }
            address = (long)info.BaseAddress + size;
        }
        return 0;
    }

    private static int find(byte[] haystack, byte[] needle, bool[] mask)
    {
        // Jump from one match of the bytes before the first ?? to the next, much faster than byte by byte.
        int known = Array.IndexOf(mask, false);
        var start = needle.AsSpan(0, known < 0 ? needle.Length : known);
        for (int i = 0; i <= haystack.Length - needle.Length; i++)
        {
            int next = haystack.AsSpan(i).IndexOf(start);
            if (next < 0 || (i += next) > haystack.Length - needle.Length) return -1;
            int j = start.Length;
            while (j < needle.Length && (!mask[j] || haystack[i + j] == needle[j])) j++;
            if (j == needle.Length) return i;
        }
        return -1;
    }

    public void Dispose() => CloseHandle(handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORY_BASIC_INFORMATION
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public IntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, int size, out int read);
    [DllImport("kernel32.dll")] private static extern int VirtualQueryEx(IntPtr process, IntPtr address, out MEMORY_BASIC_INFORMATION info, uint length);
}
