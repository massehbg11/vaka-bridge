// vaka.cs - styr Axema Vaka PC-klient via Java Access Bridge.
// Kompileras av brygga.ps1 med Add-Type (C# 5). DLLSOKVAG byts mot sökvägen till WindowsAccessBridge-64.dll.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public class VakaFel : Exception {
    public bool Permanent;
    public VakaFel(string m, bool permanent) : base(m) { Permanent = permanent; }
}

/* ------------------------------------------------------------------ Access Bridge */

public static class Jab {
    const string DLL = @"DLLSOKVAG";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct ContextInfo {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 1024)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 1024)] public string description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string role;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string role_en_US;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string states;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string states_en_US;
        public int indexInParent, childrenCount, x, y, width, height;
        public int accessibleComponent, accessibleAction, accessibleSelection, accessibleText, accessibleInterfaces;
    }
    [StructLayout(LayoutKind.Sequential)] public struct TextInfo { public int charCount, caretIndex, indexAtPoint; }
    [StructLayout(LayoutKind.Sequential)] public struct TableInfo { public long caption; public long summary; public int rowCount; public int columnCount; public long accessibleContext; public long accessibleTable; }
    [StructLayout(LayoutKind.Sequential)] public struct CellInfo { public long accessibleContext; public int index; public int row; public int column; public int rowExtent; public int columnExtent; public byte isSelected; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public int ptX; public int ptY; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern void Windows_run();
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern int isJavaWindow(IntPtr hwnd);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern int getAccessibleContextFromHWND(IntPtr hwnd, out int vmID, out long ac);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern int getAccessibleContextInfo(int vmID, long ac, out ContextInfo info);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern long getAccessibleChildFromContext(int vmID, long ac, int index);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern void releaseJavaObject(int vmID, long obj);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern int getAccessibleTextInfo(int vmID, long ac, out TextInfo info, int x, int y);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int getAccessibleTextRange(int vmID, long ac, int start, int end, [Out] StringBuilder text, short len);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern int getAccessibleActions(int vmID, long ac, IntPtr actions);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern int doAccessibleActions(int vmID, long ac, IntPtr actionsToDo, out int failure);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int setTextContents(int vmID, long ac, string text);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern int requestFocus(int vmID, long ac);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern void addAccessibleSelectionFromContext(int vmID, long ac, int i);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern void clearAccessibleSelectionFromContext(int vmID, long ac);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern void selectAllAccessibleSelectionFromContext(int vmID, long ac);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern int getAccessibleTableInfo(int vmID, long ac, out TableInfo info);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)] public static extern int getAccessibleTableCellInfo(int vmID, long table, int row, int column, out CellInfo info);

    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
    /** Java räknar i fysiska pixlar; den här tråden måste göra likadant (PowerShell kan vara DPI-omedveten). */
    public static void FysiskaPixlar() {
        try { if (SetThreadDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero) SetThreadDpiAwarenessContext(new IntPtr(-2)); } catch { }
    }
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr efter, int x, int y, int b, int hh, uint f);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool f);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);

    /** Lägger fönstret överst och gör det aktivt. */
    public static bool Framfor(IntPtr h) {
        FysiskaPixlar();
        if (IsIconic(h)) ShowWindow(h, 9);
        for (int i = 0; i < 3; i++) {
            IntPtr fg = GetForegroundWindow();
            if (fg == h) return true;
            uint mig = GetCurrentThreadId();
            uint dess = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, IntPtr.Zero);
            bool kopplad = dess != 0 && dess != mig && AttachThreadInput(mig, dess, true);
            try { BringWindowToTop(h); SetForegroundWindow(h); }
            finally { if (kopplad) AttachThreadInput(mig, dess, false); }
            Pumpa(250);
        }
        return GetForegroundWindow() == h;
    }

    /** Ett riktigt musklick på skärmpunkten, endast om punkten ligger i fönstret h. */
    public static bool RiktigtKlick(IntPtr h, int x, int y) { return RiktigtKlick(h, x, y, 1); }

    public static bool RiktigtKlick(IntPtr h, int x, int y, int antal) {
        FysiskaPixlar();
        POINT p = new POINT(); p.X = x; p.Y = y;
        // Windows låter inte alltid en bakgrundsprocess ta förgrunden (t.ex. när någon arbetar i ett annat
        // program). Då läggs Vaka tillfälligt "alltid överst" under klicket. Ligger ändå något i vägen
        // (ett annat alltid-överst-fönster) väntar vi en stund i stället för att ge upp direkt.
        bool overst = false;
        try {
            Stopwatch sw = Stopwatch.StartNew();
            while (true) {
                IntPtr under = GetAncestor(WindowFromPoint(p), 2);
                if (under == h) break;
                if (!overst) {
                    SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);   // HWND_TOPMOST, NOSIZE|NOMOVE|SHOWWINDOW
                    overst = true; Pumpa(250); continue;
                }
                if (sw.ElapsedMilliseconds > 60000) {
                    StringBuilder t = new StringBuilder(200); GetWindowText(under, t, 200);
                    if (Vaka.Logg != null) Vaka.Logg("  punkt " + x + "," + y + " täcks av '" + t + "' (förgrund: " + (GetForegroundWindow() == h ? "Vaka" : "annat") + ")");
                    return false;
                }
                Pumpa(1000);
                SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);
            }
            POINT forr; GetCursorPos(out forr);
            SetCursorPos(x, y); Pumpa(60);
            for (int i = 0; i < antal; i++) {
                mouse_event(0x0002, 0, 0, 0, IntPtr.Zero); Thread.Sleep(60);
                mouse_event(0x0004, 0, 0, 0, IntPtr.Zero); Thread.Sleep(90);
            }
            Pumpa(150);
            SetCursorPos(forr.X, forr.Y);
            return true;
        } finally {
            if (overst) SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);  // HWND_NOTOPMOST, NOACTIVATE
        }
    }

    static bool startad = false;

    public static void Pumpa(int ms) {
        Stopwatch sw = Stopwatch.StartNew();
        do {
            MSG m;
            while (PeekMessage(out m, IntPtr.Zero, 0, 0, 1)) { TranslateMessage(ref m); DispatchMessage(ref m); }
            if (ms > 0) Thread.Sleep(20);
        } while (sw.ElapsedMilliseconds < ms);
    }

    public static void Starta() {
        if (startad) return;
        SetProcessDPIAware();
        FysiskaPixlar();
        Windows_run();
        Pumpa(2000);
        startad = true;
    }
}

/* ------------------------------------------------------------------ element och ögonblicksbild */

