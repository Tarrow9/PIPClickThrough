using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed class Tray : NativeWindow, IDisposable
{
    private static readonly IntPtr MessageOnly = new IntPtr(-3);
    private const int RefreshMessage = 0x8002;
    private const int WmHotKey = 0x0312;
    private const int EventSystemForeground = 3;

    [STAThread]
    private static void Main()
    {
        bool first;
        using (var mutex = new Mutex(false, @"Local\PiPClickThrough.79046c83", out first))
        {
            if (!first) return;
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            string legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PiPClickThrough", "hotkey.txt");
            using (var tray = new Tray(Application.ExecutablePath, legacy)) Application.Run();
        }
    }

    private readonly PipWindows windows = new PipWindows();
    private readonly NotifyIcon icon = new NotifyIcon();
    internal readonly TrayMenu Menu = new TrayMenu();
    private readonly ToolStripMenuItem on = new ToolStripMenuItem("ON");
    private readonly ToolStripMenuItem off = new ToolStripMenuItem("OFF");
    private readonly ToolStripMenuItem status = new ToolStripMenuItem { Enabled = false };
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly Icon onIcon = new Icon(typeof(Tray), "On.ico");
    private readonly Icon offIcon = new Icon(typeof(Tray), "Off.ico");
    private readonly WinEventProc foregroundProc;
    private IntPtr foregroundHook;
    private readonly Hotkey hotkey;
    private HotkeyDialog editor;
    private bool enabled;
    private bool refreshPending;
    private PipWindows.Result previous;

    internal Tray(string executable, string legacyFile)
    {
        CreateHandle(new CreateParams { Parent = MessageOnly });
        hotkey = new Hotkey(Handle, executable, legacyFile);
        on.Click += delegate { SetEnabled(true); };
        off.Click += delegate { SetEnabled(false); };
        Menu.Items.Add(status);
        Menu.Items.Add(on);
        Menu.Items.Add(off);
        Menu.Items.Add(new ToolStripSeparator());
        Menu.Items.Add("단축키 설정…", null, delegate { EditHotkey(); }).Tag = "\uE765";
        Menu.Items.Add("원래대로 복원하고 종료", null, delegate { Application.ExitThread(); }).Tag = "\uE7E8";
        icon.ContextMenuStrip = Menu;

        // Out-of-context events arrive on the tray thread. One queued scan
        // suffices even if the foreground changes several times in a row.
        foregroundProc = delegate
        {
            if (enabled && !refreshPending)
                refreshPending = PostMessage(Handle, RefreshMessage, IntPtr.Zero, IntPtr.Zero);
        };
        timer.Tick += delegate { Refresh(); }; // Also catch PiPs opened without focus.
        icon.Visible = true;
        SetEnabled(true);
        if (!hotkey.Registered)
            icon.ShowBalloonTip(3000, "PiP Click-Through", Hotkey.Format(hotkey.Current)
                + " 단축키를 등록할 수 없어요. 트레이 메뉴에서 단축키를 변경해 주세요.", ToolTipIcon.Warning);
    }

    private void EditHotkey()
    {
        if (editor != null)
        {
            editor.Activate();
            return;
        }
        using (var dialog = new HotkeyDialog(hotkey))
        {
            editor = dialog;
            try
            {
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    UpdateShortcut();
                    Menu.FitItems();
                }
            }
            finally { editor = null; }
        }
    }

    private void UpdateShortcut()
    {
        string shortcut = hotkey.Registered ? Hotkey.Format(hotkey.Current) : "";
        on.ShortcutKeyDisplayString = enabled ? "" : shortcut;
        off.ShortcutKeyDisplayString = enabled ? shortcut : "";
    }

    private void SetEnabled(bool value)
    {
        if (enabled == value) return;
        enabled = value;
        if (enabled)
        {
            if (foregroundHook == IntPtr.Zero)
                foregroundHook = SetWinEventHook(EventSystemForeground, EventSystemForeground,
                    IntPtr.Zero, foregroundProc, 0, 0, 0);
            timer.Interval = foregroundHook == IntPtr.Zero ? 150 : 500;
        }
        else StopWatching();
        on.Checked = value;
        off.Checked = !value;
        UpdateShortcut();
        icon.Icon = value ? onIcon : offIcon;
        Refresh(true);
    }

    private void StopWatching()
    {
        if (foregroundHook != IntPtr.Zero && UnhookWinEvent(foregroundHook))
            foregroundHook = IntPtr.Zero;
    }

    private void Refresh(bool stateChanged = false)
    {
        var result = windows.Refresh(enabled);
        timer.Enabled = enabled || result.Errors != 0;
        if (!stateChanged && previous.Found == result.Found && previous.Passing == result.Passing
            && previous.Errors == result.Errors) return;

        string state = !enabled ? "OFF · 클릭 통과 꺼짐" : result.Found == 0 ? "ON · PiP 대기 중"
            : string.Format("ON · PiP {0}개 중 {1}개 클릭 통과", result.Found, result.Passing);
        if (result.Errors != 0) state += " · 변경 실패";
        status.Tag = result.Errors != 0 ? Color.Coral : enabled ? Color.MediumSeaGreen : Color.Gray;
        status.Text = state;
        Menu.FitItems();
        icon.Text = "PiP Click-Through · " + state;
        if (result.Errors != 0 && previous.Errors == 0)
            icon.ShowBalloonTip(3000, "PiP Click-Through", "창 설정을 바꾸지 못했어요. 브라우저와 같은 권한으로 실행해 주세요.", ToolTipIcon.Warning);
        previous = result;
    }

    protected override void WndProc(ref Message msg)
    {
        if (msg.Msg == WmHotKey && hotkey.Matches(msg.WParam))
        {
            if (editor != null && editor.ContainsFocus) editor.SetShortcut(hotkey.Current);
            else SetEnabled(!enabled);
        }
        else if (msg.Msg == RefreshMessage)
        {
            refreshPending = false;
            if (enabled) Refresh();
        }
        else base.WndProc(ref msg);
    }

    public void Dispose()
    {
        enabled = false;
        timer.Dispose();
        StopWatching();
        hotkey.Dispose();
        var result = windows.Refresh(false);
        icon.Dispose();
        Menu.Dispose();
        onIcon.Dispose();
        offIcon.Dispose();
        DestroyHandle();
        if (result.Errors != 0)
            MessageBox.Show("일부 PiP 창을 복원하지 못했어요. 해당 PiP를 닫고 다시 열어 주세요.", "PiP Click-Through");
    }

    private delegate void WinEventProc(IntPtr hook, uint id, IntPtr hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max,
        IntPtr dll, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
}
