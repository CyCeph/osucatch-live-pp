using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CatchLive.Lazer;

/// <summary>Read-only access to osu!lazer's memory (64-bit).</summary>
internal sealed unsafe class LazerMemory : IDisposable
{
    [DllImport("kernel32")] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32")] private static extern bool ReadProcessMemory(IntPtr process, ulong address, void* buffer, nuint size, out nuint read);
    [DllImport("kernel32")] private static extern nint VirtualQueryEx(IntPtr process, ulong address, out Region region, nint length);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    public struct Region { public ulong Base, AllocationBase; public uint AllocationProtect; public ushort Partition; public ulong Size; public uint State, Protect, Type; }

    private const uint vm_read = 0x10, query = 0x400, committed = 0x1000, private_memory = 0x20000, image = 0x1000000;
    private const uint unreadable = 0x1 | 0x100 | 0x400; // no access, guard page, graphics memory (very slow to read)
    private const int chunk = 1 << 22;

    private readonly Process process;
    private readonly IntPtr handle;

    public LazerMemory(Process process)
    {
        this.process = process;
        handle = OpenProcess(vm_read | query, false, process.Id);
        if (handle == 0) throw new InvalidOperationException("can't read osu!. If you run osu! as administrator, run this app as administrator too.");
    }

    public bool HasExited => process.HasExited;

    public bool Read(ulong address, Span<byte> into)
    {
        fixed (byte* p = into) return ReadProcessMemory(handle, address, p, (nuint)into.Length, out nuint read) && read == (nuint)into.Length;
    }

    public T Get<T>(ulong address) where T : unmanaged
    {
        T value = default;
        return address >= 0x10000 && ReadProcessMemory(handle, address, &value, (nuint)sizeof(T), out nuint read) && read == (nuint)sizeof(T) ? value : default;
    }

    public ulong Ptr(ulong address) => Get<ulong>(address);

    /// <summary>A .NET string: its length, then its characters.</summary>
    public string? String(ulong address)
    {
        int length = Get<int>(address + 8);
        if (address == 0 || length is < 0 or > 1024) return null;
        var chars = new char[length];
        return length == 0 || Read(address + 12, MemoryMarshal.AsBytes(chars.AsSpan())) ? new string(chars) : null;
    }

    public delegate bool Visitor(ulong address, ReadOnlySpan<ulong> words, in Region region);

    /// <summary>Goes through osu!'s own memory in pieces until the visitor returns true. Pieces overlap a little, so a match is never cut in two.</summary>
    public void Search(bool privateOnly, Visitor visit)
    {
        const int overlap = 64;
        var buffer = new byte[chunk];
        ulong address = 0x10000;
        while (VirtualQueryEx(handle, address, out var region, sizeof(Region)) != 0)
        {
            if (region.State == committed && (region.Protect & unreadable) == 0 && region.Type != image && (!privateOnly || region.Type == private_memory))
            {
                for (ulong at = 0; at < region.Size; at += chunk - overlap)
                {
                    int size = (int)Math.Min(chunk, region.Size - at);
                    if (Read(region.Base + at, buffer.AsSpan(0, size)) && visit(region.Base + at, MemoryMarshal.Cast<byte, ulong>(buffer.AsSpan(0, size)), region)) return;
                    if (size < chunk) break;
                }
            }
            ulong next = region.Base + region.Size;
            if (next <= address || next > 0x7FFFFFFF0000) return;
            address = next;
        }
    }

    public void Dispose()
    {
        CloseHandle(handle);
        process.Dispose();
    }
}