public class El {
    public int Vm; public long Ac;
    public string Roll = "", Namn = "", Tillstand = "", Text = "";
    public int X, Y, B, H, Barn, Index, Djup;
    public bool HarText, HarAtgard, HarVal;
    public string Sokvag = "";   // barnindex från fönstrets rot, t.ex. "0/1/3"
    public El Foralder;
    public List<El> Barnlista = new List<El>();
    public IntPtr Hwnd; public string Fonster = "";

    public bool Har(string s) {
        foreach (string t in Tillstand.Split(',')) { if (t.Trim() == s) return true; }
        return false;
    }
    public bool Visas { get { return Har("showing") && B > 0 && H > 0; } }
    public string Etikett { get { return Vaka.Norm(Namn.Length > 0 ? Namn : Text); } }
    public int MittY { get { return Y + H / 2; } }
    public override string ToString() { return "[" + Roll + "] \"" + Etikett + "\" (" + X + "," + Y + ")"; }
}

public class Bild : IDisposable {
    public List<El> Fonsterlista = new List<El>();
    List<El> alla = new List<El>();

    public static Bild Las() { return Las(null); }

    public static Bild Las(Func<string, bool> filter) {
        Bild b = new Bild();
        Stopwatch tid = Stopwatch.StartNew();
        List<IntPtr> hwnds = new List<IntPtr>();
        Jab.EnumWindows(delegate (IntPtr h, IntPtr l) {
            try { if (Jab.IsWindowVisible(h) && Jab.isJavaWindow(h) != 0) hwnds.Add(h); } catch { }
            return true;
        }, IntPtr.Zero);
        foreach (IntPtr h in hwnds) {
            int vm; long ac;
            if (filter != null) {
                StringBuilder ft = new StringBuilder(512); Jab.GetWindowText(h, ft, 512);
                if (!filter(ft.ToString())) continue;
            }
            if (Jab.getAccessibleContextFromHWND(h, out vm, out ac) == 0 || ac == 0) continue;
            StringBuilder sb = new StringBuilder(512); Jab.GetWindowText(h, sb, 512);
            string titel = sb.ToString();
            if (filter != null && !filter(titel)) { Jab.releaseJavaObject(vm, ac); continue; }
            El rot = b.Lasa(vm, ac, null, 0, h, titel, "");
            if (rot != null) b.Fonsterlista.Add(rot); else Jab.releaseJavaObject(vm, ac);
        }
        if (tid.ElapsedMilliseconds > 4000) Vaka.Logg("  (långsam avläsning: " + b.alla.Count + " element på " + tid.ElapsedMilliseconds + " ms)");
        return b;
    }

    El Lasa(int vm, long ac, El foralder, int djup, IntPtr hwnd, string titel, string vag) {
        if (alla.Count > 8000 || djup > 45) return null;
        Jab.ContextInfo ci;
        if (Jab.getAccessibleContextInfo(vm, ac, out ci) == 0) return null;
        El e = new El();
        e.Vm = vm; e.Ac = ac; e.Foralder = foralder; e.Djup = djup; e.Hwnd = hwnd; e.Fonster = titel; e.Sokvag = vag;
        e.Roll = ci.role_en_US ?? ""; e.Namn = ci.name ?? ""; e.Tillstand = ci.states_en_US ?? "";
        e.X = ci.x; e.Y = ci.y; e.B = ci.width; e.H = ci.height; e.Barn = ci.childrenCount; e.Index = ci.indexInParent;
        e.HarText = ci.accessibleText != 0; e.HarAtgard = ci.accessibleAction != 0; e.HarVal = ci.accessibleSelection != 0;
        alla.Add(e);
        bool losen = e.Roll.ToLower().Contains("password");
        if (e.HarText && !losen && (e.Roll == "text" || (e.Roll == "label" && e.Namn.Length == 0))) e.Text = LasText(vm, ac);
        // gå inte in i dolda delar eller tabeller (tabellceller läses via tabellgränssnittet)
        if (djup > 0 && !e.Har("showing")) return e;
        if (e.Roll == "table") return e;
        int antal = Math.Min(e.Barn, 400);
        for (int i = 0; i < antal; i++) {
            long b = Jab.getAccessibleChildFromContext(vm, ac, i);
            if (b == 0) continue;
            El be = Lasa(vm, b, e, djup + 1, hwnd, titel, vag.Length == 0 ? i.ToString() : vag + "/" + i);
            if (be != null) e.Barnlista.Add(be); else Jab.releaseJavaObject(vm, b);
        }
        return e;
    }

    static string LasText(int vm, long ac) {
        try {
            Jab.TextInfo ti;
            if (Jab.getAccessibleTextInfo(vm, ac, out ti, 0, 0) == 0 || ti.charCount <= 0) return "";
            int slut = Math.Min(ti.charCount, 1000) - 1;
            StringBuilder sb = new StringBuilder(1025);
            if (Jab.getAccessibleTextRange(vm, ac, 0, slut, sb, 1024) == 0) return "";
            return sb.ToString();
        } catch { return ""; }
    }

    public void Dispose() {
        foreach (El e in alla) { try { Jab.releaseJavaObject(e.Vm, e.Ac); } catch { } }
        alla.Clear(); Fonsterlista.Clear();
    }

    /* ---------------- sökning */

    public El Fonster(Func<string, bool> titel) {
        foreach (El f in Fonsterlista) if (titel(f.Fonster)) return f;
        return null;
    }
    public List<El> AllaFonster(Func<string, bool> titel) {
        List<El> r = new List<El>();
        foreach (El f in Fonsterlista) if (titel(f.Fonster)) r.Add(f);
        return r;
    }
    public static List<El> Under(El rot) {
        List<El> r = new List<El>();
        if (rot == null) return r;
        Stack<El> s = new Stack<El>(); s.Push(rot);
        while (s.Count > 0) { El e = s.Pop(); r.Add(e); for (int i = e.Barnlista.Count - 1; i >= 0; i--) s.Push(e.Barnlista[i]); }
        return r;
    }
    public static El Hitta(El rot, Func<El, bool> villkor) {
        foreach (El e in Under(rot)) if (villkor(e)) return e;
        return null;
    }
    public static List<El> HittaAlla(El rot, Func<El, bool> villkor) {
        List<El> r = new List<El>();
        foreach (El e in Under(rot)) if (villkor(e)) r.Add(e);
        return r;
    }
    public static El Knapp(El rot, string namn) {
        string n = Vaka.Norm(namn);
        El basta = null;
        foreach (El e in Under(rot)) {
            if ((e.Roll == "push button" || e.Roll == "toggle button" || e.Roll == "check box") && e.Visas && Vaka.Norm(e.Namn) == n) {
                if (basta == null) basta = e;
            }
        }
        return basta;
    }
    public static bool InnehallerText(El rot, string del) {
        string d = del.ToLower();
        foreach (El e in Under(rot)) {
            if ((e.Namn + " " + e.Text).ToLower().Contains(d)) return true;
        }
        return false;
    }
    /** Redigerbart fält till höger om en etikett på samma rad. */
    public static El FaltVid(El rot, string etikett) {
        string et = Vaka.Norm(etikett).TrimEnd(':');
        El lab = null;
        foreach (El e in Under(rot)) {
            if (e.Roll == "label" && e.Visas && Vaka.Norm(e.Etikett).TrimEnd(':') == et) { lab = e; break; }
        }
        if (lab == null) return null;
        El basta = null; int bastaDx = int.MaxValue;
        foreach (El e in Under(rot)) {
            if ((e.Roll == "text" || e.Roll == "password text") && e.Visas && e.X > lab.X && Math.Abs(e.MittY - lab.MittY) <= 16) {
                int dx = e.X - lab.X;
                if (dx < bastaDx) { bastaDx = dx; basta = e; }
            }
        }
        return basta;
    }
}

