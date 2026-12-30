using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

public static class FoxtailSizeSync
{
    const string MutexName = @"Local\FoxtailPlushCursors_SizeSync_Mutex";
    const string StopEventName = @"Local\FoxtailPlushCursors_SizeSync_Stop";
    const string SchemeName = "宫崎骏狗尾巴草";
    const string CursorsSubKey = @"Control Panel\Cursors";
    const string ClickAniFileName = "16_click.ani";

    static readonly UIntPtr HKEY_CURRENT_USER = new UIntPtr(0x80000001u);
    const int KEY_QUERY_VALUE = 0x0001;
    const int KEY_SET_VALUE = 0x0002;
    const int KEY_NOTIFY = 0x0010;
    const uint REG_NOTIFY_CHANGE_LAST_SET = 0x00000004u;

    const uint SPI_SETCURSORS = 0x0057u;
    const uint SPI_SETCURSORBASESIZE = 0x2029u;
    const uint SPIF_UPDATEINIFILE = 0x01u;
    const uint SPIF_SENDCHANGE = 0x02u;

    const int WH_MOUSE_LL = 14;
    const int WM_LBUTTONDOWN = 0x0201;
    const uint WM_QUIT = 0x0012u;
    const int CURSOR_SHOWING = 1;
    const int OCR_IBEAM = 32513;
    const int ClickSwayMs = 980;

    struct OcrSlotEntry
    {
        public readonly int OcrId;
        public readonly string SlotName;
        public readonly string OrigFile;
        public OcrSlotEntry(int ocrId, string slotName, string origFile)
        {
            OcrId = ocrId;
            SlotName = slotName;
            OrigFile = origFile;
        }
    }

    static readonly OcrSlotEntry[] OcrSlotMap = new OcrSlotEntry[]
    {
        new OcrSlotEntry(32512, "Arrow",       "01_normal.ani"),
        new OcrSlotEntry(32649, "Hand",        "02_link.ani"),
        new OcrSlotEntry(32650, "AppStarting", "04_working.ani"),
        new OcrSlotEntry(32514, "Wait",        "03_wait.ani"),
        new OcrSlotEntry(32515, "Crosshair",   "09_precision.ani"),
        new OcrSlotEntry(32516, "UpArrow",     "14_alt.ani"),
        new OcrSlotEntry(32642, "SizeNWSE",    "12_resize_nwse.ani"),
        new OcrSlotEntry(32643, "SizeNESW",    "13_resize_nesw.ani"),
        new OcrSlotEntry(32644, "SizeWE",      "11_resize_ew.ani"),
        new OcrSlotEntry(32645, "SizeNS",      "10_resize_ns.ani"),
        new OcrSlotEntry(32646, "SizeAll",     "07_move.ani"),
        new OcrSlotEntry(32648, "No",          "06_no.ani"),
        new OcrSlotEntry(32651, "Help",        "08_help.ani")
    };

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct CURSORINFO
    {
        public int cbSize;
        public int flags;
        public IntPtr hCursor;
        public POINT ptScreenPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public UIntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern int RegOpenKeyExW(UIntPtr hKey, string lpSubKey, uint ulOptions, int samDesired, out IntPtr phkResult);

    [DllImport("advapi32.dll")]
    static extern int RegCloseKey(IntPtr hKey);

    [DllImport("advapi32.dll")]
    static extern int RegNotifyChangeKeyValue(IntPtr hKey, bool bWatchSubtree, uint dwNotifyFilter, IntPtr hEvent, bool fAsynchronous);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool GetCursorInfo(ref CURSORINFO pci);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadCursorW(IntPtr hInst, IntPtr lpCursorName);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookExW(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    static extern IntPtr DispatchMessageW(ref MSG lpMsg);

    [DllImport("user32.dll")]
    static extern bool PostThreadMessageW(uint idThread, uint Msg, UIntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(POINT point);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandleW(string lpModuleName);

    static readonly KeyValuePair<string, string>[] SlotMap = new KeyValuePair<string, string>[]
    {
        new KeyValuePair<string, string>("Arrow",       "01_normal.ani"),
        new KeyValuePair<string, string>("Help",        "08_help.ani"),
        new KeyValuePair<string, string>("AppStarting", "04_working.ani"),
        new KeyValuePair<string, string>("Wait",        "03_wait.ani"),
        new KeyValuePair<string, string>("Crosshair",   "09_precision.ani"),
        new KeyValuePair<string, string>("IBeam",       "05_text.ani"),
        new KeyValuePair<string, string>("NWPen",       "15_pen.ani"),
        new KeyValuePair<string, string>("No",          "06_no.ani"),
        new KeyValuePair<string, string>("SizeNS",      "10_resize_ns.ani"),
        new KeyValuePair<string, string>("SizeWE",      "11_resize_ew.ani"),
        new KeyValuePair<string, string>("SizeNWSE",    "12_resize_nwse.ani"),
        new KeyValuePair<string, string>("SizeNESW",    "13_resize_nesw.ani"),
        new KeyValuePair<string, string>("SizeAll",     "07_move.ani"),
        new KeyValuePair<string, string>("UpArrow",     "14_alt.ani"),
        new KeyValuePair<string, string>("Hand",        "02_link.ani"),
        new KeyValuePair<string, string>("Pin",         "02_link.ani"),
        new KeyValuePair<string, string>("Person",      "02_link.ani")
    };

    static readonly object gCursorLock = new object();
    static volatile bool gWasFoxtail;
    static volatile int gCurBaseSize = 32;
    static string gSwappedSlotName;
    static string gSwappedOrigFile;
    static int gSwappedOcrId;
    static long gRestoreAtMs;
    static readonly Stopwatch gClock = Stopwatch.StartNew();

    static LowLevelMouseProc gHookProc;
    static IntPtr gMouseHook = IntPtr.Zero;
    static AutoResetEvent gClickEvt;

    public static bool ShouldRestore(bool wasFoxtail, int lastBaseSize, bool isFoxtail, bool isEoa, bool isAeroReset, int curSize)
    {
        if (isFoxtail) return false;
        return wasFoxtail && curSize != lastBaseSize && (isEoa || isAeroReset);
    }

    public static bool ShouldTriggerClick(bool wasFoxtail, bool isIBeam, bool isEditClass, int matchedOcrId, bool alreadySwapped)
    {
        if (!wasFoxtail || isIBeam || isEditClass) return false;
        if (alreadySwapped) return true;
        return matchedOcrId != 0;
    }

    static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam == new IntPtr(WM_LBUTTONDOWN) && gWasFoxtail && gClickEvt != null)
        {
            gClickEvt.Set();
        }
        return CallNextHookEx(gMouseHook, nCode, wParam, lParam);
    }

    static bool IsWin32TextControl(POINT pt)
    {
        IntPtr hwnd = WindowFromPoint(pt);
        if (hwnd == IntPtr.Zero) return false;
        var sb = new StringBuilder(64);
        int len = GetClassNameW(hwnd, sb, sb.Capacity);
        if (len <= 0) return false;
        string cls = sb.ToString();
        return cls.Equals("Edit", StringComparison.OrdinalIgnoreCase)
            || cls.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase);
    }

