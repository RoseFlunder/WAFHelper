using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace WafHelper.Core.Live;

/// <summary>Read-only access to another process' memory (Windows). Opens the process with query + read rights only.</summary>
[SupportedOSPlatform("windows")]
public sealed partial class ProcessMemory : IDisposable
{
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmRead = 0x0010;
    private const uint MemCommit = 0x1000;
    private const uint MemPrivate = 0x20000;
    private const uint PageReadWrite = 0x04;
    private const uint PageGuard = 0x100;

    private readonly nint _handle;

    public int ProcessId { get; }
    public DateTime StartTime { get; }

    private ProcessMemory(nint handle, Process p)
    {
        _handle = handle;
        ProcessId = p.Id;
        StartTime = p.StartTime;
    }

    public static ProcessMemory? Open(string processName)
    {
        foreach (var p in Process.GetProcessesByName(processName))
        {
            var h = OpenProcess(ProcessQueryInformation | ProcessVmRead, false, (uint)p.Id);
            if (h != 0) return new ProcessMemory(h, p);
        }
        return null;
    }

    public bool HasExited
    {
        get
        {
            try { return Process.GetProcessById(ProcessId).HasExited; }
            catch (ArgumentException) { return true; }
        }
    }

    /// <summary>Committed, private, read/write regions — where the game's heap objects live.</summary>
    public IEnumerable<(ulong Base, ulong Size)> HeapRegions()
    {
        ulong address = 0;
        while (VirtualQueryEx(_handle, (nint)address, out var mbi, (nuint)Marshal.SizeOf<MemoryBasicInformation>()) != 0)
        {
            var size = (ulong)mbi.RegionSize;
            if (mbi.State == MemCommit && mbi.Type == MemPrivate && (mbi.Protect & 0xFF) == PageReadWrite && (mbi.Protect & PageGuard) == 0)
                yield return ((ulong)mbi.BaseAddress, size);
            var next = (ulong)mbi.BaseAddress + size;
            if (next <= address) break;
            address = next;
        }
    }

    /// <summary>All committed read/write regions, including the game module's own data (<c>Image</c>).</summary>
    public IEnumerable<(ulong Base, ulong Size, bool IsImage)> WritableRegions()
    {
        const uint memImage = 0x1000000;
        ulong address = 0;
        while (VirtualQueryEx(_handle, (nint)address, out var mbi, (nuint)Marshal.SizeOf<MemoryBasicInformation>()) != 0)
        {
            var size = (ulong)mbi.RegionSize;
            var protect = mbi.Protect & 0xFF;
            if (mbi.State == MemCommit && (mbi.Protect & PageGuard) == 0 && protect is PageReadWrite or 0x08 /* WRITECOPY */)
                yield return ((ulong)mbi.BaseAddress, size, mbi.Type == memImage);
            var next = (ulong)mbi.BaseAddress + size;
            if (next <= address) break;
            address = next;
        }
    }

    /// <summary>Base address and size of the game's main module (the game's exe), for module-relative addresses.</summary>
    public (ulong Base, ulong Size)? MainModule()
    {
        try
        {
            var m = Process.GetProcessById(ProcessId).MainModule;
            return m is null ? null : ((ulong)m.BaseAddress, (ulong)m.ModuleMemorySize);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Reads into <paramref name="buffer"/>; returns the number of bytes read (0 on failure).</summary>
    public int Read(ulong address, Span<byte> buffer)
    {
        unsafe
        {
            fixed (byte* b = buffer)
            {
                return ReadProcessMemory(_handle, (nint)address, b, (nuint)buffer.Length, out var read) ? (int)read : 0;
            }
        }
    }

    public void Dispose() => CloseHandle(_handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public nint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nuint VirtualQueryEx(nint process, nint address, out MemoryBasicInformation info, nuint length);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool ReadProcessMemory(nint process, nint address, byte* buffer, nuint size, out nuint read);
}