/* ------------------------------------------------------------------ åtgärder */

public static class Vaka {
    public static Action<string> Logg = delegate (string s) { };

    public static string Norm(string s) {
        if (s == null) return "";
        s = s.Replace('…', '.').Replace("...", ".").Replace(' ', ' ');
        StringBuilder sb = new StringBuilder(); bool mell = false;
        foreach (char c in s.Trim()) {
            if (char.IsWhiteSpace(c)) { if (!mell) sb.Append(' '); mell = true; } else { sb.Append(c); mell = false; }
        }
        return sb.ToString();
    }

    /** Sökväg till vakaklick.exe (sätts av brygga.ps1). Saknas den klickar bryggan själv. */
    public static string KlickExe = null;

    /** Utför klick-åtgärden direkt (används av hjälpprogrammet, och som reserv). */
    public static bool KlickaDirekt(int vm, long ac) {
        string atgard = null;
        IntPtr buf = Marshal.AllocHGlobal(4 + 256 * 512 + 16);
        try {
            if (Jab.getAccessibleActions(vm, ac, buf) != 0) {
                int antal = Marshal.ReadInt32(buf);
                List<string> namn = new List<string>();
                for (int i = 0; i < Math.Min(antal, 256); i++) namn.Add(Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4 + i * 512)));
                foreach (string n in namn) { string l = n.ToLower(); if (l.Contains("klick") || l.Contains("click")) { atgard = n; break; } }
                if (atgard == null && namn.Count > 0) atgard = namn[0];
            }
        } finally { Marshal.FreeHGlobal(buf); }
        if (atgard == null) return false;
        IntPtr gor = Marshal.AllocHGlobal(4 + 32 * 512 + 16);
        try {
            for (int i = 0; i < 4 + 32 * 512; i++) Marshal.WriteByte(gor, i, 0);
            Marshal.WriteInt32(gor, 1);
            byte[] tecken = Encoding.Unicode.GetBytes(atgard);
            Marshal.Copy(tecken, 0, new IntPtr(gor.ToInt64() + 4), Math.Min(tecken.Length, 510));
            int fel;
            return Jab.doAccessibleActions(vm, ac, gor, out fel) != 0;
        } finally { Marshal.FreeHGlobal(gor); }
    }

    /**
     * Klickar på ett element.
     * Vanliga klick görs via Access Bridge. Klick som öppnar en modal dialog (Import, Välj fil,
     * Öppna, Nästa, Ta bort) görs som ett musklick som skickas direkt till fönstret: ett sådant
     * klick via Access Bridge blockerar Access Bridge tills dialogen stängs.
     */
    public static bool Klicka(El e) { return Klicka(e, false); }

    public static bool Klicka(El e, bool oppnarDialog) {
        if (e == null) throw new VakaFel("Hittade inte knappen/elementet att klicka på.", false);
        if (oppnarDialog) {
            if (e.B <= 0 || e.H <= 0 || e.Hwnd == IntPtr.Zero) throw new VakaFel("Kan inte musklicka på " + e + " (saknar position).", false);
            if (e.Roll == "push button" && !e.Har("enabled")) throw new VakaFel("Knappen " + e + " är inte aktiv.", false);
            int sx = e.X + e.B / 2, sy = e.Y + e.H / 2;
            bool klar = false;
            for (int forsok = 0; forsok < 3 && !klar; forsok++) {
                Jab.Framfor(e.Hwnd);
                Jab.Pumpa(200);
                klar = Jab.RiktigtKlick(e.Hwnd, sx, sy);
                if (!klar) Jab.Pumpa(700);
            }
            if (!klar) throw new VakaFel("Kunde inte lägga Vaka överst för att klicka på " + e + " (ett annat fönster ligger i vägen).", false);
            Logg("  musklick " + e);
            return true;
        }
        bool ok = KlickaDirekt(e.Vm, e.Ac);
        Logg("  klick " + e + (ok ? "" : " (MISSLYCKADES)"));
        return ok;
    }

    public static void SattText(El e, string text, bool hemlig) {
        if (e == null) throw new VakaFel("Hittade inte textfältet.", false);
        Jab.requestFocus(e.Vm, e.Ac);
        if (Jab.setTextContents(e.Vm, e.Ac, text) == 0) throw new VakaFel("Kunde inte skriva i fältet " + e + ".", false);
        Logg("  text " + e + " = " + (hemlig ? "***" : "\"" + text + "\""));
    }

    public static void MarkeraAlla(El e) { Jab.selectAllAccessibleSelectionFromContext(e.Vm, e.Ac); }

    /** Läser en tabellcell: [namn, tillstånd]. null om det inte går. */
    public static string[] Cell(El tabell, int rad, int kol) {
        Jab.TableInfo ti;
        if (Jab.getAccessibleTableInfo(tabell.Vm, tabell.Ac, out ti) == 0) return null;
        try {
            if (rad >= ti.rowCount || kol >= ti.columnCount) return null;
            Jab.CellInfo ci;
            if (Jab.getAccessibleTableCellInfo(tabell.Vm, ti.accessibleTable, rad, kol, out ci) == 0 || ci.accessibleContext == 0) return null;
            try {
                Jab.ContextInfo c;
                if (Jab.getAccessibleContextInfo(tabell.Vm, ci.accessibleContext, out c) == 0) return null;
                return new string[] { c.name ?? "", c.states_en_US ?? "" };
            } finally { Jab.releaseJavaObject(tabell.Vm, ci.accessibleContext); }
        } finally {
            if (ti.accessibleTable != 0) Jab.releaseJavaObject(tabell.Vm, ti.accessibleTable);
            if (ti.accessibleContext != 0 && ti.accessibleContext != tabell.Ac) Jab.releaseJavaObject(tabell.Vm, ti.accessibleContext);
            if (ti.caption != 0) Jab.releaseJavaObject(tabell.Vm, ti.caption);
            if (ti.summary != 0) Jab.releaseJavaObject(tabell.Vm, ti.summary);
        }
    }

    public static int[] Storlek(El tabell) {
        Jab.TableInfo ti;
        if (Jab.getAccessibleTableInfo(tabell.Vm, tabell.Ac, out ti) == 0) return null;
        int[] r = new int[] { ti.rowCount, ti.columnCount };
        if (ti.accessibleTable != 0) Jab.releaseJavaObject(tabell.Vm, ti.accessibleTable);
        if (ti.accessibleContext != 0 && ti.accessibleContext != tabell.Ac) Jab.releaseJavaObject(tabell.Vm, ti.accessibleContext);
        if (ti.caption != 0) Jab.releaseJavaObject(tabell.Vm, ti.caption);
        if (ti.summary != 0) Jab.releaseJavaObject(tabell.Vm, ti.summary);
        return r;
    }

    /** Kör f på en ny ögonblicksbild och släpper den efteråt. */
    public static T Med<T>(Func<Bild, T> f) {
        using (Bild b = Bild.Las()) { return f(b); }
    }
    public static T Med<T>(Func<string, bool> filter, Func<Bild, T> f) {
        using (Bild b = Bild.Las(filter)) { return f(b); }
    }

    /** Väntar tills villkoret ger något annat än null. */
    public static T Vanta<T>(Func<Bild, T> f, int ms) where T : class { return Vanta(null, f, ms); }

    public static T Vanta<T>(Func<string, bool> filter, Func<Bild, T> f, int ms) where T : class {
        Stopwatch sw = Stopwatch.StartNew();
        while (true) {
            T r = Med(filter, f);
            if (r != null) return r;
            if (sw.ElapsedMilliseconds > ms) return null;
            Jab.Pumpa(400);
        }
    }
}