    static bool TryMatchNonTextOcr(IntPtr hCursor, out OcrSlotEntry matched)
    {
        for (int i = 0; i < OcrSlotMap.Length; i++)
        {
            if (LoadCursorW(IntPtr.Zero, new IntPtr(OcrSlotMap[i].OcrId)) == hCursor)
            {
                matched = OcrSlotMap[i];
                return true;
            }
        }
        matched = default(OcrSlotEntry);
        return false;
    }

    static void ReadState(out string arrow, out int baseSize)
    {
        arrow = "";
        baseSize = 32;
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(CursorsSubKey, false))
        {
            if (key == null) return;
            object a = key.GetValue("Arrow", "");
            arrow = a == null ? "" : a.ToString();
            object s = key.GetValue("CursorBaseSize", 32);
            if (s is int)
            {
                baseSize = (int)s;
            }
            else
            {
                int parsed;
                if (int.TryParse(s == null ? "32" : s.ToString(), out parsed))
                    baseSize = parsed;
            }
        }
        if (baseSize < 32) baseSize = 32;
        if (baseSize > 256) baseSize = 256;
    }

    static void RestoreFoxtail(string destDir, int curSize)
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(CursorsSubKey, true))
        {
            if (key == null) return;
            for (int i = 0; i < SlotMap.Length; i++)
            {
                string fullPath = Path.Combine(destDir, SlotMap[i].Value);
                key.SetValue(SlotMap[i].Key, fullPath, RegistryValueKind.String);
            }
            key.SetValue("", SchemeName, RegistryValueKind.String);
            key.SetValue("Scheme Source", 1, RegistryValueKind.DWord);
            key.SetValue("CursorBaseSize", curSize, RegistryValueKind.DWord);
        }
        uint flags = SPIF_UPDATEINIFILE | SPIF_SENDCHANGE;
        SystemParametersInfoW(SPI_SETCURSORBASESIZE, 0, new IntPtr(curSize), flags);
        SystemParametersInfoW(SPI_SETCURSORS, 0, IntPtr.Zero, flags);
    }

    static void HealStaleClickSlots(string destDir)
    {
        lock (gCursorLock)
        {
            bool repaired = false;
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(CursorsSubKey, true))
            {
                if (key == null) return;
                for (int i = 0; i < SlotMap.Length; i++)
                {
                    object val = key.GetValue(SlotMap[i].Key, null);
                    string s = val == null ? "" : val.ToString();
                    if (s.EndsWith(ClickAniFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        key.SetValue(SlotMap[i].Key, Path.Combine(destDir, SlotMap[i].Value), RegistryValueKind.String);
                        repaired = true;
                    }
                }
            }
            if (repaired)
            {
                SystemParametersInfoW(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
            }
            gSwappedSlotName = null;
            gSwappedOrigFile = null;
            gSwappedOcrId = 0;
        }
    }

    static void RestoreSwappedSlot(string destDir)
    {
        lock (gCursorLock)
        {
            if (gSwappedSlotName == null) return;
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(CursorsSubKey, true))
            {
                if (key != null)
                {
                    key.SetValue(gSwappedSlotName, Path.Combine(destDir, gSwappedOrigFile), RegistryValueKind.String);
                }
            }
            SystemParametersInfoW(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
            gSwappedSlotName = null;
            gSwappedOrigFile = null;
            gSwappedOcrId = 0;
        }
    }

    static bool IsFoxtailPath(string arrow, string destDir)
    {
        if (string.IsNullOrEmpty(arrow)) return false;
        string prefix = destDir.TrimEnd('\\') + "\\";
        return arrow.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsEoaPath(string arrow)
    {
        return !string.IsNullOrEmpty(arrow) && arrow.EndsWith("_eoa.cur", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsAeroResetPath(string arrow)
    {
        return string.IsNullOrEmpty(arrow) || arrow.EndsWith(@"\aero_arrow.cur", StringComparison.OrdinalIgnoreCase);
    }

    static void SizeSyncWorker(string destDir, string anchorAni, EventWaitHandle stopEvt, uint mainThreadId)
    {
        using (AutoResetEvent regEvt = new AutoResetEvent(false))
        {
            IntPtr hKey = IntPtr.Zero;
            int openRc = RegOpenKeyExW(HKEY_CURRENT_USER, CursorsSubKey, 0, KEY_NOTIFY | KEY_QUERY_VALUE | KEY_SET_VALUE, out hKey);
            if (openRc != 0 || hKey == IntPtr.Zero) return;

            try
            {
                int lastBaseSize = gCurBaseSize;
                WaitHandle[] waits = new WaitHandle[] { stopEvt, regEvt };

                while (true)
                {
                    int notifyRc = RegNotifyChangeKeyValue(hKey, false, REG_NOTIFY_CHANGE_LAST_SET, regEvt.SafeWaitHandle.DangerousGetHandle(), true);
                    if (notifyRc != 0) break;

                    int signaled = WaitHandle.WaitAny(waits);
                    if (signaled == 0) break;

                    if (stopEvt.WaitOne(80)) break;

                    if (!File.Exists(anchorAni))
                    {
                        stopEvt.Set();
                        PostThreadMessageW(mainThreadId, WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
                        break;
                    }

                    string curArrow;
                    int curSize;
                    ReadState(out curArrow, out curSize);
                    bool isFoxtail = IsFoxtailPath(curArrow, destDir);
                    bool isEoa = IsEoaPath(curArrow);
                    bool isAeroReset = IsAeroResetPath(curArrow);

                    if (isFoxtail)
                    {
                        gWasFoxtail = true;
                        gCurBaseSize = curSize;
                        lastBaseSize = curSize;
                    }
                    else if (ShouldRestore(gWasFoxtail, lastBaseSize, isFoxtail, isEoa, isAeroReset, curSize))
                    {
                        lock (gCursorLock)
                        {
                            RestoreFoxtail(destDir, curSize);
                            gSwappedSlotName = null;
                            gSwappedOrigFile = null;
                            gSwappedOcrId = 0;
                        }
                        gWasFoxtail = true;
                        gCurBaseSize = curSize;
                        lastBaseSize = curSize;
                    }
                    else
                    {
                        lock (gCursorLock)
                        {
                            gSwappedSlotName = null;
                            gSwappedOrigFile = null;
                            gSwappedOcrId = 0;
                        }
                        gWasFoxtail = false;
                        gCurBaseSize = curSize;
                        lastBaseSize = curSize;
                    }
                }
            }
            finally
            {
                if (hKey != IntPtr.Zero) RegCloseKey(hKey);
            }
        }
    }

    static void ClickWorker(string destDir, string clickAniPath, EventWaitHandle stopEvt, AutoResetEvent clickEvt)
    {
        WaitHandle[] waits = new WaitHandle[] { stopEvt, clickEvt };
        IntPtr hIBeam = LoadCursorW(IntPtr.Zero, new IntPtr(OCR_IBEAM));

        while (true)
        {
            int timeoutMs = Timeout.Infinite;
            lock (gCursorLock)
            {
                if (gSwappedSlotName != null)
                {
                    long rem = gRestoreAtMs - gClock.ElapsedMilliseconds;
                    timeoutMs = rem <= 0 ? 0 : (int)rem;
                }
            }

            int signaled = timeoutMs == 0 ? WaitHandle.WaitTimeout : WaitHandle.WaitAny(waits, timeoutMs);
            if (signaled == 0) break;

            if (signaled == WaitHandle.WaitTimeout)
            {
                RestoreSwappedSlot(destDir);
                continue;
            }

            if (!File.Exists(clickAniPath)) continue;

            CURSORINFO ci = new CURSORINFO();
            ci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
            if (!GetCursorInfo(ref ci) || (ci.flags & CURSOR_SHOWING) == 0) continue;

            bool isIBeam = (hIBeam != IntPtr.Zero && ci.hCursor == hIBeam);
            bool isEditClass = IsWin32TextControl(ci.ptScreenPos);
            OcrSlotEntry matchedEntry = default(OcrSlotEntry);
            bool hasMatch = !isIBeam && TryMatchNonTextOcr(ci.hCursor, out matchedEntry);
            int matchedOcrId = hasMatch ? matchedEntry.OcrId : 0;

            lock (gCursorLock)
            {
                bool alreadySwapped = (gSwappedSlotName != null);
                if (!ShouldTriggerClick(gWasFoxtail, isIBeam, isEditClass, matchedOcrId, alreadySwapped))
                    continue;

                if (alreadySwapped && (!hasMatch || matchedEntry.OcrId == gSwappedOcrId))
                {
                    gRestoreAtMs = gClock.ElapsedMilliseconds + ClickSwayMs;
                }
                else if (hasMatch)
                {
                    // Use native registry + SPI_SETCURSORS(fWinIni=0) so win32k loads 16_click.ani
                    // through the EXACT same DPI/CursorBaseSize scaling path as normal cursors (zero size jump!)
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(CursorsSubKey, true))
                    {
                        if (key != null)
                        {
                            if (gSwappedSlotName != null && gSwappedSlotName != matchedEntry.SlotName)
                            {
                                key.SetValue(gSwappedSlotName, Path.Combine(destDir, gSwappedOrigFile), RegistryValueKind.String);
                            }
                            key.SetValue(matchedEntry.SlotName, clickAniPath, RegistryValueKind.String);
                        }
                    }
                    SystemParametersInfoW(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
                    gSwappedSlotName = matchedEntry.SlotName;
                    gSwappedOrigFile = matchedEntry.OrigFile;
                    gSwappedOcrId = matchedEntry.OcrId;
                    gRestoreAtMs = gClock.ElapsedMilliseconds + ClickSwayMs;
                }
            }
        }
    }

    static int RunSelfTest(string outPath)
    {
        SetProcessDPIAware();
        string arrow;
        int baseSize;
        ReadState(out arrow, out baseSize);

        IntPtr hIBeam = LoadCursorW(IntPtr.Zero, new IntPtr(OCR_IBEAM));
        CURSORINFO ci = new CURSORINFO();
        ci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
        bool ciOk = GetCursorInfo(ref ci);

        bool ok = true;
        // 7 size-sync assertions
        ok = ok && (ShouldRestore(true, 64, false, true, false, 96) == true);
        ok = ok && (ShouldRestore(true, 96, false, false, true, 32) == true);
        ok = ok && (ShouldRestore(true, 64, false, true, false, 64) == false);
        ok = ok && (ShouldRestore(true, 64, false, false, true, 64) == false);
        ok = ok && (ShouldRestore(false, 64, false, true, false, 96) == false);
        ok = ok && (ShouldRestore(true, 64, true, false, false, 96) == false);
        ok = ok && (ShouldRestore(true, 64, false, false, false, 96) == false);
        // 5 left-click sway assertions
        ok = ok && (ShouldTriggerClick(true, false, false, 32512, false) == true);
        ok = ok && (ShouldTriggerClick(true, false, false, 32649, false) == true);
        ok = ok && (ShouldTriggerClick(true, true,  false, 0,     false) == false);
        ok = ok && (ShouldTriggerClick(true, false, true,  32512, false) == false);
        ok = ok && (ShouldTriggerClick(false, false, false, 32512, false) == false);
        // Verify all 13 non-IBeam OcrSlotMap entries match SlotMap
        var slotDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < SlotMap.Length; i++) slotDict[SlotMap[i].Key] = SlotMap[i].Value;
        for (int i = 0; i < OcrSlotMap.Length; i++)
        {
            string expected;
            ok = ok && slotDict.TryGetValue(OcrSlotMap[i].SlotName, out expected)
                && string.Equals(expected, OcrSlotMap[i].OrigFile, StringComparison.OrdinalIgnoreCase);
        }
        // Win32 probe sanity
        ok = ok && ciOk && hIBeam != IntPtr.Zero;

        string result = ok
            ? string.Format("SELFTEST_PASS baseSize={0} arrowLen={1} ocrSlots={2} hIBeam={3}", baseSize, arrow.Length, OcrSlotMap.Length, hIBeam)
            : "SELFTEST_FAIL";
        if (!string.IsNullOrEmpty(outPath))
            File.WriteAllText(outPath, result);
        return ok ? 0 : 1;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args != null && args.Length > 0 && args[0].StartsWith("--selftest", StringComparison.OrdinalIgnoreCase))
        {
            string outPath = "";
            int eq = args[0].IndexOf('=');
            if (eq >= 0) outPath = args[0].Substring(eq + 1);
            return RunSelfTest(outPath);
        }

        SetProcessDPIAware();

        string destDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FoxtailPlushCursors");
        string anchorAni = Path.Combine(destDir, "01_normal.ani");
        string clickAni = Path.Combine(destDir, ClickAniFileName);
        if (!File.Exists(anchorAni)) return 0;

        bool createdNew;
        using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
        {
            if (!createdNew) return 0;

            using (EventWaitHandle stopEvt = new EventWaitHandle(false, EventResetMode.ManualReset, StopEventName))
            using (AutoResetEvent clickEvt = new AutoResetEvent(false))
            {
                HealStaleClickSlots(destDir);

                string curArrow;
                int curSize;
                ReadState(out curArrow, out curSize);
                gWasFoxtail = IsFoxtailPath(curArrow, destDir);
                gCurBaseSize = curSize;
                gClickEvt = clickEvt;

                uint mainThreadId = GetCurrentThreadId();
                Thread stopWatcher = new Thread(() =>
                {
                    stopEvt.WaitOne();
                    PostThreadMessageW(mainThreadId, WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
                });
                stopWatcher.IsBackground = true;
                stopWatcher.Start();

                Thread sizeThread = new Thread(() => SizeSyncWorker(destDir, anchorAni, stopEvt, mainThreadId));
                sizeThread.IsBackground = true;
                sizeThread.Start();

                Thread clickThread = new Thread(() => ClickWorker(destDir, clickAni, stopEvt, clickEvt));
                clickThread.IsBackground = true;
                clickThread.Start();

                gHookProc = new LowLevelMouseProc(HookCallback);
                IntPtr hMod = GetModuleHandleW(null);
                gMouseHook = SetWindowsHookExW(WH_MOUSE_LL, gHookProc, hMod, 0);

                try
                {
                    MSG msg;
                    while (GetMessageW(out msg, IntPtr.Zero, 0, 0) > 0)
                    {
                        TranslateMessage(ref msg);
                        DispatchMessageW(ref msg);
                    }
                }
                finally
                {
                    stopEvt.Set();
                    if (gMouseHook != IntPtr.Zero)
                    {
                        UnhookWindowsHookEx(gMouseHook);
                        gMouseHook = IntPtr.Zero;
                    }
                    gClickEvt = null;
                    sizeThread.Join(500);
                    clickThread.Join(500);
                    RestoreSwappedSlot(destDir);
                }
            }
        }
        return 0;
    }
}
