$ErrorActionPreference = 'Continue'
$ut = Join-Path $PSScriptRoot 'logg\diag.txt'
Add-Type @"
using System; using System.Text; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class Fon {
  public delegate bool EP(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EP f, IntPtr l);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint c);
  [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Ri, B; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  public static List<string> Lista() {
    var ut = new List<string>();
    EnumWindows(delegate (IntPtr h, IntPtr l) {
      if (!IsWindowVisible(h)) return true;
      var t = new StringBuilder(256); GetWindowText(h, t, 256);
      var c = new StringBuilder(256); GetClassName(h, c, 256);
      uint p; GetWindowThreadProcessId(h, out p);
      R r; GetWindowRect(h, out r);
      if (r.Ri - r.L < 50) return true;
      ut.Add(string.Format("{0}|pid {1}|{2}|'{3}'|{4},{5},{6},{7}|owner {8}|hung {9}", h, p, c, t, r.L, r.T, r.Ri, r.B, GetWindow(h, 4), IsHungAppWindow(h)));
      return true;
    }, IntPtr.Zero);
    return ut;
  }
}
"@
$rader = @("Tid: " + (Get-Date))
foreach ($f in [Fon]::Lista()) {
  $pid2 = [int](($f -split '\|')[1] -replace 'pid ', '')
  $pn = try { (Get-Process -Id $pid2 -ErrorAction Stop).ProcessName } catch { '?' }
  $rader += "$pn | $f"
}
$rader += ''
$rader += 'Processer:'
Get-CimInstance Win32_Process | Where-Object { $_.Name -match 'java|jp2|powershell|vakaklick' } | ForEach-Object {
  $rader += "{0} {1} start {2} | {3}" -f $_.ProcessId, $_.Name, $_.CreationDate, $_.CommandLine
}
$rader | Set-Content -Path $ut -Encoding UTF8