/* ------------------------------------------------------------------ Vaka-flöden */

public class VakaRobot {
    public string StartSokvag, Anvandare, Losenord, JavawsSokvag;
    public string VakaVard = "192.168.0.201";
    public Action<string> Logg;
    static readonly string[] DialogTitlar = { "Guide för import av persondata", "Öppna", "Vaka", "Exportera - Spara som" };

    public VakaRobot(string start, string anv, string los, Action<string> logg) {
        StartSokvag = start; Anvandare = anv; Losenord = los; Logg = logg ?? delegate (string s) { };
        Vaka.Logg = Logg;
    }

    static bool ArHuvud(string t) { return t.StartsWith("Vaka v"); }
    static bool ArDialog(string t) { foreach (string d in DialogTitlar) if (t == d) return true; return false; }
    static bool EjHuvud(string t) { return !ArHuvud(t); }
    static bool ArGuide(string t) { return t == "Guide för import av persondata"; }
    static bool ArOppna(string t) { return t == "Öppna"; }

    /* ---------------- läge och inloggning */

    public string Lage() {
        return Vaka.Med(ArHuvud, delegate (Bild b) {
            El h = b.Fonster(ArHuvud);
            if (h == null) return "saknas";
            El p = Bild.Hitta(h, e => e.Roll == "toggle button" && Vaka.Norm(e.Namn) == "Personer" && e.Visas);
            if (p != null) return "inloggad";
            if (Bild.InnehallerText(h, "Ange användaruppgifter")) return "inloggning";
            if (Bild.InnehallerText(h, "utloggning") || Bild.InnehallerText(h, "Try to start Vaka")) return "utloggad";
            return "laddar";
        });
    }

    public void StangVaka() {
        int pid = Vaka.Med(ArHuvud, delegate (Bild b) {
            El h = b.Fonster(ArHuvud);
            if (h == null) return 0;
            int p; Jab.GetWindowThreadProcessId(h.Hwnd, out p); return p;
        });
        if (pid == 0) return;
        try {
            Process pr = Process.GetProcessById(pid);
            string n = pr.ProcessName.ToLower();
            if (n.StartsWith("jp2launcher") || n.StartsWith("javaw") || n.StartsWith("java")) {
                Logg("Stänger Vaka (pid " + pid + ")");
                pr.Kill(); pr.WaitForExit(15000);
            }
        } catch (Exception ex) { Logg("Kunde inte stänga Vaka: " + ex.Message); }
        Jab.Pumpa(2000);
    }

