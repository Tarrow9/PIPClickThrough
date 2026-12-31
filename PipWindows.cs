using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Only change browser video PiP windows. Windows routes the original mouse input.
internal sealed class PipWindows
{
    private const int QueryLimitedInformation = 0x1000;
    private const int InsufficientBuffer = 122;
    private const int MaxPathChars = 32768;
    private const int Style = -16;
    private const int ExStyle = -20;
    private const int Topmost = 0x00000008;
    private const int MinimizeBox = 0x00020000;
    private const int MaximizeBox = 0x00010000;
    private const string ChromiumClass = "Chrome_WidgetWin_1";
    internal const int Transparent = 0x00000020;
    internal const int Layered = 0x00080000;
    private const int PassThrough = Layered | Transparent;
    private const int LwaAlpha = 2;

    // A window property dies with its HWND. This avoids stale handle reuse and
    // lets the next run clean up after a forced exit.
    private const string AddedBits = "PiPClickThrough.AddedStyles.79046c83";

    // EnumWindows runs synchronously on the tray thread. Reuse its callback
    // and text buffer without keeping any HWND or process alive between scans.
    private readonly EnumProc visit;
    private char[] buffer = new char[512];
    private bool enabled;
    private IntPtr foreground;
    private Result result;

    internal PipWindows()
    {
        visit = VisitWindow;
    }

    internal struct Result
    {
        public int Found;
        public int Passing;
        public int Errors;
    }

    private static bool IsGeckoClass(string name)
    {
        return name == "MozillaDialogClass" || name == "MozillaWindowClass";
    }

    internal static bool IsSupportedBrowser(string process, string windowClass)
    {
        if (windowClass == ChromiumClass)
            return string.Equals(process, "chrome", StringComparison.OrdinalIgnoreCase)
                || string.Equals(process, "msedge", StringComparison.OrdinalIgnoreCase);
        return IsGeckoClass(windowClass)
            && (string.Equals(process, "zen", StringComparison.OrdinalIgnoreCase)
                || string.Equals(process, "firefox", StringComparison.OrdinalIgnoreCase));
    }

    internal static bool Matches(string windowClass, string title, int exStyle, int style)
    {
        if ((exStyle & Topmost) == 0) return false;
        bool commonTitle = title == "화면 속 화면"
            || string.Equals(title, "Picture-in-Picture", StringComparison.OrdinalIgnoreCase);
        if (IsGeckoClass(windowClass)) return commonTitle;

        // Chromium uses this class for both its main window and its PiP.
        // The video player has neither of the main window's caption buttons.
        return windowClass == ChromiumClass && (style & (MinimizeBox | MaximizeBox)) == 0
            && (commonTitle || title == "PIP 모드"
                || string.Equals(title, "Picture in picture", StringComparison.OrdinalIgnoreCase));
    }

    internal string GetProcessName(IntPtr hwnd)
    {
        int pid;
        if (GetWindowThreadProcessId(hwnd, out pid) == 0) return null;
        // Process.ProcessName on .NET Framework can enumerate every process.
        // Query only the candidate and release its handle on every return path.
        using (var process = OpenProcess(QueryLimitedInformation, false, pid))
        {
            if (process.IsInvalid) return null;
            int length = buffer.Length;
            if (!QueryFullProcessImageName(process, 0, buffer, ref length))
            {
                if (Marshal.GetLastWin32Error() != InsufficientBuffer || buffer.Length == MaxPathChars)
                    return null;
                buffer = new char[MaxPathChars];
                length = buffer.Length;
                if (!QueryFullProcessImageName(process, 0, buffer, ref length)) return null;
            }
            return Path.GetFileNameWithoutExtension(new string(buffer, 0, length));
        }
    }

    internal Result Refresh(bool enabled)
    {
        return Refresh(enabled, GetForegroundWindow());
    }

    // Use one foreground snapshot for all PiP windows in a scan.
    internal Result Refresh(bool enabled, IntPtr foreground)
    {
        this.enabled = enabled;
        this.foreground = foreground;
        result = new Result();
        if (!EnumWindows(visit, IntPtr.Zero)) result.Errors++;
        return result;
    }

    private bool VisitWindow(IntPtr hwnd, IntPtr unused)
    {
        // Marked windows still need restoring if hidden, renamed or unpinned.
        bool marked = GetProp(hwnd, AddedBits) != IntPtr.Zero;
        if (!enabled && !marked) return true;
        int exStyle = GetWindowLong(hwnd, ExStyle);
        bool candidate = enabled && (exStyle & Topmost) != 0 && IsWindowVisible(hwnd);
        if (!candidate && !marked) return true;

        int length = GetClassName(hwnd, buffer, 128);
        if (length == 0) return true;
        string name = new string(buffer, 0, length);
        if (name != ChromiumClass && !IsGeckoClass(name)) return true;
        if (candidate)
        {
            length = GetWindowText(hwnd, buffer, 128);
            candidate = length > 0 && Matches(name, new string(buffer, 0, length), exStyle,
                name == ChromiumClass ? GetWindowLong(hwnd, Style) : 0);
        }
        if (!candidate && !marked) return true;
        if (!IsSupportedBrowser(GetProcessName(hwnd), name)) return true;

        if (candidate) result.Found++;
        bool pass = candidate && hwnd != foreground && !IsIconic(hwnd);
        bool needsChange = pass ? (exStyle & PassThrough) != PassThrough : marked;
        if (needsChange && !SetPassing(hwnd, pass)) result.Errors++;
        else if (pass) result.Passing++;
        return true;
    }

    internal static bool SetPassing(IntPtr hwnd, bool pass)
    {
        int style = GetWindowLong(hwnd, ExStyle);
        int added = (int)(GetProp(hwnd, AddedBits).ToInt64() & PassThrough);
        if (!pass)
        {
            if (added == 0) return true;
            if ((style & added) != 0 && !WriteStyle(hwnd, style & ~added)) return false;
            return RemoveProp(hwnd, AddedBits) != IntPtr.Zero;
        }

        int missing = PassThrough & ~style;
        if (missing == 0) return true;
        if (!SetProp(hwnd, AddedBits, new IntPtr(added | missing))) return false;

        // Never change the opacity of a window that was already layered.
        if (WriteStyle(hwnd, style | PassThrough)
            && ((missing & Layered) == 0 || SetLayeredWindowAttributes(hwnd, 0, 255, LwaAlpha)))
            return true;

        SetPassing(hwnd, false);
        return false;
    }

    private static bool WriteStyle(IntPtr hwnd, int style)
    {
        // Extended styles are 32-bit values even on 64-bit Windows.
        SetLastError(0);
        int old = SetWindowLong(hwnd, ExStyle, style);
        if (old == 0 && Marshal.GetLastWin32Error() != 0) return false;
        return (GetWindowLong(hwnd, ExStyle) & PassThrough) == (style & PassThrough);
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr data);
    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags,
        [Out] char[] path, ref int size);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, [Out] char[] value, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, [Out] char[] value, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("kernel32.dll")] private static extern void SetLastError(uint error);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetProp(IntPtr hwnd, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetProp(IntPtr hwnd, string name, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr RemoveProp(IntPtr hwnd, string name);
}
