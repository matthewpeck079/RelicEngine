# Runs a program on a private Windows desktop that is never shown, so it and every window it opens (REAPER,
# plugin GUIs, dialogs) stay invisible. Waits until -Done exists (or the program exits, or -Timeout seconds pass),
# then ends the program and everything it started. Exit code: 0 done, 1 timed out, 2 could not start.
# Arguments come as one JSON array (-ArgsJson '["a","b c"]'): "pwsh -File" can't pass a list any other way.
param([Parameter(Mandatory)][string]$Exe, [string]$ArgsJson = "[]", [string]$Done = "", [int]$Timeout = 120)
$ArgList = @(ConvertFrom-Json $ArgsJson)
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class HiddenDesk {
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct SI { public int cb; public string r, desk, title; public int x,y,w,h,cx,cy,fill,flags; public short show, r2; public IntPtr r3, i, o, e; }
  [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr hp, ht; public int pid, tid; }
  [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr CreateDesktop(string n, IntPtr d, IntPtr m, int f, uint a, IntPtr s);
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool CreateProcess(string app, string cmd, IntPtr pa, IntPtr ta, bool inh, uint fl, IntPtr env, string dir, ref SI si, out PI pi);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr OpenDesktop(string n, int f, bool inh, uint a);
  [DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr d, EnumProc p, IntPtr l);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c);
  /// <summary>Titles of the visible windows on the hidden desktop, with the text of their child controls (dialog messages).</summary>
  public static string Windows() {
    var d = OpenDesktop("RelicHidden", 0, false, 0x10000000); var sb = new System.Text.StringBuilder();
    if (d == IntPtr.Zero) return "";
    EnumDesktopWindows(d, (h, l) => { if (!IsWindowVisible(h)) return true;
      var t = new System.Text.StringBuilder(300); GetWindowText(h, t, 300); var c = new System.Text.StringBuilder(100); GetClassName(h, c, 100);
      sb.Append("[" + c + "] " + t);
      for (var ch = GetWindow(h, 5); ch != IntPtr.Zero; ch = GetWindow(ch, 2)) { var s = new System.Text.StringBuilder(400); GetWindowText(ch, s, 400); if (s.Length > 0) sb.Append(" | " + s); }
      sb.Append("\n"); return true; }, IntPtr.Zero);
    return sb.ToString();
  }
  public static int Start(string exe, string cmd, string dir) {
    if (CreateDesktop("RelicHidden", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero) == IntPtr.Zero) return -Marshal.GetLastWin32Error();
    var si = new SI(); si.cb = Marshal.SizeOf(si); si.desk = "RelicHidden"; PI pi;
    if (!CreateProcess(exe, cmd, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, dir, ref si, out pi)) return -Marshal.GetLastWin32Error();
    CloseHandle(pi.hp); CloseHandle(pi.ht); return pi.pid;
  }
}
"@
$quoted = ($ArgList | ForEach-Object { if ($_ -match '[\s"]') { '"' + ($_ -replace '"', '\"') + '"' } else { $_ } }) -join " "
$procId = [HiddenDesk]::Start($Exe, "`"$Exe`" $quoted", (Split-Path $Exe))
if ($procId -le 0) { Write-Error "could not start $Exe (Windows error $(-$procId))"; exit 2 }
$sw = [Diagnostics.Stopwatch]::StartNew()
$code = 1
while ($sw.Elapsed.TotalSeconds -lt $Timeout) {
    Start-Sleep -Milliseconds 200
    if ($Done -and (Test-Path $Done)) { $code = 0; break }
    if (-not (Get-Process -Id $procId -ErrorAction SilentlyContinue)) { $code = $(if ($Done) { [int](-not (Test-Path $Done)) } else { 0 }); break }
}
if ($code -ne 0) { $w = [HiddenDesk]::Windows(); if ($w) { [Console]::Error.WriteLine("windows open when it stopped:`n$w") } }
taskkill /PID $procId /T /F 2>&1 | Out-Null
exit $code