    public void StartaVaka() {
        if (string.IsNullOrEmpty(StartSokvag)) throw new VakaFel("Sökvägen till Vaka-genvägen saknas i config.json.", false);
        Logg("Startar Vaka: " + StartSokvag);
        ProcessStartInfo psi;
        if (StartSokvag.StartsWith("http", StringComparison.OrdinalIgnoreCase)) {
            // ingen genväg: starta Java Web Start direkt med Vakas JNLP-adress
            psi = new ProcessStartInfo(string.IsNullOrEmpty(JavawsSokvag) ? "javaws" : JavawsSokvag, "\"" + StartSokvag + "\"");
        } else {
            psi = new ProcessStartInfo(StartSokvag);
        }
        psi.UseShellExecute = true;
        Process.Start(psi);
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 180000) {
            Jab.Pumpa(2000);
            GodkannSakerhetsvarning();
            string l = Lage();
            if (l == "inloggning" || l == "inloggad") return;
        }
        throw new VakaFel("Vaka startade inte inom 3 minuter.", false);
    }

    static bool ArVarning(string t) { return t == "Säkerhetsvarning" || t == "Security Warning"; }

    string Vard() {
        if (StartSokvag != null && StartSokvag.StartsWith("http", StringComparison.OrdinalIgnoreCase)) {
            try { return new Uri(StartSokvag).Host; } catch { }
        }
        return VakaVard;
    }

    /** Javas säkerhetsvarning vid start: godkänns BARA om den gäller Vaka från Axema på Vakas egen adress. */
    public void GodkannSakerhetsvarning() {
        bool finns = Vaka.Med(ArVarning, delegate (Bild b) {
            El d = b.Fonster(ArVarning);
            if (d == null) return false;
            string vard = Vard();
            bool namnOk = Bild.Hitta(d, e => e.Roll == "label" && Vaka.Norm(e.Namn) == "Vaka") != null;
            bool utgivareOk = Bild.Hitta(d, e => e.Roll == "label" && Vaka.Norm(e.Namn) == "Axema Access Control AB") != null;
            bool platsOk = Bild.Hitta(d, delegate (El e) {
                if (e.Roll != "label") return false;
                string n = Vaka.Norm(e.Namn);
                if (!n.StartsWith("http://") && !n.StartsWith("https://")) return false;
                try { return string.Equals(new Uri(n).Host, vard, StringComparison.OrdinalIgnoreCase); } catch { return false; }
            }) != null;
            if (!(namnOk && utgivareOk && platsOk)) {
                throw new VakaFel("En säkerhetsvarning från Java visas som inte gäller Vaka från Axema på " + vard + ". Bryggan rör den inte – kontrollera datorn.", false);
            }
            El ruta = Bild.Hitta(d, e => e.Roll == "check box" && e.Visas && e.Har("enabled") && Vaka.Norm(e.Namn).StartsWith("Jag accepterar risken"));
            if (ruta == null) ruta = Bild.Hitta(d, e => e.Roll == "check box" && e.Visas && e.Har("enabled") && Vaka.Norm(e.Namn).StartsWith("I accept the risk"));
            if (ruta == null) throw new VakaFel("Hittade inte rutan för att godkänna Javas säkerhetsvarning.", false);
            Logg("Javas säkerhetsvarning för Vaka (" + vard + ") godkänns.");
            if (!ruta.Har("checked")) Vaka.Klicka(ruta);
            return true;
        });
        if (!finns) return;
        for (int i = 0; i < 20; i++) {
            Jab.Pumpa(500);
            bool klickat = Vaka.Med(ArVarning, delegate (Bild b) {
                El d = b.Fonster(ArVarning);
                if (d == null) return true;
                El kor = Bild.Knapp(d, "Kör") ?? Bild.Knapp(d, "Run");
                if (kor != null && kor.Har("enabled")) { Vaka.Klicka(kor); return true; }
                return false;
            });
            if (klickat) return;
        }
        throw new VakaFel("Knappen Kör i Javas säkerhetsvarning blev inte klickbar.", false);
    }

    public void LoggaIn() {
        Logg("Loggar in i Vaka som " + Anvandare);
        Vaka.Med(ArHuvud, delegate (Bild b) {
            El h = b.Fonster(ArHuvud);
            El anv = Bild.Hitta(h, e => e.Roll == "text" && e.Visas && e.Har("editable"));
            El los = Bild.Hitta(h, e => e.Roll == "password text" && e.Visas);
            if (anv == null || los == null) throw new VakaFel("Hittade inte inloggningsfälten.", false);
            Vaka.SattText(anv, Anvandare, false);
            Vaka.SattText(los, Losenord, true);
            Vaka.Klicka(Bild.Knapp(h, "Logga in"));
            return true;
        });
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 60000) {
            Jab.Pumpa(1500);
            string l = Lage();
            if (l == "inloggad") { Logg("Inloggad."); return; }
        }
        throw new VakaFel("Inloggningen i Vaka lyckades inte (fel användarnamn/lösenord?).", false);
    }

    /** Stänger kvarlämnade dialoger (import, filval, meddelanden). */
    public void StangDialoger() {
        for (int varv = 0; varv < 6; varv++) {
            bool nagot = Vaka.Med(ArDialog, delegate (Bild b) {
                foreach (El d in b.AllaFonster(ArDialog)) {
                    foreach (string k in new string[] { "Avbryt", "Nej", "OK", "Slutför", "Stäng" }) {
                        El knapp = Bild.Knapp(d, k);
                        if (knapp != null && knapp.Har("enabled")) { Logg("Stänger dialog '" + d.Fonster + "'"); Vaka.Klicka(knapp, true); return true; }
                    }
                }
                return false;
            });
            if (!nagot) return;
            Jab.Pumpa(700);
        }
    }

    public void SakerstallInloggad() {
        for (int forsok = 1; forsok <= 3; forsok++) {
            GodkannSakerhetsvarning();   // om Vaka redan håller på att starta
            string l = Lage();
            if (l == "laddar") { Jab.Pumpa(5000); l = Lage(); }
            if (l == "inloggad") { StangDialoger(); return; }
            if (l == "saknas") { StartaVaka(); l = Lage(); }
            else if (l == "utloggad" || l == "laddar") { Logg("Vaka är utloggad – startar om klienten."); StangVaka(); StartaVaka(); l = Lage(); }
            if (l == "inloggning") { LoggaIn(); StangDialoger(); return; }
            if (l == "inloggad") { StangDialoger(); return; }
        }
        throw new VakaFel("Kunde inte få Vaka inloggad.", false);
    }

    /* ---------------- personvyn */

    public void GaTillPersoner() {
        Vaka.Med(ArHuvud, delegate (Bild b) {
            El h = b.Fonster(ArHuvud);
            El p = Bild.Hitta(h, e => e.Roll == "toggle button" && Vaka.Norm(e.Namn) == "Personer" && e.Visas);
            if (p == null) throw new VakaFel("Hittade inte knappen Personer.", false);
            if (!p.Har("checked")) Vaka.Klicka(p);
            return true;
        });
        Func<Bild, El> import = delegate (Bild b) { El k = Bild.Knapp(b.Fonster(ArHuvud), "Import"); return (k != null && k.Visas) ? k : null; };
        if (Vaka.Vanta(ArHuvud, import, 4000) != null) return;
        // en person eller mapp är vald och dess formulär visas i stället för Import/Export: avbryt och avmarkera
        for (int i = 0; i < 3; i++) {
            Vaka.Med(ArHuvud, delegate (Bild b) {
                El h = b.Fonster(ArHuvud);
                El avbryt = Bild.Knapp(h, "Avbryt");
                if (avbryt != null && avbryt.Visas && avbryt.B > 0) { Logg("  stänger öppet formulär"); Vaka.Klicka(avbryt, true); Jab.Pumpa(800); }
                El trad = Bild.Hitta(h, e => e.Roll == "tree" && e.Visas);
                if (trad != null) Jab.clearAccessibleSelectionFromContext(trad.Vm, trad.Ac);
                return true;
            });
            StangDialoger();
            if (Vaka.Vanta(ArHuvud, import, 10000) != null) return;
        }
        throw new VakaFel("Personvyn öppnades inte.", false);
    }

    /** Stänger ett öppet person-/mappformulär (Avbryt) så att sökfältet och Import/Export visas igen. */
    public void StangFormular() {
        Func<Bild, El> sokx = delegate (Bild b) { return Bild.Hitta(b.Fonster(ArHuvud), e => e.Roll == "push button" && Vaka.Norm(e.Namn) == "x" && e.Visas); };
        for (int i = 0; i < 3; i++) {
            if (Vaka.Vanta(ArHuvud, sokx, i == 0 ? 1500 : 8000) != null) return;
            Vaka.Med(ArHuvud, delegate (Bild b) {
                El avbryt = Bild.Knapp(b.Fonster(ArHuvud), "Avbryt");
                if (avbryt != null && avbryt.Visas && avbryt.B > 0) { Logg("  stänger öppet formulär"); Vaka.Klicka(avbryt, true); }
                return true;
            });
            Jab.Pumpa(800);
            StangDialoger();
        }
    }

    public void Sok(string text) {
        StangFormular();
        Vaka.Med(ArHuvud, delegate (Bild b) {
            El h = b.Fonster(ArHuvud);
            El x = Bild.Hitta(h, e => e.Roll == "push button" && Vaka.Norm(e.Namn) == "x" && e.Visas);
            if (x == null) throw new VakaFel("Hittade inte sökfältet.", false);
            El falt = null; int basta = int.MaxValue;
            foreach (El e in Bild.Under(h)) {
                if (e.Roll == "text" && e.Visas && e.Har("editable") && e.X < x.X && Math.Abs(e.MittY - x.MittY) < 10) {
                    int dx = x.X - (e.X + e.B);
                    if (dx < basta) { basta = dx; falt = e; }
                }
            }
            Vaka.SattText(falt, text, false);
            return true;
        });
        Jab.Pumpa(1200);
    }

    static El PersonNod(Bild b, string namn) {
        El h = b.Fonster(ArHuvud);
        El trad = Bild.Hitta(h, e => e.Roll == "tree" && e.Visas);
        if (trad == null) return null;
        string n = Vaka.Norm(namn);
        return Bild.Hitta(trad, e => e != trad && Vaka.Norm(e.Namn) == n && e.Visas && e.B > 0)
            ?? Bild.Hitta(trad, e => e != trad && Vaka.Norm(e.Namn) == n);
    }

    static string Statusrad(Bild b) {
        El h = b.Fonster(ArHuvud);
        El s = Bild.Hitta(h, e => e.Roll == "label" && e.Visas && Vaka.Norm(e.Namn).Contains("objekt"));
        return s == null ? "" : Vaka.Norm(s.Namn);
    }

    /** Söker fram och markerar exakt en person. Returnerar false om personen inte finns. */
    public bool MarkeraPerson(string namn) {
        Sok(namn);
        bool finns = Vaka.Vanta(ArHuvud, delegate (Bild b) { return PersonNod(b, namn) != null ? "ja" : null; }, 8000) != null;
        if (!finns) {
            // personen kan ligga i en hopfälld mapp (t.ex. "Förråd"): fäll ut mapparna och leta igen
            int utfallda = Vaka.Med(ArHuvud, delegate (Bild b) {
                El trad = Bild.Hitta(b.Fonster(ArHuvud), e => e.Roll == "tree" && e.Visas);
                if (trad == null) return 0;
                int n = 0;
                foreach (El e in Bild.Under(trad)) {
                    if (e != trad && e.Visas && e.Har("expandable") && e.Har("collapsed")) { Vaka.Klicka(e); n++; }
                }
                return n;
            });
            if (utfallda > 0) finns = Vaka.Vanta(ArHuvud, delegate (Bild b) { return PersonNod(b, namn) != null ? "ja" : null; }, 15000) != null;
        }
        if (!finns) return false;
        Func<Bild, string> arVald = delegate (Bild b) {
            string s = Statusrad(b);
            El namnfalt = Bild.FaltVid(b.Fonster(ArHuvud), "Namn:");
            bool enVald = s.EndsWith(", 1 vald") || s.EndsWith(" 1 vald");
            return (enVald && namnfalt != null && Vaka.Norm(namnfalt.Text) == Vaka.Norm(namn)) ? s : null;
        };
        string vald = null;
        // försök igen en stund om formuläret inte visas (Vaka kan vara upptagen strax efter en import)
        Stopwatch klocka = Stopwatch.StartNew();
        for (int forsok = 0; vald == null && klocka.ElapsedMilliseconds < 120000; forsok++) {
            int f = forsok;
            if (f > 0) {
                Vaka.Med(ArHuvud, delegate (Bild b) {
                    El trad = Bild.Hitta(b.Fonster(ArHuvud), e => e.Roll == "tree" && e.Visas);
                    if (trad != null) foreach (El e in Bild.Under(trad))
                        if (e != trad && e.Visas && e.Har("expandable") && e.Har("collapsed")) Vaka.Klicka(e);
                    return true;
                });
                Vaka.Vanta(ArHuvud, delegate (Bild b) { return PersonNod(b, namn) != null ? "ja" : null; }, 8000);
            }
            Vaka.Med(ArHuvud, delegate (Bild b) {
                El nod = PersonNod(b, namn);
                El far = nod == null ? null : nod.Foralder;
                if (f > 0 && far != null && far.Roll != "tree" && far.B > 0 && far.H > 0) {
                    Jab.Framfor(far.Hwnd); Jab.Pumpa(150);
                    Jab.RiktigtKlick(far.Hwnd, far.X + 40, far.Y + far.H / 2);
                    Jab.Pumpa(600);
                }
                // formuläret öppnas med dubbelklick på personen (enkelklick räcker inte medan sökningen är aktiv)
                if (nod != null && nod.B > 0 && nod.H > 0) {
                    Jab.Framfor(nod.Hwnd); Jab.Pumpa(200);
                    if (!Jab.RiktigtKlick(nod.Hwnd, nod.X + nod.B / 2, nod.Y + nod.H / 2, 2)) throw new VakaFel("Kunde inte klicka på personen i trädet (ett annat fönster ligger i vägen).", false);
                    Logg("  dubbelklick " + nod);
                } else if (far != null && far.Roll != "tree" && far.B > 0 && far.H > 0) {
                    // trädnoder saknar ofta läge i Access Bridge: räkna fram raden under mappen
                    // trädet är filtrerat på sökordet: bara syskon vars namn innehåller sökordet visas före personen
                    int fore = 0;
                    string sokord = Vaka.Norm(namn).ToLowerInvariant();
                    foreach (El sy in far.Barnlista)
                        if (sy != nod && sy.Index < nod.Index && Vaka.Norm(sy.Namn).ToLowerInvariant().Contains(sokord)) fore++;
                    int rad = far.H;
                    int x = far.X + 40, y = far.Y + rad * (fore + 1) + rad / 2;
                    Jab.Framfor(nod.Hwnd);
                    Jab.Pumpa(200);
                    if (!Jab.RiktigtKlick(nod.Hwnd, x, y, 2)) throw new VakaFel("Kunde inte klicka på personen i trädet (ett annat fönster ligger i vägen).", false);
                    Logg("  dubbelklick personrad " + x + "," + y + " under " + far);
                } else if (nod != null) {
                    El trad = Bild.Hitta(b.Fonster(ArHuvud), e => e.Roll == "tree" && e.Visas);
                    Jab.clearAccessibleSelectionFromContext(trad.Vm, trad.Ac);
                    Jab.addAccessibleSelectionFromContext(nod.Foralder.Vm, nod.Foralder.Ac, nod.Index);
                    Logg("  markerar " + nod);
                }
                return true;
            });
            vald = Vaka.Vanta(ArHuvud, arVald, 15000);
            if (vald == null) { Logg("  formuläret visas inte än – försöker igen"); Sok(namn); }
        }
        if (vald == null) throw new VakaFel("Kunde inte markera exakt en person med namnet '" + namn + "'.", false);
        return true;
    }

    /** Läser formuläret för den markerade personen: [namn, id, grupper]. */
    public string[] LasFormular() {
        return Vaka.Med(ArHuvud, delegate (Bild b) {
            El h = b.Fonster(ArHuvud);
            El namn = Bild.FaltVid(h, "Namn:");
            El id = Bild.FaltVid(h, "Id:");
            El lab = Bild.Hitta(h, e => e.Roll == "label" && e.Visas && Vaka.Norm(e.Etikett).StartsWith("Behörighetsgrupper"));
            List<string> grupper = new List<string>();
            if (lab != null) {
                El tab = null; int basta = int.MaxValue;
                foreach (El e in Bild.Under(h)) {
                    if (e.Roll == "table" && e.Visas && e.X > lab.X && Math.Abs(e.Y - lab.Y) < 40) {
                        int dx = e.X - lab.X; if (dx < basta) { basta = dx; tab = e; }
                    }
                }
                if (tab != null) {
                    int[] st = Vaka.Storlek(tab);
                    if (st != null) for (int r = 0; r < st[0]; r++) { string[] c = Vaka.Cell(tab, r, 0); if (c != null) grupper.Add(Vaka.Norm(c[0])); }
                }
            }
            return new string[] { namn == null ? null : Vaka.Norm(namn.Text), id == null ? null : Vaka.Norm(id.Text), string.Join("|", grupper.ToArray()) };
        });
    }

    /* ---------------- import (lägg till / uppdatera) */

    static El Guide(Bild b) { return b.Fonster(t => t == "Guide för import av persondata"); }
    static El Meddelande(Bild b) { return b.Fonster(t => t == "Vaka"); }

    static string DialogText(El d) {
        StringBuilder sb = new StringBuilder();
        foreach (El e in Bild.Under(d)) if (e.Roll == "label" && e.Etikett.Length > 0) sb.Append(e.Etikett).Append(' ');
        return Vaka.Norm(sb.ToString());
    }

    public void Importera(string csvSokvag, string namn, string tagg, string grupp) {
        GaTillPersoner();
        Sok("");
        Vaka.Med(ArHuvud, delegate (Bild b) { Vaka.Klicka(Bild.Knapp(b.Fonster(ArHuvud), "Import"), true); return true; });
        if (Vaka.Vanta(ArGuide, Guide, 45000) == null) throw new VakaFel("Importguiden öppnades inte.", false);

        Vaka.Med(ArGuide, delegate (Bild b) { Vaka.Klicka(Bild.Knapp(Guide(b), "Välj fil"), true); return true; });
        if (Vaka.Vanta(ArOppna, b => b.Fonster(ArOppna), 30000) == null) throw new VakaFel("Filvalsrutan öppnades inte.", false);
        Vaka.Med(ArOppna, delegate (Bild b) {
            El d = b.Fonster(t => t == "Öppna");
            El falt = Bild.FaltVid(d, "Filnamn:") ?? Bild.Hitta(d, e => e.Roll == "text" && e.Visas && e.Har("editable"));
            Vaka.SattText(falt, csvSokvag, false);
            Vaka.Klicka(Bild.Knapp(d, "Öppna"), true);
            return true;
        });

        // vänta på att filen lästs in: konfliktdialog eller en rad i tabellen
        bool konflikt = false;
        string last = Vaka.Vanta(EjHuvud, delegate (Bild b) {
            if (b.Fonster(ArOppna) != null) return null;
            El m = Meddelande(b);
            if (m != null && DialogText(m).Contains("konflikter mellan importdata")) return "konflikt";
            El g = Guide(b);
            El tab = g == null ? null : Bild.Hitta(g, e => e.Roll == "table");
            int[] st = tab == null ? null : Vaka.Storlek(tab);
            return (st != null && st[0] > 0) ? "rader" : null;
        }, 45000);
        if (last == null) throw new VakaFel("Importfilen lästes inte in.", false);
        if (last == "rader") {
            // konfliktrutan kan komma strax efter att tabellen fyllts
            string sen = Vaka.Vanta(EjHuvud, delegate (Bild b) {
                El m = Meddelande(b);
                return (m != null && DialogText(m).Contains("konflikter mellan importdata")) ? "konflikt" : null;
            }, 2500);
            if (sen != null) last = sen;
        }
        if (last == "konflikt") {
            konflikt = true;
            Logg("  personen finns redan – ersätter");
            Vaka.Med(EjHuvud, delegate (Bild b) { Vaka.Klicka(Bild.Knapp(Meddelande(b), "OK")); return true; });
            Jab.Pumpa(800);
        }

        // kontrollera tabellen: exakt en rad med rätt namn, och Ersätt ikryssat vid konflikt
        Vaka.Med(ArGuide, delegate (Bild b) {
            El tab = Bild.Hitta(Guide(b), e => e.Roll == "table");
            int[] st = Vaka.Storlek(tab);
            if (st == null || st[0] != 1) throw new VakaFel("Importtabellen har " + (st == null ? "?" : st[0].ToString()) + " rader, väntade 1.", false);
            string[] namnCell = Vaka.Cell(tab, 0, 1);
            if (namnCell != null && namnCell[0].Length > 0 && Vaka.Norm(namnCell[0]) != Vaka.Norm(namn))
                throw new VakaFel("Fel namn i importtabellen: '" + namnCell[0] + "'.", false);
            return true;
        });
        if (konflikt) {
            for (int i = 0; i < 2; i++) {
                string[] c = Vaka.Med(ArGuide, b => Vaka.Cell(Bild.Hitta(Guide(b), e => e.Roll == "table"), 0, 0));
                if (c == null) throw new VakaFel("Kunde inte läsa kryssrutan Ersätt.", false);
                if (("," + c[1] + ",").Contains(",checked,")) break;
                Vaka.Med(ArGuide, delegate (Bild b) {
                    El g = Guide(b);
                    Vaka.MarkeraAlla(Bild.Hitta(g, e => e.Roll == "table"));
                    Vaka.Klicka(Bild.Knapp(g, "Bocka/avbocka valda"));
                    return true;
                });
                Jab.Pumpa(700);
            }
            string[] slut = Vaka.Med(ArGuide, b => Vaka.Cell(Bild.Hitta(Guide(b), e => e.Roll == "table"), 0, 0));
            if (slut == null || !("," + slut[1] + ",").Contains(",checked,")) throw new VakaFel("Kunde inte kryssa i Ersätt.", false);
        }

        Vaka.Med(ArGuide, delegate (Bild b) { Vaka.Klicka(Bild.Knapp(Guide(b), "Nästa >"), true); return true; });

        Stopwatch sw = Stopwatch.StartNew();
        while (true) {
            if (sw.ElapsedMilliseconds > 180000) throw new VakaFel("Importen blev inte klar inom 3 minuter.", false);
            Jab.Pumpa(600);
            string res = Vaka.Med(EjHuvud, delegate (Bild b) {
                El m = Meddelande(b);
                if (m != null) {
                    string t = DialogText(m);
                    if (t.Contains("behörighetsgrupp") && t.Contains("Skapa eller ignorera")) {
                        if (string.IsNullOrEmpty(grupp)) { Vaka.Klicka(Bild.Knapp(m, "Nej")); return null; }
                        Vaka.Klicka(Bild.Knapp(m, "Avbryt"));
                        return "GRUPP";
                    }
                    if (t.Contains("namnkonflikter")) { Vaka.Klicka(Bild.Knapp(m, "Nej")); return "NAMNKONFLIKT"; }
                    El k = Bild.Knapp(m, "OK") ?? Bild.Knapp(m, "Avbryt") ?? Bild.Knapp(m, "Nej");
                    if (k != null) Vaka.Klicka(k);
                    return "MEDDELANDE:" + t;
                }
                El g = Guide(b);
                if (g != null && Bild.InnehallerText(g, "Import färdig")) {
                    El s = Bild.Knapp(g, "Slutför");
                    if (s != null && s.Har("enabled")) { Vaka.Klicka(s); return "KLAR"; }
                }
                return null;
            });
            if (res == null) continue;
            if (res == "KLAR") break;
            StangDialoger();
            if (res == "GRUPP") throw new VakaFel("Behörighetsgruppen '" + grupp + "' finns inte i Vaka.", true);
            if (res == "NAMNKONFLIKT") throw new VakaFel("Personen finns redan i Vaka och kunde inte ersättas.", false);
            throw new VakaFel("Vaka visade: " + res.Substring(11), false);
        }
        Jab.Pumpa(1500);

        // kontroll
        GaTillPersoner();
        if (!MarkeraPerson(namn)) throw new VakaFel("Personen syns inte i Vaka efter importen.", false);
        string[] f = LasFormular();
        Sok("");
        string vantadId = tagg ?? "";
        if (Vaka.Norm(f[1] ?? "") != vantadId) {
            throw new VakaFel("Taggen blev '" + f[1] + "' i Vaka, väntade '" + vantadId + "'. Används taggen redan av någon annan i Vaka?", true);
        }
        if (!string.IsNullOrEmpty(grupp) && ("|" + f[2] + "|").IndexOf("|" + Vaka.Norm(grupp) + "|", StringComparison.Ordinal) < 0) {
            throw new VakaFel("Personen fick inte behörighetsgruppen '" + grupp + "' (har: '" + f[2] + "').", false);
        }
        Logg("  kontrollerad: namn, tagg och grupp stämmer");
    }

    /* ---------------- ta bort */

    public string TaBort(string namn) {
        GaTillPersoner();
        if (!MarkeraPerson(namn)) { Sok(""); return "fanns inte i Vaka"; }
        Vaka.Med(ArHuvud, delegate (Bild b) {
            El h = b.Fonster(ArHuvud);
            El knapp = null;
            foreach (El e in Bild.Under(h)) {
                if (e.Roll == "push button" && e.Visas && Vaka.Norm(e.Namn) == "Ta bort" && (knapp == null || e.X < knapp.X)) knapp = e;
            }
            Vaka.Klicka(knapp, true);
            return true;
        });
        string fraga = Vaka.Vanta(EjHuvud, delegate (Bild b) {
            El m = Meddelande(b);
            if (m == null) return null;
            string t = DialogText(m);
            return t.StartsWith("Vill du radera") ? t : null;
        }, 30000);
        if (fraga == null) throw new VakaFel("Bekräftelserutan för borttagning visades inte.", false);
        int a = fraga.IndexOf('\''); int z = fraga.IndexOf("'?", StringComparison.Ordinal);
        string iRutan = (a >= 0 && z > a) ? fraga.Substring(a + 1, z - a - 1) : "";
        if (Vaka.Norm(iRutan) != Vaka.Norm(namn)) {
            Vaka.Med(EjHuvud, delegate (Bild b) { Vaka.Klicka(Bild.Knapp(Meddelande(b), "Nej")); return true; });
            throw new VakaFel("Vaka ville radera '" + iRutan + "' i stället för '" + namn + "'. Avbröt.", false);
        }
        Vaka.Med(EjHuvud, delegate (Bild b) { Vaka.Klicka(Bild.Knapp(Meddelande(b), "Ja")); return true; });
        Jab.Pumpa(1500);
        StangDialoger();
        Sok(namn);
        bool kvar = Vaka.Vanta(ArHuvud, delegate (Bild b) { return PersonNod(b, namn) != null ? "kvar" : null; }, 4000) != null;
        Sok("");
        if (kvar) throw new VakaFel("Personen finns kvar i Vaka efter borttagningen.", false);
        return "borttagen";
    }

}

