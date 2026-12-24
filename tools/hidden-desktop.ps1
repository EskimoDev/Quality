# Dot-source this to run test games on a Windows desktop of their own. You never see that desktop: the games don't cover your screens, and don't
# get your mouse, your keyboard or the focus.
#   Start-HiddenGame <path to EsportsManager.exe>    starts a copy there and returns its process
#   Stop-HiddenGame <process>                        closes it the normal way, or ends it after 20 seconds
if (-not ('HiddenDesktop' -as [type])) {
    Add-Type @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

public static class HiddenDesktop
{
    private const string Name = "EM26 tests";
    private const uint All = 0x10000000, Close = 0x10;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Startup
    {
        public int Size; public string Reserved, Desktop, Title; public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, Reserved2; public IntPtr Reserved3, In, Out, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Started { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

    private delegate bool EachWindow(IntPtr window, IntPtr unused);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] private static extern bool EnumDesktopWindows(IntPtr desktop, EachWindow each, IntPtr unused);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string exe, string line, IntPtr process, IntPtr thread, bool inherit, uint flags, IntPtr environment, string folder, ref Startup startup, out Started started);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    private static IntPtr _desktop;

    /// <summary>Opens the desktop, or makes it. Windows removes it once nothing uses it any more.</summary>
    private static IntPtr Desktop()
    {
        if (_desktop == IntPtr.Zero) _desktop = CreateDesktopW(Name, IntPtr.Zero, IntPtr.Zero, 0, All, IntPtr.Zero);
        if (_desktop == IntPtr.Zero) throw new Win32Exception();
        return _desktop;
    }

    public static int Start(string exe, string arguments, string folder)
    {
        Desktop();
        var startup = new Startup { Desktop = "WinSta0\\" + Name };
        startup.Size = Marshal.SizeOf(typeof(Startup));
        Started started;
        if (!CreateProcessW(exe, "\"" + exe + "\" " + arguments, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, folder, ref startup, out started)) throw new Win32Exception();
        CloseHandle(started.Thread);
        CloseHandle(started.Process);
        return started.ProcessId;
    }

    /// <summary>Asks a game to close, as its X would. A window can only be reached from a thread on the same desktop.</summary>
    public static bool Ask(int process)
    {
        var asked = false;
        var thread = new Thread(() =>
        {
            var desktop = Desktop();
            if (!SetThreadDesktop(desktop)) return;
            EnumDesktopWindows(desktop, (window, unused) =>
            {
                int owner;
                GetWindowThreadProcessId(window, out owner);
                if (owner == process && IsWindowVisible(window)) asked |= PostMessageW(window, Close, IntPtr.Zero, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
        });
        thread.Start();
        thread.Join();
        return asked;
    }
}
'@
}

function Start-HiddenGame([Parameter(Mandatory)][string]$Exe) {
    $folder = Split-Path $Exe
    Get-Process -Id ([HiddenDesktop]::Start($Exe, "-logFile `"$folder\test-player.log`"", $folder))
}

function Stop-HiddenGame([Parameter(Mandatory, ValueFromPipeline)]$Process) {
    process {
        if ($Process.HasExited) { return }
        # One started by hand is on the normal desktop.
        if (-not [HiddenDesktop]::Ask($Process.Id)) { [void]$Process.CloseMainWindow() }
        if (-not $Process.WaitForExit(20000)) { $Process.Kill(); $Process.WaitForExit() }
    }
}
