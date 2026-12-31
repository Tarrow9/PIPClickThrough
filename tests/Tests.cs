using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class Tests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("PASS  " + message);
    }

    private static int Main()
    {
        CheckBrowserDetection();

        // Use a separate, never activated desktop. No mouse movements or clicks.
        IntPtr desktop = CreateDesktop("PiPTest" + Guid.NewGuid().ToString("N"),
            IntPtr.Zero, IntPtr.Zero, 0, 0x1FF, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new Win32Exception();
        Exception error = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (!SetThreadDesktop(desktop)) throw new Win32Exception();
                CheckHitTesting();
                CheckHotkeys();
                CheckTrayMenu();
            }
            catch (Exception ex) { error = ex; }
        });
        thread.Start();
        thread.Join();
        CloseDesktop(desktop);
        if (error == null) return 0;
        Console.Error.WriteLine(error);
        return 1;
    }

    private static void CheckBrowserDetection()
    {
        const string chromium = "Chrome_WidgetWin_1";
        const string dialog = "MozillaDialogClass";
        const int pipStyle = 0x16CC0000, browserStyle = 0x16CF0000;
        Check(PipWindows.IsSupportedBrowser("zen", dialog)
            && PipWindows.Matches(dialog, "화면 속 화면", 0x108, 0x168C0080), "Zen Korean PiP");
        Check(PipWindows.IsSupportedBrowser("firefox", dialog)
            && PipWindows.Matches(dialog, "Picture-in-Picture", 0x108, 0x168C0080), "Firefox English PiP");
        Check(PipWindows.IsSupportedBrowser("FIREFOX", "MozillaWindowClass")
            && PipWindows.Matches("MozillaWindowClass", "화면 속 화면", 0x108, pipStyle), "Firefox Korean PiP");
        Check(PipWindows.IsSupportedBrowser("chrome", chromium)
            && PipWindows.Matches(chromium, "PIP 모드", 0x200108, pipStyle), "Chrome Korean PiP");
        Check(PipWindows.IsSupportedBrowser("msedge", chromium)
            && PipWindows.Matches(chromium, "화면 속 화면", 0x200108, pipStyle), "Edge Korean PiP");
        Check(PipWindows.Matches(chromium, "Picture in picture", 0x200108, pipStyle),
            "Chromium English PiP");
        Check(PipWindows.Matches(chromium, "Picture in Picture", 0x280128, pipStyle),
            "Recognize already click-through Chromium PiP");
        Check(!PipWindows.Matches("MozillaWindowClass", "Picture-in-Picture - Zen", 8, browserStyle),
            "Exclude browser tab");
        Check(!PipWindows.Matches(dialog, "화면 속 화면", 0, pipStyle)
            && !PipWindows.Matches(chromium, "PIP 모드", 0x200100, pipStyle), "Exclude non-topmost");
        Check(!PipWindows.Matches("Other", "Picture-in-Picture", 8, pipStyle), "Exclude other classes");
        Check(!PipWindows.Matches(chromium, "Picture in picture", 0x200108, browserStyle),
            "Exclude pinned app with matching title and caption buttons");
        Check(!PipWindows.Matches(chromium, "Picture in picture - Google Chrome", 8, pipStyle)
            && !PipWindows.Matches(chromium, "", 8, pipStyle), "Exclude tab and unnamed popup");
        Check(!PipWindows.IsSupportedBrowser("msedgewebview2", chromium)
            && !PipWindows.IsSupportedBrowser("brave", chromium)
            && !PipWindows.IsSupportedBrowser("other", dialog), "Exclude other browser and WebView processes");
        Check(!PipWindows.IsSupportedBrowser("chrome", dialog)
            && !PipWindows.IsSupportedBrowser("firefox", chromium), "Require matching browser class");
    }

    private static void CheckTrayMenu()
    {
        // Use the real tray on the isolated desktop, with no user settings.
        using (var tray = new Tray(null, null))
        {
            var menu = tray.Menu;
            var on = (ToolStripMenuItem)menu.Items[1];
            var off = (ToolStripMenuItem)menu.Items[2];
            Check(on.Checked && !off.Checked && off.ShortcutKeyDisplayString == Hotkey.Format(Hotkey.Default),
                "Tray starts enabled with shortcut next to OFF");
            var before = menu.Size;
            menu.Show(new Point(20, 20));
            Check(menu.Size == before && off.Bounds.Right <= menu.Width, "Menu fits on first opening");
            Check(on.Height >= 32 && on.Height == off.Height, "Equal, roomy ON and OFF targets");
            menu.Close();
            off.PerformClick();
            Check(!on.Checked && off.Checked && on.ShortcutKeyDisplayString == Hotkey.Format(Hotkey.Default)
                && menu.Items[0].Text.StartsWith("OFF"), "OFF updates status and shortcut");
            on.PerformClick();
            Check(on.Checked && !off.Checked && menu.Items[0].Text.StartsWith("ON"),
                "ON resumes monitoring and updates status");
            off.ShortcutKeyDisplayString = "Ctrl+Alt+Shift+NumPad9";
            menu.FitItems();
            menu.Show(new Point(20, 20));
            Check(menu.Width > before.Width && off.Bounds.Right <= menu.Width, "Long shortcut expands the menu");
            menu.Close();
        }
        IntPtr owner = CreateButton(0);
        try
        {
            Check(RegisterHotKey(owner, 1, 3, (int)Keys.P), "Disposing tray releases its shortcut");
            UnregisterHotKey(owner, 1);
        }
        finally { DestroyWindow(owner); }
    }

    private static void CheckHotkeys()
    {
        Check(Hotkey.Format(Hotkey.Default) == "Ctrl+Alt+P", "Default shortcut label");
        Check(Hotkey.Format(Keys.Control | Keys.Shift | Keys.D4) == "Ctrl+Shift+4", "Number key label");
        Check(!Hotkey.Valid(Keys.A) && !Hotkey.Valid(Keys.Alt | Keys.ShiftKey)
            && !Hotkey.Valid(Keys.Control | Keys.F12), "Reject plain typing, modifiers and F12");
        Check(Hotkey.Valid(Keys.F8) && Hotkey.Valid(Keys.Alt | Keys.NumPad0), "Function and keypad shortcuts");

        string dir = Path.Combine(Path.GetTempPath(), "PiPKeys-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "sample.exe");
        string legacy = Path.Combine(dir, "hotkey.txt");
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, "test host");
        var store = new HotkeyStore(path);
        IntPtr owner = CreateButton(0);
        IntPtr other = CreateButton(0);
        const Keys next = Keys.Control | Keys.Shift | Keys.F8;
        try
        {
            string error;
            using (var hotkey = new Hotkey(owner, path))
            {
                Check(hotkey.Registered && hotkey.Current == Hotkey.Default, "Start with default");
                Check(hotkey.TryChange(Hotkey.Default, out error) && !store.Read().HasValue,
                    "Defaults do not create a stream");
                Check(RegisterHotKey(other, 5, 6, (int)Keys.F8), "Simulate conflicting registration");
                Check(!hotkey.TryChange(next, out error) && error != null && hotkey.Matches((IntPtr)1)
                    && !RegisterHotKey(other, 6, 3, (int)Keys.P), "Conflict leaves original registration intact");
                UnregisterHotKey(other, 5);
                Check(hotkey.TryChange(next, out error) && hotkey.Matches((IntPtr)2)
                    && !hotkey.Matches((IntPtr)1), "Change shortcut and ignore stale messages");
                Check(RegisterHotKey(other, 6, 3, (int)Keys.P), "Previous key released");
                UnregisterHotKey(other, 6);
            }
            using (var hotkey = new Hotkey(owner, path))
            {
                Check(hotkey.Registered && hotkey.Current == next, "Saved shortcut survives restart");
                Check(hotkey.TryChange(Hotkey.Default, out error), "Restore default over existing settings");
                CheckDialog(hotkey);
            }
            Check(store.Read() == Keys.F8, "Shorter shortcut replaces the full previous value");
            Check(File.ReadAllText(path) == "test host" && Directory.GetFiles(dir).Length == 1,
                "Executable bytes unchanged and no sidecar created");
            File.WriteAllText(legacy, "X, Control, Alt");
            Check(store.Load(legacy) == Keys.F8 && File.Exists(legacy),
                "Do not overwrite existing stream or delete a different legacy setting");
            File.Delete(path);
            File.WriteAllText(path, "replacement host");
            Check(!store.Read().HasValue, "New file at old path has no saved preference");
            Check(store.Load(legacy) == (Keys.X | Keys.Control | Keys.Alt) && !File.Exists(legacy)
                && store.Read() == (Keys.X | Keys.Control | Keys.Alt), "Verified migration removes legacy file");
            File.Delete(path);
            File.WriteAllText(path, "fresh host");
            File.WriteAllText(legacy, "invalid");
            Check(store.Load(legacy) == Hotkey.Default && File.Exists(legacy) && !store.Read().HasValue,
                "Invalid legacy preference is left untouched");

            string unavailable = Path.Combine(dir, "missing.exe");
            File.WriteAllText(legacy, Hotkey.Default.ToString());
            using (var hotkey = new Hotkey(owner, unavailable, legacy))
            {
                Check(hotkey.Current == Hotkey.Default && File.Exists(legacy) && !File.Exists(unavailable),
                    "Failed migration leaves legacy preference intact");
                Check(!hotkey.TryChange(next, out error) && hotkey.Current == Hotkey.Default
                    && RegisterHotKey(other, 5, 6, (int)Keys.F8), "Save failure rolls back new binding");
                UnregisterHotKey(other, 5);
                bool interrupted = false;
                try { hotkey.TryChange(next, out error, () => { throw new OperationCanceledException(); }); }
                catch (OperationCanceledException) { interrupted = true; }
                Check(interrupted && hotkey.Current == Hotkey.Default && RegisterHotKey(other, 5, 6, (int)Keys.F8),
                    "Interrupted save prompt releases provisional shortcut");
                UnregisterHotKey(other, 5);
                Check(hotkey.TryChange(next, out error, () => true) && hotkey.Current == next
                    && File.ReadAllText(legacy) == Hotkey.Default.ToString(), "Optional session-only fallback");
            }
        }
        finally
        {
            DestroyWindow(owner);
            DestroyWindow(other);
            File.Delete(path);
            File.Delete(legacy);
            if (Directory.Exists(dir)) Directory.Delete(dir);
        }
    }

    private static void CheckDialog(Hotkey hotkey)
    {
        using (var dialog = new HotkeyDialog(hotkey))
        {
            dialog.Show();
            dialog.SetShortcut(Keys.Control | Keys.K);
            dialog.CancelButton.PerformClick();
            Check(dialog.DialogResult == DialogResult.Cancel && hotkey.Current == Hotkey.Default,
                "Cancel discards edits");
        }
        using (var dialog = new HotkeyDialog(hotkey))
        {
            dialog.Show();
            var input = dialog.ActiveControl;
            var message = Message.Create(input.Handle, 0x100, (IntPtr)Keys.F8, IntPtr.Zero);
            Check(input.PreProcessMessage(ref message), "Capture a key while a child control has focus");
            dialog.AcceptButton.PerformClick();
            Check(dialog.DialogResult == DialogResult.OK && hotkey.Current == Keys.F8,
                "Save recorded key from dialog");
        }
    }

    private static void CheckHitTesting()
    {
        IntPtr back = CreateButton(0);
        IntPtr front = CreateButton(8);
        var windows = new PipWindows();
        Check(string.Equals(windows.GetProcessName(front), Path.GetFileNameWithoutExtension(Application.ExecutablePath),
            StringComparison.OrdinalIgnoreCase), "Resolve the process that owns a window");
        Check(windows.GetProcessName(IntPtr.Zero) == null, "Ignore an invalid window during lookup");
        var result = windows.Refresh(true, back);
        Check(result.Found == 0 && result.Passing == 0 && result.Errors == 0,
            "Ignore an unrelated topmost window during a real scan");
        Point point = new Point(90, 90);
        int original = GetWindowLong(front, -20);
        Check(WindowFromPoint(point) == front, "Normal hit goes to overlay");
        Check(PipWindows.SetPassing(front, true), "Enable");
        Check(WindowFromPoint(point) == back, "Hit passes through to window underneath");
        Check(PipWindows.SetPassing(front, true), "Enable is idempotent");
        Check(PipWindows.SetPassing(front, false) && GetWindowLong(front, -20) == original,
            "Restore original extended style");
        Check(WindowFromPoint(point) == front, "Overlay is clickable again");
        DestroyWindow(front);

        front = CreateButton(8 | PipWindows.Layered);
        Check(SetLayeredWindowAttributes(front, 0, 175, 2), "Set pre-existing opacity");
        Check(PipWindows.SetPassing(front, true) && WindowFromPoint(point) == back,
            "Pass through pre-layered window");
        Check(PipWindows.SetPassing(front, false) && (GetWindowLong(front, -20) & PipWindows.Layered) != 0,
            "Keep original layered bit");
        byte alpha;
        uint key, flags;
        Check(GetLayeredWindowAttributes(front, out key, out alpha, out flags) && alpha == 175,
            "Preserve pre-existing opacity");
        DestroyWindow(front);
        DestroyWindow(back);
    }

    private static IntPtr CreateButton(int style)
    {
        var hwnd = CreateWindowEx(style, "Button", "Test", 0x90000000, 50, 50, 240, 160,
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (hwnd == IntPtr.Zero) throw new Win32Exception();
        return hwnd;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr sa);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(int ex, string cls, string title, uint style, int x, int y, int w, int h,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, int modifiers, int key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, int flags);
    [DllImport("user32.dll")]
    private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint key, out byte alpha, out uint flags);
}