/* ------------------------------------------------------------------ hjälpprogram vakaklick.exe */

public static class Klickaren {
    // vakaklick.exe <hwnd> <sökväg> <förväntat namn>
    // 0 = klickat, 2/3 = hittade inte elementet, 4 = annat element på platsen, 5 = klick avvisades, 9 = fel
    public static int Main(string[] a) {
        try {
            if (a.Length < 3) return 9;
            Jab.Starta();
            IntPtr h = new IntPtr(long.Parse(a[0]));
            int vm; long ac;
            if (Jab.getAccessibleContextFromHWND(h, out vm, out ac) == 0 || ac == 0) return 2;
            long cur = ac;
            if (a[1].Length > 0) {
                foreach (string del in a[1].Split('/')) {
                    long nasta = Jab.getAccessibleChildFromContext(vm, cur, int.Parse(del));
                    if (nasta == 0) return 3;
                    cur = nasta;
                }
            }
            Jab.ContextInfo ci;
            if (Jab.getAccessibleContextInfo(vm, cur, out ci) == 0) return 3;
            if (Vaka.Norm(ci.name).Replace("\"", "") != Vaka.Norm(a[2])) return 4;
            return Vaka.KlickaDirekt(vm, cur) ? 0 : 5;
        } catch { return 9; }
    }
}
